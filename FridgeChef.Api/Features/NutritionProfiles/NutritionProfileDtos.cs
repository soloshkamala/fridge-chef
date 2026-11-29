namespace FridgeChef.Api.Features.NutritionProfiles;

public sealed record NutritionProfileDto(
    int Age,
    decimal Height,
    decimal Weight);
