using System.Net;
using System.Net.Http.Json;
using FridgeChef.Models;

namespace FridgeChef.Services;

public sealed class NutritionProfileService(HttpClient http)
{
    public async Task<NutritionProfile?> GetMineAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(
            "api/nutrition-profile/me",
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<NutritionProfile>(
            cancellationToken: cancellationToken);
    }

    public async Task<NutritionProfile> SaveMineAsync(
        NutritionProfile profile,
        CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsJsonAsync(
            "api/nutrition-profile/me",
            profile,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<NutritionProfile>(
            cancellationToken: cancellationToken))
            ?? throw new InvalidOperationException(
                "The API returned an empty nutrition profile.");
    }
}
