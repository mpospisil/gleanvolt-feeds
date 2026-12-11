using System.Globalization;
using Bunit;
using Gleanvolt.Feeds;
using Gleanvolt.Plugin.Spotovky.Pages;
using Gleanvolt.Providers.Contracts.GridPrice;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Gleanvolt.Plugin.Spotovky.Tests;

/// <summary>
/// The plugin's page in the feed layer's frame, with the host's own services (built, never started) and a fake
/// spotovky.cz behind the client.
/// </summary>
public sealed class HomePageTests : BunitContext
{
    private static readonly GridPriceWelcome Welcome = new() { TimeZone = "Europe/Prague", Currency = "CZK" };
    private static readonly DateOnly Dec4 = new(2026, 12, 4);
    private static readonly DateOnly Dec5 = new(2026, 12, 5);
    private static readonly DateOnly Dec6 = new(2026, 12, 6);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gleanvolt-spotovky-page-" + Guid.NewGuid().ToString("N"));
    private readonly SpotovkyFixture.Stub _spotovky = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 5, 14, 0, 0, TimeSpan.Zero));
    private readonly WebApplication _host;
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

    public HomePageTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");

        var plugin = new PluginInfo("spotovky", "Spotovky", SpotovkyOptions.SectionName, 8106) { PageAssembly = typeof(SpotovkyFeed).Assembly };
        var builder = FeedPluginHost.CreateGridPriceBuilder<SpotovkyFeed>(
            [$"--DataDirectory={_directory}", "--Urls=http://127.0.0.1:0"], plugin);

        // As Program.cs has them, with the fake spotovky.cz behind the client and a fixed clock.
        builder.Services.AddSingleton(new SpotovkyOptions());
        builder.Services.AddSingleton(new SpotovkyClient(new HttpClient(_spotovky, disposeHandler: false) { BaseAddress = new Uri("https://api.spotovky.cz/") }));
        builder.Services.AddSingleton<ImportFee>();
        builder.Services.AddSingleton<ExportFee>();
        builder.Services.AddSingleton<TimeProvider>(_time);

        // The services only: the page is rendered here, not served, so nothing is mapped or started.
        _host = builder.Build();
        Services.AddFallbackServiceProvider(_host.Services);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
            ((IDisposable)_host).Dispose();
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
    }

    private SpotovkyFeed Feed => _host.Services.GetRequiredService<SpotovkyFeed>();

    private ExportFee Fee => _host.Services.GetRequiredService<ExportFee>();

    private ImportFee ImportFee => _host.Services.GetRequiredService<ImportFee>();

    private async Task PrimeAsync(bool tomorrow = true)
    {
        _spotovky.Day(Dec4, SpotovkyFixture.Day(Dec4));
        _spotovky.Day(Dec5, SpotovkyFixture.Day(Dec5, czk: 2.5m));
        if (tomorrow)
        {
            _spotovky.Day(Dec6, SpotovkyFixture.Day(Dec6));
        }

        await Feed.GetPricesAsync(Welcome, CancellationToken.None);
    }

    [Fact]
    public void ShowsFeeAndAttribution()
    {
        Assert.Same(Feed, _host.Services.GetRequiredService<PluginFeed>());

        var page = Render<Home>();

        Assert.Equal("0", page.Find("#fee-in-use").TextContent);
        Assert.Equal("Prices: OTE-ČR via spotovky.cz", page.Find("#attribution").TextContent.Trim());
    }

    [Fact]
    public void TermsSayTheFeeComesOffNegativePricesToo()
    {
        Fee.Save(0.3m);

        var page = Render<Home>();

        Assert.Equal("Export: the spot price minus 0.3 / kWh. Negative prices stay negative, the fee taken off them too.", page.Find("#terms").TextContent);
    }

    [Fact]
    public void SavesCommaFee()
    {
        var page = Render<Home>();

        page.Find("#fee").Input("0,35");
        page.Find("#fee-save").Click();

        page.WaitForAssertion(() => Assert.Contains("ok", page.Find("#fee-message").ClassList));
        Assert.Equal(0.35m, Fee.Current);
        Assert.Equal("0.35", page.Find("#fee-in-use").TextContent);
    }

    [Fact]
    public async Task SavesImportFeeAndShowsImportPrices()
    {
        await PrimeAsync();
        var page = Render<Home>();

        page.Find("#import-fee").Input("0,5");
        page.Find("#fee-save").Click();

        page.WaitForAssertion(() => Assert.Contains("ok", page.Find("#fee-message").ClassList));
        Assert.Equal(0.5m, ImportFee.Current);
        Assert.Equal("0.5", page.Find("#import-fee-in-use").TextContent);
        Assert.Equal(
            "Import: the spot price plus 0.5 CZK / kWh, before distribution, which Gleanvolt adds from its tariff.",
            page.Find("#import-terms").TextContent);
    }

    [Fact]
    public void EmptyFeeIsZero()
    {
        Fee.Save(0.2m);
        var page = Render<Home>();

        page.Find("#fee").Input("");
        page.Find("#fee-save").Click();

        page.WaitForAssertion(() => Assert.Contains("ok", page.Find("#fee-message").ClassList));
        Assert.Equal(0m, Fee.Current);
        Assert.False(Fee.IsSaved);
    }

    [Fact]
    public void RefusesNegativeFee()
    {
        Fee.Save(0.2m);
        var page = Render<Home>();

        page.Find("#fee").Input("-0.1");
        page.Find("#fee-save").Click();

        Assert.Contains("error", page.Find("#fee-message").ClassList);
        Assert.Equal("Enter a fee of 0 or more, such as 0.35.", page.Find("#fee-message").TextContent);
        Assert.Equal(0.2m, Fee.Current);
    }

    [Fact]
    public async Task ListsTodayAndTomorrow()
    {
        await PrimeAsync();

        var page = Render<Home>();

        var today = page.FindAll("#prices-today tbody tr");
        Assert.Equal(96, today.Count);
        Assert.Equal("00:00", today[0].Children[0].TextContent);
        Assert.Equal("2.5000", today[0].Children[1].TextContent);
        Assert.Equal("2.5000", today[0].Children[2].TextContent);
        Assert.Equal(96, page.FindAll("#prices-tomorrow tbody tr").Count);
    }

    [Fact]
    public async Task BothDaysStartCollapsed()
    {
        await PrimeAsync();

        var page = Render<Home>();

        // 96 rows a day is a long page: the owner opens a day to read it.
        Assert.False(page.Find("#prices-today").HasAttribute("open"));
        Assert.False(page.Find("#prices-tomorrow").HasAttribute("open"));
    }

    [Fact]
    public async Task TomorrowNotPublishedYet()
    {
        await PrimeAsync(tomorrow: false);

        var page = Render<Home>();

        Assert.Empty(page.FindAll("#prices-tomorrow tbody tr"));
        Assert.Contains("Not published yet", page.Find("#prices-tomorrow").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void CzechPage()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("cs");

        var page = Render<Home>();

        Assert.Equal("Ceny: OTE-ČR přes spotovky.cz", page.Find("#attribution").TextContent.Trim());
        Assert.Contains(page.FindAll("h2"), h2 => h2.TextContent == "Ceny elektřiny");
        Assert.Equal("Export: spotová cena minus 0 / kWh. Záporné ceny zůstávají záporné, poplatek se odečte i od nich.", page.Find("#terms").TextContent);
    }
}
