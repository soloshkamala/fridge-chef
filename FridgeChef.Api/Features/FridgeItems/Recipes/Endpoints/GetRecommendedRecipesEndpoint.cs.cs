
using System.Security.Claims;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using FridgeChef.Api.Data;
using FridgeChef.Api.Features.Recipes.Models;
using FridgeChef.Api.Services;

namespace FridgeChef.Api.Features.Recipes.Endpoints;

public static class GetRecommendedRecipesEndpoint
{
    private const decimal Tolerance = 0.10m;

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/recommended", async (
            HttpRequest request,
            FridgeChefDbContext dbContext,
            ClaimsPrincipal user,
            CurrentUserService currentUserService,
            CancellationToken cancellationToken) =>
        {
            var userId = await currentUserService.GetUserIdAsync(user);

            if (userId == null)
            {
                return Results.Unauthorized();
            }

            var isEnglish = CatalogLocalizationService.IsEnglish(request);

            var culture = CultureInfo.GetCultureInfo(
                isEnglish ? "en-US" : "uk-UA");

            var fridgeItems = await dbContext.FridgeItems
                .AsNoTracking()
                .Where(item => item.UserId == userId.Value)
                .Include(item => item.Unit)
                .ToListAsync(cancellationToken);

            var fridgeProducts = fridgeItems
                .ToLookup(item => item.ProductId);

            var recipes = await dbContext.Recipes
                .AsNoTracking()
                .Include(recipe => recipe.Category)
                .Include(recipe => recipe.Ingredients)
                    .ThenInclude(ingredient => ingredient.Product)
                .Include(recipe => recipe.Ingredients)
                    .ThenInclude(ingredient => ingredient.Unit)
                .ToListAsync(cancellationToken);

            var result = recipes.Select(recipe =>
            {
                var requiredIngredients = recipe.Ingredients
                    .Where(ingredient =>
                        !ingredient.Product.IsPantryStaple)
                    .ToList();

                var availableIngredients = new List<string>();
                var missingIngredients = new List<string>();

                decimal totalScore = 0;

                foreach (var ingredient in requiredIngredients)
                {
                    var name = CatalogLocalizationService.Translate(
                        ingredient.Product.Name,
                        ingredient.Product.NameEn,
                        isEnglish);

                    var unit = CatalogLocalizationService.Translate(
                        ingredient.Unit.ShortName,
                        ingredient.Unit.ShortNameEn,
                        isEnglish);

                    decimal requiredQuantity = ingredient.Quantity;
                    decimal availableQuantity = 0;

                    bool hasIncompatibleUnits = false;

                    foreach (var item in fridgeProducts[ingredient.ProductId])
                    {
                        var convertedQuantity = ConvertQuantity(
                            item.Quantity,
                            item.Unit.ShortName,
                            ingredient.Unit.ShortName);

                        if (convertedQuantity.HasValue)
                        {
                            availableQuantity += convertedQuantity.Value;
                        }
                        else
                        {
                            hasIncompatibleUnits = true;
                        }
                    }

                    if (requiredQuantity <= 0)
                    {
                        continue;
                    }

                    var score = CalculateScore(
                        availableQuantity,
                        requiredQuantity,
                        ingredient.Unit.ShortName);

                    totalScore += score;

                    if (availableQuantity > 0)
                    {
                        availableIngredients.Add(
                            $"{name}: {availableQuantity.ToString("0.####", culture)} {unit}");
                    }

                    var missingQuantity = Math.Max(
                        0m, requiredQuantity - availableQuantity);

                    if (missingQuantity > 0)
                    {
                        var missingText =
                            $"{name}: {missingQuantity.ToString("0.####", culture)} {unit}";

                        if (hasIncompatibleUnits)
                        {
                            missingText += isEnglish
                                ? " (check units)"
                                : " (уточніть одиниці)";
                        }
                        else if (score == 1m)
                        {
                            missingText += isEnglish
                                ? " (within tolerance)"
                                : " (допустиме відхилення)";
                        }

                        missingIngredients.Add(missingText);
                    }
                }

                decimal matchPercentage =
                    requiredIngredients.Count == 0
                        ? 0
                        : totalScore / requiredIngredients.Count * 100;

                return new RecommendedRecipeResponse
                {
                    Recipe = RecipeResponseMapper.Map(recipe, isEnglish),
                    AvailableIngredients = availableIngredients,
                    MissingIngredients = missingIngredients,
                    MatchPercentage = Math.Round(matchPercentage, 2)
                };
            })
            .Where(recipe => recipe.MatchPercentage > 0)
            .OrderByDescending(recipe => recipe.MatchPercentage)
            .ThenBy(recipe => recipe.Recipe.Id)
            .ToList();

            return Results.Ok(result);
        });
    }

    public static decimal CalculateScore(
        decimal available,
        decimal required,
        string unit)
    {
        if (required <= 0 || available <= 0)
        {
            return 0m;
        }

        if (available >= required)
        {
            return 1m;
        }

        var tolerance = unit == "шт" ||
                        unit == "шт." ||
                        unit == "зубч."
            ? 0m
            : Tolerance;

        if (available >= required * (1m - tolerance))
        {
            return 1m;
        }

        return available / required;
    }

    public static decimal? ConvertQuantity(
        decimal quantity,
        string fromUnit,
        string toUnit)
    {
        if (fromUnit == toUnit)
        {
            return quantity;
        }

        var from = GetUnitInfo(fromUnit);
        var to = GetUnitInfo(toUnit);

        if (from.Dimension == "" ||
            from.Dimension != to.Dimension)
        {
            return null;
        }

        return quantity * from.Factor / to.Factor;
    }

    private static (string Dimension, decimal Factor) GetUnitInfo(
        string unit)
    {
        return unit.Trim() switch
        {
            "г" => ("mass", 1m),
            "кг" => ("mass", 1000m),
            "мл" => ("volume", 1m),
            "л" => ("volume", 1000m),
            "ч. л." => ("volume", 5m),
            "ст. л." => ("volume", 15m),
            "шт" => ("count", 1m),
            "шт." => ("count", 1m),
            _ => ("", 1m)
        };
    }
}
