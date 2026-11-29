using System.Security.Claims;
using FridgeChef.Api.Data;
using FridgeChef.Api.Data.Entities;
using FridgeChef.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FridgeChef.Api.Features.NutritionProfiles;

public static class NutritionProfileEndpoints
{
    public static RouteGroupBuilder MapNutritionProfileEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/nutrition-profile");

        group.MapGet("/me", GetMine)
            .RequireAuthorization("ApiRead");

        group.MapPut("/me", SaveMine)
            .RequireAuthorization("ApiWrite");

        return group;
    }

    private static async Task<IResult> GetMine(
        ClaimsPrincipal user,
        FridgeChefDbContext db,
        CurrentUserService currentUser)
    {
        var userId = await currentUser.GetUserIdAsync(user);
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var profile = await db.NutritionProfiles
            .AsNoTracking()
            .Where(x => x.UserId == userId.Value)
            .Select(x => new NutritionProfileDto(
                x.Age,
                x.Height,
                x.Weight))
            .FirstOrDefaultAsync();

        return profile is null
            ? Results.NoContent()
            : Results.Ok(profile);
    }

    private static async Task<IResult> SaveMine(
        NutritionProfileDto request,
        ClaimsPrincipal user,
        FridgeChefDbContext db,
        CurrentUserService currentUser)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.Age is < 14 or > 100)
        {
            errors[nameof(request.Age)] =
                ["Вік має бути від 14 до 100 років."];
        }

        if (request.Height is < 100 or > 250)
        {
            errors[nameof(request.Height)] =
                ["Зріст має бути від 100 до 250 см."];
        }

        if (request.Weight is < 30 or > 300)
        {
            errors[nameof(request.Weight)] =
                ["Вага має бути від 30 до 300 кг."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var userId = await currentUser.GetUserIdAsync(user);
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var profile = await db.NutritionProfiles
            .FirstOrDefaultAsync(x => x.UserId == userId.Value);

        if (profile is null)
        {
            profile = new NutritionProfile
            {
                UserId = userId.Value
            };
            db.NutritionProfiles.Add(profile);
        }

        profile.Age = request.Age;
        profile.Height = request.Height;
        profile.Weight = request.Weight;

        await db.SaveChangesAsync();

        return Results.Ok(new NutritionProfileDto(
            profile.Age,
            profile.Height,
            profile.Weight));
    }
}
