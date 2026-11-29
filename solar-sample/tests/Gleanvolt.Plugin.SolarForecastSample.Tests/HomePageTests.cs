using Bunit;
using Gleanvolt.Feeds;
using Gleanvolt.Plugin.SolarForecastSample.Pages;
using Gleanvolt.Plugins;
using Gleanvolt.Providers.Contracts.SolarForecast;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Gleanvolt.Plugin.SolarForecastSample.Tests;

/// <summary>The sample's page in the feed layer's frame, on the host's own services (built, never started).</summary>
public sealed class HomePageTests : BunitContext
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gleanvolt-solar-sample-page-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplication _host;

    public HomePageTests()
    {
        var plugin = new PluginInfo("solar-forecast-sample", "Solar forecast sample", "SolarForecastSample", 8104) { PageAssembly = typeof(SampleForecast).Assembly };
        var builder = FeedPluginHost.CreateSolarForecastBuilder<SampleForecast>(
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
    public async Task ThePeakIsSavedFromThePageAndUsedByTheNextForecast()
    {
        var feed = _host.Services.GetRequiredService<SampleForecast>();
        var settings = _host.Services.GetRequiredService<PluginSettings>();
        await feed.GetForecastAsync(new PvSite(50.08, 14.42, 5, 180, 35, "Europe/Prague"), CancellationToken.None);

        var page = Render<Home>();

        Assert.True(page.Markup.IndexOf("id=\"status\"", StringComparison.Ordinal) < page.Markup.IndexOf("id=\"peak-watts\"", StringComparison.Ordinal));
        Assert.Contains("3500", page.Find("#peak-in-use").TextContent, StringComparison.Ordinal);

        // Refused: not a number, nothing saved.
        page.Find("#peak-watts").Input("lots");
        page.Find("#peak-save").Click();
        Assert.Contains("positive number", page.Find("#peak-message").TextContent, StringComparison.Ordinal);
        Assert.Null(settings.Get("peakWatts").Current);

        page.Find("#peak-watts").Input("2000");
        page.Find("#peak-save").Click();

        page.WaitForAssertion(() => Assert.Contains("Saved", page.Find("#peak-message").TextContent, StringComparison.Ordinal));
        Assert.Equal("2000", settings.Get("peakWatts").Current);
        var data = await feed.GetForecastAsync(new PvSite(50.08, 14.42, 5, 180, 35, "Europe/Prague"), CancellationToken.None);
        Assert.InRange(data.Periods.Max(period => period.PowerWatts), 1900, 2000);
    }

    [Fact]
    public void ThePageSaysWhenThePeakComesFromTheConfiguration()
    {
        var plugin = new PluginInfo("solar-forecast-sample", "Solar forecast sample", "SolarForecastSample", 8104) { PageAssembly = typeof(SampleForecast).Assembly };
        var builder = FeedPluginHost.CreateSolarForecastBuilder<SampleForecast>(
            [$"--DataDirectory={_directory}-config", "--Urls=http://127.0.0.1:0", "--SolarForecastSample:PeakWatts=1500"], plugin);
        using var host = builder.Build();
        using var context = new BunitContext();
        context.Services.AddFallbackServiceProvider(host.Services);

        var page = context.Render<Home>();

        Assert.Contains("Set in the configuration (SolarForecastSample:PeakWatts).", page.Find("#peak-source").TextContent, StringComparison.Ordinal);
        if (Directory.Exists(_directory + "-config"))
        {
            Directory.Delete(_directory + "-config", recursive: true);
        }
    }
}
