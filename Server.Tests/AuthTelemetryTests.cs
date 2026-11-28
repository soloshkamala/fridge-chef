using System.Diagnostics;
using FridgeChef.Api.Observability;
using Xunit;

namespace Server.Tests;

public class AuthTelemetryTests
{
    [Fact]
    public void AuthActivitySource_CreatesActivity()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source =>
                source.Name == "FridgeChef.Api.Auth",

            Sample = (
                ref ActivityCreationOptions<ActivityContext> options
            ) => ActivitySamplingResult.AllDataAndRecorded
        };

        ActivitySource.AddActivityListener(listener);

        using var activity =
            AuthTelemetry.ActivitySource.StartActivity("Auth.Login");

        Assert.NotNull(activity);

        activity.SetTag("auth.method", "password");
        activity.SetTag("auth.result", "success");
        activity.SetStatus(ActivityStatusCode.Ok);

        Assert.Equal("Auth.Login", activity.OperationName);
        Assert.Equal("password", activity.GetTagItem("auth.method"));
        Assert.Equal("success", activity.GetTagItem("auth.result"));
        Assert.Equal(ActivityStatusCode.Ok, activity.Status);
    }
}
