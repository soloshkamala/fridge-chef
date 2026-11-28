using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace Server.Tests;

public class AuthTracingIntegrationTests
{
    [Theory]
    [InlineData(true, "success")]
    [InlineData(false, "invalid_credentials")]
    public async Task Login_CreatesExpectedActivity(
        bool validCredentials,
        string expectedResult)
    {
        using var factory = new ApiFactory
        {
            UseTestAuthentication = true
        };
        using var client = factory.CreateClient();

        var email = $"tracing-{Guid.NewGuid():N}@example.com";
        const string password = "TestPassword123!";

        var registration = await client.PostAsJsonAsync(
            "/api/users",
            new
            {
                Email = email,
                Password = password,
                DisplayName = "Tracing Test User"
            });

        Assert.Equal(
            HttpStatusCode.Created,
            registration.StatusCode);

        var activities = new ConcurrentQueue<Activity>();

        using var listener = new ActivityListener
        {
            ShouldListenTo = source =>
                source.Name == "FridgeChef.Api.Auth",

            Sample = (
                ref ActivityCreationOptions<ActivityContext> options
            ) => ActivitySamplingResult.AllDataAndRecorded,

            ActivityStopped = activity =>
                activities.Enqueue(activity)
        };

        ActivitySource.AddActivityListener(listener);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new
            {
                Email = email,
                Password = validCredentials
                    ? password
                    : "WrongPassword123!"
            });

        Assert.Equal(
            validCredentials
                ? HttpStatusCode.OK
                : HttpStatusCode.Unauthorized,
            response.StatusCode);

        var activity = Assert.Single(
            activities.Where(a =>
                a.OperationName == "Auth.Login" &&
                Equals(a.GetTagItem("auth.result"), expectedResult)));

        Assert.Equal(
            "password",
            activity.GetTagItem("auth.method"));

        Assert.Equal(
            expectedResult,
            activity.GetTagItem("auth.result"));

        if (validCredentials)
        {
            Assert.Equal(
                ActivityStatusCode.Ok,
                activity.Status);
        }

        Assert.DoesNotContain(
            activity.TagObjects,
            tag => Equals(tag.Value, password) ||
                   Equals(tag.Value, email));
    }
}
