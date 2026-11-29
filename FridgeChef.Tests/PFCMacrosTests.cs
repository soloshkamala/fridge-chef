using Bunit;
using FridgeChef.Pages;
using System.Globalization;
using FridgeChef.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using Xunit;

namespace FridgeChef.Tests
{
    public class PFCMacrosTests : MudTestContext
    {
        [Fact]
        public void PFCMacrosPage_ShouldRenderTitleAndElements()
        {
            // Встановлюємо українську локалізацію
            var culture = new CultureInfo("uk-UA");
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            RegisterNutritionProfileService(new NutritionProfileHandler());

            // Arrange & Act — рендеримо сторінку
            var cut = Render<PFCMacros>();

            // Assert — перевіряємо наявність заголовок та тексту на сторінці
            var markup = cut.Markup;
            Assert.Contains("Калькулятор КБЖВ", markup);
        }

        [Fact]
        public void PFCMacrosPage_LoadsSavedMeasurementsIntoForm()
        {
            Services.AddScoped(_ => new NutritionProfileService(
                new HttpClient(new NutritionProfileHandler(
                    """{"age":28,"height":172.5,"weight":68.4}"""))
                {
                    BaseAddress = new Uri("http://localhost/")
                }));

            var cut = Render<PFCMacros>();

            cut.WaitForAssertion(() =>
            {
                Assert.Equal("28", cut.Find("#age").GetAttribute("value"));
                Assert.Equal("172.5", cut.Find("#height").GetAttribute("value"));
                Assert.Equal("68.4", cut.Find("#weight").GetAttribute("value"));
            });
        }

        [Fact]
        public void PFCMacrosPage_LeavesMeasurementsEmptyWhenNoneAreSaved()
        {
            RegisterNutritionProfileService(new NutritionProfileHandler());

            var cut = Render<PFCMacros>();

            cut.WaitForAssertion(() =>
            {
                Assert.Empty(cut.Find("#age").GetAttribute("value") ?? "");
                Assert.Empty(cut.Find("#height").GetAttribute("value") ?? "");
                Assert.Empty(cut.Find("#weight").GetAttribute("value") ?? "");
                Assert.DoesNotContain("Не вдалося завантажити", cut.Markup);
            });
        }

        private void RegisterNutritionProfileService(HttpMessageHandler handler)
        {
            Services.AddScoped(_ => new NutritionProfileService(
                new HttpClient(handler)
                {
                    BaseAddress = new Uri("http://localhost/")
                }));
        }

        private sealed class NutritionProfileHandler(string? json = null)
            : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var response = json is null
                    ? new HttpResponseMessage(HttpStatusCode.NoContent)
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            json,
                            Encoding.UTF8,
                            "application/json")
                    };

                return Task.FromResult(response);
            }
        }
    }
}