using Gleanvolt.Plugins;
using Gleanvolt.Providers.Client;
using Gleanvolt.Providers.Contracts.Tariff;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Gleanvolt.Plugin.TariffSample.Tests;

/// <summary>
/// The sample's pattern and its two prices. The pattern's checks were Gleanvolt's hub tests while the sample lived in
/// its repository (gleanvolt#401); they are the sample's own now.
/// </summary>
public sealed class SampleTariffTests : IDisposable
{
    private static readonly TimeZoneInfo Prague = TimeZoneInfo.FindSystemTimeZoneById("Europe/Prague");
    private static readonly TariffWelcome Welcome = new() { TimeZone = "Europe/Prague", Currency = "CZK" };

    // 10:00 in Prague on a Sunday: high in the pattern, low from 13:00.
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 15, 9, 0, 0, TimeSpan.Zero));
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gleanvolt-tariff-sample-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void TheWindowsCoverTodayAndTomorrowInTheInstallationsZone()
    {
        var (tariff, _) = Tariff();

        var data = tariff.Build(Welcome, _time.GetUtcNow());

        Assert.Equal("CZK", data.Currency);
        Assert.Equal(At(15, 0), data.Windows[0].Start);
        Assert.Equal(At(17, 0), data.Windows[^1].End);
        for (var i = 1; i < data.Windows.Count; i++)
        {
            Assert.Equal(data.Windows[i - 1].End, data.Windows[i].Start);
        }
    }

    [Fact]
    public void TheDayIsLowUntilSixHighUntilOneLowUntilThreeHighUntilTenThenLow()
    {
        var (tariff, _) = Tariff();

        var windows = tariff.Build(Welcome, _time.GetUtcNow()).Windows;

        Assert.Equal(
            [
                (TariffRate.Low, At(15, 0), At(15, 6)),
                (TariffRate.High, At(15, 6), At(15, 13)),
                (TariffRate.Low, At(15, 13), At(15, 15)),
                (TariffRate.High, At(15, 15), At(15, 22)),
                // 22:00 to 06:00 is one low window across midnight.
                (TariffRate.Low, At(15, 22), At(16, 6)),
                (TariffRate.High, At(16, 6), At(16, 13)),
                (TariffRate.Low, At(16, 13), At(16, 15)),
                (TariffRate.High, At(16, 15), At(16, 22)),
                (TariffRate.Low, At(16, 22), At(17, 0)),
            ],
            windows.Select(window => (window.Rate, window.Start, window.End)));
    }

    [Fact]
    public void NoPricesMeansEveryWindowIsPricedByTheOwner()
    {
        var (tariff, _) = Tariff();

        Assert.All(tariff.Build(Welcome, _time.GetUtcNow()).Windows, window => Assert.Null(window.PricePerKwh));
    }

    [Fact]
    public void SavedPricesArePublishedOnTheirWindows()
    {
        var (tariff, settings) = Tariff();
        settings.Get("lowPrice").Save("2.1");
        settings.Get("highPrice").Save("4,8");

        var windows = tariff.Build(Welcome, _time.GetUtcNow()).Windows;

        Assert.All(windows.Where(window => window.Rate == TariffRate.Low), window => Assert.Equal(2.1m, window.PricePerKwh));
        Assert.All(windows.Where(window => window.Rate == TariffRate.High), window => Assert.Equal(4.8m, window.PricePerKwh));
    }

    [Fact]
    public void AnEmptyPriceIsTheOwnersSharedPrice()
    {
        var (tariff, settings) = Tariff();
        settings.Get("lowPrice").Save("-0.5");

        var windows = tariff.Build(Welcome, _time.GetUtcNow()).Windows;

        // A negative price is a price; the high windows have none, so Gleanvolt uses the owner's.
        Assert.All(windows.Where(window => window.Rate == TariffRate.Low), window => Assert.Equal(-0.5m, window.PricePerKwh));
        Assert.All(windows.Where(window => window.Rate == TariffRate.High), window => Assert.Null(window.PricePerKwh));

        settings.Get("lowPrice").Clear();
        Assert.All(tariff.Build(Welcome, _time.GetUtcNow()).Windows, window => Assert.Null(window.PricePerKwh));
    }

    [Fact]
    public void PricesCanComeFromTheConfigurationToo()
    {
        var (tariff, _) = Tariff(("TariffSample:LowPrice", "1.5"));

        Assert.All(tariff.Build(Welcome, _time.GetUtcNow()).Windows.Where(window => window.Rate == TariffRate.Low), window => Assert.Equal(1.5m, window.PricePerKwh));
    }

    [Fact]
    public void NoExportPricesMeansEveryWindowsExportIsPricedByTheOwner()
    {
        var (tariff, _) = Tariff();

        Assert.All(tariff.Build(Welcome, _time.GetUtcNow()).Windows, window => Assert.Null(window.ExportPricePerKwh));
    }

    [Fact]
    public void SavedExportPricesArePublishedOnTheirWindows()
    {
        var (tariff, settings) = Tariff();
        settings.Get("lowExportPrice").Save("0.4");
        settings.Get("highExportPrice").Save("-0,2");

        var windows = tariff.Build(Welcome, _time.GetUtcNow()).Windows;

        // An export price is independent of the import price: these windows have none, so Gleanvolt uses the owner's.
        Assert.All(windows.Where(window => window.Rate == TariffRate.Low), window => Assert.Equal(0.4m, window.ExportPricePerKwh));
        Assert.All(windows.Where(window => window.Rate == TariffRate.High), window => Assert.Equal(-0.2m, window.ExportPricePerKwh));
        Assert.All(windows, window => Assert.Null(window.PricePerKwh));
    }

    [Fact]
    public void ExportPricesCanComeFromTheConfigurationToo()
    {
        var (tariff, _) = Tariff(("TariffSample:HighExportPrice", "1.25"));

        Assert.All(tariff.Build(Welcome, _time.GetUtcNow()).Windows.Where(window => window.Rate == TariffRate.High), window => Assert.Equal(1.25m, window.ExportPricePerKwh));
    }

    [Fact]
    public void TheMidnightJoinKeepsTheExportPrice()
    {
        var (tariff, settings) = Tariff();
        settings.Get("lowExportPrice").Save("0.4");

        var night = tariff.Build(Welcome, _time.GetUtcNow()).Windows.Single(window => window.Start == At(15, 22));

        Assert.Equal(At(16, 6), night.End);
        Assert.Equal(0.4m, night.ExportPricePerKwh);
    }

    [Theory]
    [InlineData("2.1", 2.1)]
    [InlineData("2,1", 2.1)]
    [InlineData(" -0.5 ", -0.5)]
    [InlineData("0", 0)]
    public void ADecimalNumberIsAPrice(string text, double expected)
    {
        Assert.True(SampleTariff.TryParsePrice(text, out var price));
        Assert.Equal((decimal)expected, price);
    }

    [Theory]
    [InlineData("")]
    [InlineData("cheap")]
    [InlineData("1.2.3")]
    public void AnythingElseIsNotAPrice(string text) => Assert.False(SampleTariff.TryParsePrice(text, out _));

    [Fact]
    public async Task AnAnswerIsHealthyAndSaysWhenItWasSent()
    {
        var (tariff, _) = Tariff();

        var data = await tariff.GetTariffAsync(Welcome, CancellationToken.None);

        Assert.Equal(_time.GetUtcNow(), data.IssuedAt);
        Assert.True(tariff.Status!.Healthy);
        Assert.Equal(_time.GetUtcNow(), tariff.LastPublishedAt);
    }

    // The Prague time on the 15th (or later) of November 2026, as an instant.
    private static DateTimeOffset At(int day, int hour) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 11, day, 0, 0, 0).AddHours(hour), Prague) is var utc ? new DateTimeOffset(utc) : default;

    private (SampleTariff Tariff, PluginSettings Settings) Tariff(params (string Key, string Value)[] configured)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configured.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build();
        var plugin = new PluginInfo("tariff-sample", "Tariff sample", "TariffSample", 8105) { PageAssembly = typeof(SampleTariff).Assembly };
        var settings = new PluginSettings(new ProviderSecretStore(_directory), configuration, plugin);

        return (new SampleTariff(_time, settings), settings);
    }
}
