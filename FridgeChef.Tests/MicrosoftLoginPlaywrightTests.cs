using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using FridgeChef.Tests.Helpers;
using Xunit;

namespace FridgeChef.Tests;

[Collection("Playwright E2E")]
public class MicrosoftLoginPlaywrightTests
    : PageTest, IClassFixture<FridgePlaywrightFixture>
{
    private const string ProfileUrl =
        "http://localhost:5050/profile";

    [Fact]
    public async Task MicrosoftUser_CanAccessProfile()
    {
        await ConfigureTestAuthenticationAsync();

        var profileResponse = Page.WaitForResponseAsync(
            response =>
                response.Url.Contains("/api/auth/me") &&
                response.Request.Method == "GET");

        await Page.GotoAsync(ProfileUrl);

        await Assertions.Expect(Page)
            .ToHaveURLAsync(ProfileUrl, new()
            {
                Timeout = 30000
            });

        var response = await profileResponse;

        Assert.Equal(200, response.Status);

        var body = await response.TextAsync();

        Assert.Contains("test@fridgechef.local", body);

        await Assertions.Expect(Page.Locator("body"))
            .ToContainTextAsync("Test User", new()
            {
                Timeout = 30000
            });

        await Assertions.Expect(Page.Locator("body"))
            .ToContainTextAsync("test@fridgechef.local");
    }

    private async Task ConfigureTestAuthenticationAsync()
    {
        await Context.RouteAsync(
            "**/Microsoft.Authentication.WebAssembly.Msal/AuthenticationService.js",
            async route =>
            {
                await route.FulfillAsync(new RouteFulfillOptions
                {
                    Status = 200,
                    ContentType = "application/javascript",
                    Body = """
                    window.AuthenticationService = {
                        init: async function () {},

                        getUser: async function () {
                            return {
                                name: "Test User",
                                email: "test@fridgechef.local",
                                preferred_username: "test@fridgechef.local",
                                oid: "test-object-id",
                                tid: "test-tenant-id",
                                roles: ["User"]
                            };
                        },

                        getAccessToken: async function () {
                            return {
                                status: "Success",
                                token: {
                                    value: "test-token",
                                    expires: new Date(
                                        Date.now() + 3600000
                                    ).toISOString(),
                                    grantedScopes: [
                                        "api://f9f39e83-370c-4ed6-bfac-f93c39c97542/access_as_user"
                                    ]
                                }
                            };
                        }
                    };
                    """
                });
            });
    }
}
