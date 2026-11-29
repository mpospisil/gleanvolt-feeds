using System.Net;
using Bunit;
using Gleanvolt.Feeds;
using Gleanvolt.Plugin.OpenWeather.Pages;
using Gleanvolt.Providers.Contracts;
using Gleanvolt.Providers.Contracts.Weather;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Gleanvolt.Plugin.OpenWeather.Tests;

/// <summary>
/// The plugin's page in the feed layer's frame, with the host's own services (built, never started) and a fake
/// OpenWeatherMap behind the key check.
/// </summary>
public sealed class HomePageTests : BunitContext
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gleanvolt-openweather-page-" + Guid.NewGuid().ToString("N"));
    private readonly OpenWeatherFixture.Stub _openWeather = new(HttpStatusCode.OK, OpenWeatherFixture.Sample);
    private readonly WebApplication _host;

    public HomePageTests()
    {
        var plugin = new PluginInfo("openweather", "OpenWeather", "OpenWeather", 8096) { PageAssembly = typeof(OpenWeatherFeed).Assembly };
        var builder = FeedPluginHost.CreateWeatherBuilder<OpenWeatherFeed>(
            [$"--DataDirectory={_directory}", "--Urls=http://127.0.0.1:0"], plugin);

        // As Program.cs has them, with the fake OpenWeatherMap behind the client.
        var options = new OpenWeatherOptions();
        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(new OpenWeatherClient(
            new HttpClient(_openWeather, disposeHandler: false) { BaseAddress = new Uri(options.BaseUrl) }, options));
        builder.Services.AddSingleton<ApiKey>();

        // The services only: the page is rendered here, not served, so nothing is mapped or started.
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
    public async Task ThePageShowsTheKeySectionInTheFeedFrame()
    {
        var feed = _host.Services.GetRequiredService<OpenWeatherFeed>();
        Assert.Same(feed, _host.Services.GetRequiredService<PluginFeed>());

        // No key yet: Gleanvolt's first request finds none.
        Assert.Null(await feed.GetReadingAsync(new WeatherSite(49.2678, 16.5295, "Europe/Prague"), CancellationToken.None));
        Assert.Equal(ProviderStatusCodes.NotSetUp, feed.Status!.Code);

        var page = Render<Home>();

        Assert.Contains("There is no OpenWeatherMap key", page.Find("#status").TextContent, StringComparison.Ordinal);
        var markup = page.Markup;
        Assert.True(
            markup.IndexOf("id=\"status\"", StringComparison.Ordinal) < markup.IndexOf("id=\"reading-none\"", StringComparison.Ordinal)
            && markup.IndexOf("id=\"reading-none\"", StringComparison.Ordinal) < markup.IndexOf("id=\"api-key\"", StringComparison.Ordinal),
            "the frame's status, then the plugin's own view, then the key under Settings");

        page.Find("#api-key").Input("owm-page-key");
        page.Find("#key-save").Click();

        page.WaitForAssertion(() => Assert.Equal("Saved. OpenWeatherMap accepted the key.", page.Find("#key-message").TextContent));
        Assert.Equal(ApiKeySource.Page, _host.Services.GetRequiredService<ApiKey>().Source);
        Assert.NotEqual(ProviderStatusCodes.NotSetUp, feed.Status?.Code);
        page.WaitForAssertion(() => Assert.DoesNotContain("There is no OpenWeatherMap key", page.Find("#status").TextContent, StringComparison.Ordinal));
        Assert.Contains("appid=owm-page-key", _openWeather.LastRequest!.RequestUri!.ToString());
    }
}
