using System.Net.Http.Json;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using FridgeChef.Tests.Helpers;
using Xunit;

namespace FridgeChef.Tests;

[Collection("Playwright E2E")]
public class LoginPlaywrightTests
    : PageTest, IClassFixture<FridgePlaywrightFixture>
{
    private const string LoginUrl =
        "http://localhost:5050/login";

    private async Task OpenLoginAsync()
    {
        await Page.GotoAsync(LoginUrl);

        await Assertions.Expect(
            Page.Locator(".login-card"))
            .ToBeVisibleAsync(new()
            {
                Timeout = 30000
            });
    }

    [Fact]
    public async Task LoginPage_DisplaysCorrectly()
    {
        await OpenLoginAsync();

        await Assertions.Expect(
            Page.Locator(".login-brand"))
            .ToBeVisibleAsync();

        await Assertions.Expect(
            Page.Locator(".microsoft-login"))
            .ToBeVisibleAsync();
    }

    [Fact]
    public async Task LoginPage_DoesNotDisplayEmailForm()
    {
        await OpenLoginAsync();

        await Assertions.Expect(
            Page.Locator(".login-card input[type='email']"))
            .ToHaveCountAsync(0);

        await Assertions.Expect(
            Page.Locator(".login-card input[type='password']"))
            .ToHaveCountAsync(0);
    }

    [Fact]
    public async Task LoginPage_DoesNotDisplayRegistrationTabs()
    {
        await OpenLoginAsync();

        await Assertions.Expect(
            Page.Locator(".login-tabs"))
            .ToHaveCountAsync(0);
    }

    [Fact]
    public async Task LoginPage_MicrosoftButton_HasCorrectLink()
    {
        await OpenLoginAsync();

        await Assertions.Expect(
            Page.Locator(".microsoft-login"))
            .ToHaveAttributeAsync(
                "href",
                "/authentication/login");
    }

    [Fact]
    public async Task AnonymousUser_CannotAccessProfile()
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
                            return null;
                        },
                        signIn: async function () {
                            return { status: "redirect" };
                        }
                    };
                    """
                });
            });

        await Page.GotoAsync(
            "http://localhost:5050/profile");

        await Assertions.Expect(Page)
            .ToHaveURLAsync(
                new System.Text.RegularExpressions.Regex(
                    @"/authentication/login(?:\?|$)"),
                new() { Timeout = 30000 });
    }

    [Fact]
    public async Task Login_CookieSession_AndLogout_WorkCorrectly()
    {
        var email = $"session-{Guid.NewGuid():N}@example.com";
        const string password = "TestPassword123!";

        using var handler = new HttpClientHandler
        {
            CookieContainer = new System.Net.CookieContainer()
        };

        using var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost:5039/")
        };

        var registration = await client.PostAsJsonAsync(
            "api/users",
            new
            {
                Email = email,
                Password = password,
                DisplayName = "Session Test User"
            });

        Assert.Equal(
            System.Net.HttpStatusCode.Created,
            registration.StatusCode);

        using var loginHandler = new HttpClientHandler();
        using var loginClient = new HttpClient(loginHandler)
        {
            BaseAddress = client.BaseAddress
        };

        var login = await loginClient.PostAsJsonAsync(
            "api/auth/login",
            new
            {
                Email = email,
                Password = password
            });

        Assert.Equal(
            System.Net.HttpStatusCode.OK,
            login.StatusCode);

        var session = await loginClient.GetAsync(
            "api/auth/session");

        Assert.Equal(
            System.Net.HttpStatusCode.OK,
            session.StatusCode);

        var body = await session.Content.ReadAsStringAsync();

        Assert.Contains(email, body);

        var logout = await loginClient.PostAsync(
            "api/auth/logout", null);

        Assert.Equal(
            System.Net.HttpStatusCode.NoContent,
            logout.StatusCode);

        var sessionAfterLogout = await loginClient.GetAsync(
            "api/auth/session");

        Assert.Equal(
            System.Net.HttpStatusCode.Unauthorized,
            sessionAfterLogout.StatusCode);
    }
}
