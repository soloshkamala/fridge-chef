using Xunit;
using FridgeChef.Api.Features.Recipes.Endpoints;

namespace FridgeChef.Tests;

public class RecipeRecommendationTests
{
    [Theory]
    [InlineData(250, 200, 1)]
    [InlineData(200, 200, 1)]
    [InlineData(190, 200, 1)]
    [InlineData(180, 200, 1)]
    [InlineData(179, 200, 0.895)]
    [InlineData(150, 200, 0.75)]
    [InlineData(50, 200, 0.25)]
    [InlineData(0, 200, 0)]
    [InlineData(100, 0, 0)]
    public void CalculatesIngredientScore(
        double available,
        double required,
        double expected)
    {
        var result = GetRecommendedRecipesEndpoint.CalculateScore(
            (decimal)available,
            (decimal)required,
            "г");

        Assert.Equal((decimal)expected, result);
    }

    [Theory]
    [InlineData(1, "кг", "г", 1000)]
    [InlineData(500, "г", "кг", 0.5)]
    [InlineData(1, "л", "мл", 1000)]
    [InlineData(500, "мл", "л", 0.5)]
    [InlineData(2, "ч. л.", "мл", 10)]
    [InlineData(2, "ст. л.", "мл", 30)]
    [InlineData(3, "шт", "шт", 3)]
    [InlineData(200, "г", "г", 200)]
    public void ConvertsCompatibleUnits(
        double quantity,
        string from,
        string to,
        double expected)
    {
        var result = GetRecommendedRecipesEndpoint.ConvertQuantity(
            (decimal)quantity, from, to);

        Assert.True(result.HasValue);
        Assert.Equal((decimal)expected, result.Value);
    }

    [Theory]
    [InlineData("г", "мл")]
    [InlineData("кг", "шт")]
    [InlineData("шт", "зубч.")]
    [InlineData("дрібка", "г")]
    public void RejectsIncompatibleUnits(
        string from,
        string to)
    {
        var result = GetRecommendedRecipesEndpoint.ConvertQuantity(
            100m, from, to);

        Assert.Null(result);
    }

    [Fact]
    public void DoesNotApplyToleranceToPieces()
    {
        var result = GetRecommendedRecipesEndpoint.CalculateScore(
            9m, 10m, "шт");

        Assert.Equal(0.9m, result);
    }

    [Fact]
    public void ExcessDoesNotCompensateForMissingIngredients()
    {
        var first = GetRecommendedRecipesEndpoint.CalculateScore(
            500m, 100m, "г");

        var second = GetRecommendedRecipesEndpoint.CalculateScore(
            0m, 100m, "г");

        var percentage = (first + second) / 2m * 100m;

        Assert.Equal(50m, percentage);
    }
}