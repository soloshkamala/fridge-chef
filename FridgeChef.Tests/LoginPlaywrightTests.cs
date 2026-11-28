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
            Page.Locator("input[type='email']"))
            .ToBeVisibleAsync();

        await Assertions.Expect(
            Page.Locator("input[type='password']"))
            .ToBeVisibleAsync();

        await Assertions.Expect(
            Page.Locator(".microsoft-login"))
            .ToBeVisibleAsync();

        await Assertions.Expect(
            Page.Locator(".login-card .btn-primary"))
            .ToBeVisibleAsync();
    }

    [Fact]
    public async Task LoginPage_EmptyFields_ShowsError()
    {
        await OpenLoginAsync();

        await Page.Locator(".login-card .btn-primary")
            .ClickAsync();

        await Assertions.Expect(
            Page.Locator(".login-card .alert-danger"))
            .ToContainTextAsync(
                "Заповніть Email та пароль.");
    }

    [Fact]
    public async Task LoginPage_InvalidCredentials_ShowsError()
    {
        await OpenLoginAsync();

        await Page.Locator("input[type='email']")
            .FillAsync("unknown-user@example.com");

        await Page.Locator("input[type='password']")
            .FillAsync("InvalidTestPassword123!");

        await Page.Locator(".login-card .btn-primary")
            .ClickAsync();

        await Assertions.Expect(
            Page.Locator(".login-card .alert-danger"))
            .ToContainTextAsync(
                "Неправильний Email або пароль.");
    }

    [Fact]
    public async Task LoginPage_SwitchToRegistration()
    {
        await OpenLoginAsync();

        await Page.Locator(".login-tabs button")
            .Nth(1)
            .ClickAsync();

        await Assertions.Expect(
            Page.Locator(".login-card input"))
            .ToHaveCountAsync(3);

        await Page.Locator(".login-tabs button")
            .Nth(0)
            .ClickAsync();

        await Assertions.Expect(
            Page.Locator(".login-card input"))
            .ToHaveCountAsync(2);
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
    public async Task LoginPage_ValidCredentials_RedirectsToProfile()
    {
        var email = $"login-{Guid.NewGuid():N}@example.com";
        const string password = "TestPassword123!";

        using var client = new HttpClient();

        var registration = await client.PostAsJsonAsync(
            "http://localhost:5039/api/users",
            new
            {
                Email = email,
                Password = password,
                DisplayName = "Login Test User"
            });

        Assert.Equal(
            System.Net.HttpStatusCode.Created,
            registration.StatusCode);

        await OpenLoginAsync();

        await Page.Locator("input[type='email']")
            .FillAsync(email);

        await Page.Locator("input[type='password']")
            .FillAsync(password);

        await Page.Locator(".login-card .btn-primary")
            .ClickAsync();

        await Assertions.Expect(Page)
            .ToHaveURLAsync(
                new System.Text.RegularExpressions.Regex(
                    @"/profile/?$"));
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
