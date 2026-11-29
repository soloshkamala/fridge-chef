using System.Net;
using System.Net.Http.Json;
using FridgeChef.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Server.Tests;

public sealed class NutritionProfileApiTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres =
        new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("fridgechef_nutrition_test")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

    private ApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        _factory = new ApiFactory
        {
            ConnectionString = _postgres.GetConnectionString(),
            UseTestAuthentication = true
        };
        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FridgeChefDbContext>();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task GetMine_ReturnsNoContent_WhenProfileHasNotBeenSaved()
    {
        using var response = await _client.GetAsync("/api/nutrition-profile/me");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task SaveMine_CreatesAndUpdatesCurrentUsersMeasurements()
    {
        var firstSave = await _client.PutAsJsonAsync(
            "/api/nutrition-profile/me",
            new { Age = 28, Height = 172.5m, Weight = 68.4m });

        Assert.Equal(HttpStatusCode.OK, firstSave.StatusCode);

        var update = await _client.PutAsJsonAsync(
            "/api/nutrition-profile/me",
            new { Age = 29, Height = 173m, Weight = 67.8m });

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var saved = await _client.GetFromJsonAsync<NutritionProfileResponse>(
            "/api/nutrition-profile/me");

        Assert.Equal(new NutritionProfileResponse(29, 173m, 67.8m), saved);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FridgeChefDbContext>();
        Assert.Equal(1, await db.NutritionProfiles.CountAsync());

        using var otherUserRequest = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/nutrition-profile/me");
        otherUserRequest.Headers.Add("X-Test-User", "user2");
        using var otherUserResponse = await _client.SendAsync(otherUserRequest);

        Assert.Equal(HttpStatusCode.NoContent, otherUserResponse.StatusCode);
    }

    [Fact]
    public async Task SaveMine_RejectsMeasurementsOutsideSupportedRanges()
    {
        using var response = await _client.PutAsJsonAsync(
            "/api/nutrition-profile/me",
            new { Age = 13, Height = 99m, Weight = 301m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private sealed record NutritionProfileResponse(
        int Age,
        decimal Height,
        decimal Weight);
}
