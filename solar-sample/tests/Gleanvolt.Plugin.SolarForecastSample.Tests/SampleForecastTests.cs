using Gleanvolt.Plugins;
using Gleanvolt.Providers.Client;
using Gleanvolt.Providers.Contracts;
using Gleanvolt.Providers.Contracts.SolarForecast;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Gleanvolt.Plugin.SolarForecastSample.Tests;

/// <summary>
/// The sample's curve and its one setting, the peak. The curve's checks were Gleanvolt's hub tests while the sample
/// lived in its repository (gleanvolt#388); they are the sample's own now.
/// </summary>
public sealed class SampleForecastTests : IDisposable
{
    private static readonly PvSite Prague = new(50.08, 14.42, 5, 180, 35, "Europe/Prague");

    // 10:00 in Prague on 2026-11-15: the sun is up.
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 15, 9, 0, 0, TimeSpan.Zero));
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gleanvolt-solar-sample-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void TheCurvePeaksAtSolarNoonNearTheShareOfTheInstalledKwp()
    {
        var (forecast, _) = Forecast();

        var data = forecast.Build(Prague, _time.GetUtcNow());

        // Sampled at each period's middle, so a little under the curve's peak at solar noon.
        var peak = data.Periods.Max(period => period.PowerWatts);
        Assert.InRange(peak, 0.95 * SampleForecast.PeakShare * 5000, SampleForecast.PeakShare * 5000);
    }

    [Fact]
    public void TheCurveIsSevenDaysOfHalfHoursFromLocalMidnightAndDarkAtNight()
    {
        var (forecast, _) = Forecast();

        var data = forecast.Build(Prague, _time.GetUtcNow());

        Assert.Equal(7 * 48, data.Periods.Count);
        Assert.All(data.Periods, period => Assert.Equal(TimeSpan.FromMinutes(30), period.Length));
        // The first period ends 00:30 Prague time (23:30 UTC the day before): dark.
        Assert.Equal(new DateTimeOffset(2026, 11, 14, 23, 30, 0, TimeSpan.Zero), data.Periods[0].End);
        Assert.Equal(0, data.Periods[0].PowerWatts);
        Assert.Equal(_time.GetUtcNow(), data.IssuedAt);
    }

    [Fact]
    public void WithoutAKwpTheDefaultIsAssumed()
    {
        var (forecast, _) = Forecast();

        var data = forecast.Build(Prague with { InstalledKwp = null }, _time.GetUtcNow());

        Assert.InRange(data.Periods.Max(period => period.PowerWatts),
            0.95 * SampleForecast.PeakShare * SampleForecast.DefaultKwp * 1000, SampleForecast.PeakShare * SampleForecast.DefaultKwp * 1000);
    }

    [Fact]
    public void ASavedPeakChangesTheNextForecast()
    {
        var (forecast, settings) = Forecast();
        var before = forecast.Build(Prague, _time.GetUtcNow()).Periods.Max(period => period.PowerWatts);

        settings.Get("peakWatts").Save("2000");
        var after = forecast.Build(Prague, _time.GetUtcNow()).Periods.Max(period => period.PowerWatts);

        Assert.InRange(after, 0.95 * 2000, 2000);
        Assert.True(before > after);

        // Emptied: the default again.
        settings.Get("peakWatts").Clear();
        Assert.Equal(before, forecast.Build(Prague, _time.GetUtcNow()).Periods.Max(period => period.PowerWatts));
    }

    [Fact]
    public void ThePeakCanComeFromTheConfigurationToo()
    {
        var (forecast, _) = Forecast(("SolarForecastSample:PeakWatts", "1500"));

        var peak = forecast.Build(Prague, _time.GetUtcNow()).Periods.Max(period => period.PowerWatts);

        Assert.InRange(peak, 0.95 * 1500, 1500);
    }

    [Theory]
    [InlineData("2000", 2000)]
    [InlineData(" 1500.5 ", 1500.5)]
    [InlineData("1500,5", 1500.5)]
    public void APositiveNumberIsAPeak(string text, double expected)
    {
        Assert.True(SampleForecast.TryParsePeak(text, out var watts));
        Assert.Equal(expected, watts);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void AnythingElseIsNotAPeak(string text) => Assert.False(SampleForecast.TryParsePeak(text, out _));

    [Fact]
    public async Task AnAnswerIsHealthyAndSaysWhenItWasSent()
    {
        var (forecast, _) = Forecast();

        var data = await forecast.GetForecastAsync(Prague, CancellationToken.None);

        Assert.Equal(_time.GetUtcNow(), data.IssuedAt);
        Assert.True(forecast.Status!.Healthy);
        Assert.Equal(_time.GetUtcNow(), forecast.LastPublishedAt);
    }

    private (SampleForecast Forecast, PluginSettings Settings) Forecast(params (string Key, string Value)[] configured)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configured.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build();
        var plugin = new PluginInfo("solar-forecast-sample", "Solar forecast sample", "SolarForecastSample", 8104) { PageAssembly = typeof(SampleForecast).Assembly };
        var settings = new PluginSettings(new ProviderSecretStore(_directory), configuration, plugin);

        return (new SampleForecast(_time, settings), settings);
    }
}
