using Bunit;
using Gleanvolt.Feeds;
using Gleanvolt.Plugin.TariffSample.Pages;
using Gleanvolt.Plugins;
using Gleanvolt.Providers.Contracts.Tariff;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Gleanvolt.Plugin.TariffSample.Tests;

/// <summary>The sample's page in the feed layer's frame, on the host's own services (built, never started).</summary>
public sealed class HomePageTests : BunitContext
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gleanvolt-tariff-sample-page-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplication _host;

    public HomePageTests()
    {
        var plugin = new PluginInfo("tariff-sample", "Tariff sample", "TariffSample", 8105) { PageAssembly = typeof(SampleTariff).Assembly };
        var builder = FeedPluginHost.CreateTariffBuilder<SampleTariff>(
            [$"--DataDirectory={_directory}", "--Urls=http://127.0.0.1:0"], plugin);

        _host = builder.Build();
        Services.AddFallbackServiceProvider(_host.Services);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            ((IDisposable)_host).Dispose();
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ThePricesAreSavedFromThePageAndEmptyMeansTheOwnersPrice()
    {
        var feed = _host.Services.GetRequiredService<SampleTariff>();
        var settings = _host.Services.GetRequiredService<PluginSettings>();
        var welcome = new TariffWelcome { TimeZone = "Europe/Prague", Currency = "CZK" };

        var page = Render<Home>();

        Assert.True(page.Markup.IndexOf("id=\"status\"", StringComparison.Ordinal) < page.Markup.IndexOf("id=\"low-price\"", StringComparison.Ordinal));

        // Refused: not a number, nothing saved.
        page.Find("#low-price").Input("cheap");
        page.Find("#prices-save").Click();
        Assert.Contains("number", page.Find("#prices-message").TextContent, StringComparison.Ordinal);
        Assert.Null(settings.Get("lowPrice").Current);

        page.Find("#low-price").Input("2,1");
        page.Find("#high-price").Input("");
        page.Find("#prices-save").Click();

        page.WaitForAssertion(() => Assert.Contains("Saved", page.Find("#prices-message").TextContent, StringComparison.Ordinal));
        Assert.Equal("2.1", settings.Get("lowPrice").Current);
        Assert.Null(settings.Get("highPrice").Current);

        page.Find("#low-export-price").Input("0,4");
        page.Find("#prices-save").Click();

        page.WaitForAssertion(() => Assert.Equal("0.4", settings.Get("lowExportPrice").Current));
        Assert.Null(settings.Get("highExportPrice").Current);
        Assert.Equal("2.1", settings.Get("lowPrice").Current);

        var windows = (await feed.GetTariffAsync(welcome, CancellationToken.None)).Windows;
        Assert.All(windows.Where(window => window.Rate == TariffRate.Low), window => Assert.Equal(2.1m, window.PricePerKwh));
        Assert.All(windows.Where(window => window.Rate == TariffRate.High), window => Assert.Null(window.PricePerKwh));
        Assert.All(windows.Where(window => window.Rate == TariffRate.Low), window => Assert.Equal(0.4m, window.ExportPricePerKwh));
        Assert.All(windows.Where(window => window.Rate == TariffRate.High), window => Assert.Null(window.ExportPricePerKwh));
    }
}
