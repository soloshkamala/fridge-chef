
using Microsoft.Authentication.WebAssembly.Msal;
using System.Globalization;
using FridgeChef;
using FridgeChef.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using MudBlazor.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// =====================================
// ROOT COMPONENTS
// =====================================

builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// =====================================
// MUDBLAZOR
// =====================================

builder.Services.AddMudServices();

// =====================================
// LOCALIZATION
// =====================================

builder.Services.AddLocalization();

// =====================================
// API ADDRESS
// =====================================

var apiAddress = builder.Configuration["Api:BaseAddress"]
    ?? throw new InvalidOperationException(
        "Api:BaseAddress is not configured.");

// =====================================
// CATALOGUE API
// =====================================

builder.AddCatalogueApi();

// =====================================
// DEFAULT HTTP CLIENT
// =====================================

builder.Services.AddScoped<ApiAuthorizationMessageHandler>();

builder.Services.AddScoped(sp =>
{
    var handler = sp.GetRequiredService<ApiAuthorizationMessageHandler>();

    handler.InnerHandler = new HttpClientHandler();

    return new HttpClient(handler)
    {
        BaseAddress = new Uri(apiAddress)
    };
});

// =====================================
// AUTHENTICATION
// =====================================

builder.Services.AddMsalAuthentication(options =>
{
    builder.Configuration.Bind(
        "AzureAd",
        options.ProviderOptions.Authentication);

    options.ProviderOptions.DefaultAccessTokenScopes.Add(
        "api://f9f39e83-370c-4ed6-bfac-f93c39c97542/access_as_user");
});

builder.Services.AddScoped<AuthStateService>();

builder.Services.AddScoped<AuthService>(sp =>
{
    var http = new HttpClient
    {
        BaseAddress = new Uri(apiAddress)
    };

    return new AuthService(http);
});

// =====================================
// APPLICATION SERVICES
// =====================================

builder.Services.AddScoped<FridgeService>();
builder.Services.AddScoped<FridgeItemsApiService>();
builder.Services.AddScoped<ProductsApiService>();
builder.Services.AddScoped<RecipesApiService>();
builder.Services.AddScoped<ShoppingItemApiService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<ProfileApiService>();
builder.Services.AddScoped<NutritionProfileService>();

// =====================================
// SIGNALR SERVICES
// =====================================

builder.Services.AddScoped<FridgeSignalRService>();
builder.Services.AddScoped<ProfileSignalRService>();
builder.Services.AddScoped<
    IShoppingListSignalRService,
    ShoppingListSignalRService>();

// =====================================
// BUILD APPLICATION
// =====================================

var host = builder.Build();

// =====================================
// LOAD SAVED LANGUAGE
// =====================================

var js = host.Services.GetRequiredService<IJSRuntime>();

var savedCulture = await js.InvokeAsync<string>(
    "fridgeCulture.get"
);

if (savedCulture != "uk-UA" && savedCulture != "en-US")
{
    savedCulture = "uk-UA";
}

var culture = new CultureInfo(savedCulture);

CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;
CultureInfo.CurrentCulture = culture;
CultureInfo.CurrentUICulture = culture;

// =====================================
// RUN APPLICATION
// =====================================

await host.RunAsync();
