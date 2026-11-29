
using FridgeChef.Api.Authentication;
using FridgeChef.Api.Features.Products;
using FridgeChef.Api.Services;
using FridgeChef.Api.Features.Auth;
using FridgeChef.Api.Features.Courses;
using FridgeChef.Api.Features.FridgeItems;
using FridgeChef.Api.Features.Profiles;
using FridgeChef.Api.Features.Recipes;
using FridgeChef.Api.Features.ShoppingItems;
using FridgeChef.Api.Features.Users;
using FridgeChef.Api.Features.NutritionProfiles;
using FridgeChef.Api.Middleware;
using FridgeChef.Api.Data;
using FridgeChef.Api.Hubs;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Identity.Web;

using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// DATABASE
builder.Services.AddDbContext<FridgeChefDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<CurrentUserService>();

// DATA STORES
builder.Services.AddSingleton<CourseStore>();
builder.Services.AddSingleton<ProfileStore>();
builder.Services.AddScoped<ShoppingItemStore>();
builder.Services.AddSingleton<UserStore>();
builder.Services.AddSingleton<UserPasswordService>();

// SWAGGER
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// CORS
builder.Services.AddCors(options =>
{
    var clientOrigin = builder.Configuration["ClientOrigin"]
        ?? throw new InvalidOperationException(
            "The ClientOrigin configuration value is required.");

    options.AddPolicy("Client", policy =>
        policy.WithOrigins(
                clientOrigin,
                "http://localhost:5050",
                "https://localhost:7164")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});

// AUTHENTICATION
if (builder.Environment.IsEnvironment("E2E"))
{
    builder.Services
        .AddAuthentication("E2E")
        .AddScheme<AuthenticationSchemeOptions, E2ETestAuthenticationHandler>(
            "E2E",
            options => { });
}
else
{
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddCookie(options =>
        {
            options.Cookie.Name = "FridgeChef.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = builder.Environment.IsDevelopment()
                ? SameSiteMode.Lax
                : SameSiteMode.None;
            options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;

            options.ExpireTimeSpan = TimeSpan.FromDays(7);
            options.SlidingExpiration = true;

            options.Events.OnRedirectToLogin = async context =>
            {
                await Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Unauthorized"
                ).ExecuteAsync(context.HttpContext);
            };

            options.Events.OnRedirectToAccessDenied = async context =>
            {
                await Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Forbidden"
                ).ExecuteAsync(context.HttpContext);
            };
        });

    builder.Services.AddAuthentication()
        .AddMicrosoftIdentityWebApi(
            builder.Configuration.GetSection("AzureAd"),
            jwtBearerScheme: JwtBearerDefaults.AuthenticationScheme);

    builder.Services.Configure<JwtBearerOptions>(
        JwtBearerDefaults.AuthenticationScheme,
        options =>
        {
            var clientId = builder.Configuration["AzureAd:ClientId"];

            if (!string.IsNullOrWhiteSpace(clientId))
            {
                var audiences = options.TokenValidationParameters.ValidAudiences?
                    .ToList() ?? new List<string>();

                if (!string.IsNullOrWhiteSpace(
                    options.TokenValidationParameters.ValidAudience))
                {
                    audiences.Add(
                        options.TokenValidationParameters.ValidAudience);
                }

                audiences.Add(clientId);
                audiences.Add($"api://{clientId}");

                options.TokenValidationParameters.ValidAudiences =
                    audiences.Distinct().ToArray();
            }

            var existingOnMessageReceived =
                options.Events.OnMessageReceived;

            options.Events.OnMessageReceived = async context =>
            {
                if (existingOnMessageReceived != null)
                {
                    await existingOnMessageReceived(context);
                }

                if (string.IsNullOrEmpty(context.Token) &&
                    context.Request.Path.StartsWithSegments("/hubs") &&
                    context.Request.Query.TryGetValue(
                        "access_token", out var accessToken))
                {
                    context.Token = accessToken;
                }
            };
        });
}

// AUTHORIZATION
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("ApiRead", policy =>
        policy.RequireAuthenticatedUser()
              .RequireAssertion(context =>
                  context.User.FindAll("scp")
                      .Concat(context.User.FindAll(
                          "http://schemas.microsoft.com/identity/claims/scope"))
                      .Any(claim => claim.Value.Split(' ')
                          .Contains("access_as_user"))));

    options.AddPolicy("ApiWrite", policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole("User", "Admin")
              .RequireAssertion(context =>
                  context.User.FindAll("scp")
                      .Concat(context.User.FindAll(
                          "http://schemas.microsoft.com/identity/claims/scope"))
                      .Any(claim => claim.Value.Split(' ')
                          .Contains("access_as_user"))));

    options.AddPolicy("ApiAdmin", policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole("Admin")
              .RequireAssertion(context =>
                  context.User.FindAll("scp")
                      .Concat(context.User.FindAll(
                          "http://schemas.microsoft.com/identity/claims/scope"))
                      .Any(claim => claim.Value.Split(' ')
                          .Contains("access_as_user"))));
});

// SIGNALR
builder.Services.AddSignalR();

// AZURE MONITOR
var connectionString =
    builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];

if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddOpenTelemetry()
        .UseAzureMonitor()
        .WithTracing(tracing =>
        {
            tracing.AddSource("FridgeChef.Api.Fridge");
            tracing.AddSource("FridgeChef.Api.Auth");
        });
}

// BUILD
var app = builder.Build();

// MIDDLEWARE
app.UseMiddleware<RequestLoggingMiddleware>();

app.UseCors("Client");

app.UseAuthentication();
app.UseAuthorization();

// RECIPES
app.MapRecipesEndpoints();

// SWAGGER
if (app.Environment.IsDevelopment())
{
    app.UseSwagger(options =>
        options.RouteTemplate = "openapi/{documentName}.json");

    app.UseSwaggerUI(options =>
        options.SwaggerEndpoint(
            "/openapi/v1.json",
            "FridgeChef API v1"));
}

// FRIDGE
app.MapFridgeItemsEndpoints();
app.MapNutritionProfileEndpoints();

// PRODUCTS
app.MapProductsEndpoints();

// COURSES
app.MapCourses();

// SHOPPING ITEMS
app.MapGroup("/api/shopping-items")
    .RequireAuthorization("ApiRead")
    .MapShoppingItemEndpoints()
    .WithTags("Shopping Items");

// PROFILES
app.MapGroup("/api/profiles")
    .RequireAuthorization("ApiRead")
    .MapProfileEndpoints()
    .WithTags("Profiles");

// USERS
app.MapGroup("/api/users")
    .RequireAuthorization("ApiRead")
    .MapUserEndpoints()
    .WithTags("Users");

// AUTHENTICATION
app.MapGet("/api/auth/me", (
    System.Security.Claims.ClaimsPrincipal user) =>
{
    return Results.Ok(new
    {
        name = user.FindFirst("name")?.Value
            ?? user.Identity?.Name,

        email = user.FindFirst("preferred_username")?.Value
            ?? user.FindFirst("email")?.Value,

        roles = user.FindAll(
                System.Security.Claims.ClaimTypes.Role)
            .Concat(user.FindAll("roles"))
            .Concat(user.FindAll("role"))
            .Select(claim => claim.Value)
            .Distinct()
            .ToArray()
    });
})
.RequireAuthorization("ApiRead")
.WithName("GetCurrentMicrosoftUser")
.WithTags("Authentication");

app.MapGroup("/api/auth")
    .MapAuthEndpoints()
    .WithTags("Authentication");

// SIGNALR HUBS
app.MapHub<FridgeChefHub>("/hubs/fridgechef");
app.MapHub<ShoppingListHub>("/hubs/shopping-list");
app.MapHub<ProfileHub>("/hubs/profile");
// RUN
app.Run();

public partial class Program { }
