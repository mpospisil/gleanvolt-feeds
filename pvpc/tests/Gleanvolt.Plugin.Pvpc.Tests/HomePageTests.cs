using System.Globalization;
using Bunit;
using Gleanvolt.Feeds;
using Gleanvolt.Plugin.Pvpc.Pages;
using Gleanvolt.Providers.Contracts.GridPrice;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Gleanvolt.Plugin.Pvpc.Tests;

/// <summary>
/// The plugin's page in the feed layer's frame, with the host's own services (built, never started) and fake REE and
/// ESIOS behind the clients.
/// </summary>
public sealed class HomePageTests : BunitContext
{
    private static readonly GridPriceWelcome Welcome = new() { TimeZone = "Europe/Madrid", Currency = "EUR" };
    private static readonly DateOnly Dec13 = new(2026, 12, 13);
    private static readonly DateOnly Dec14 = new(2026, 12, 14);
    private static readonly DateOnly Dec15 = new(2026, 12, 15);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gleanvolt-pvpc-page-" + Guid.NewGuid().ToString("N"));
    private readonly Fixtures.Stub _stub = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 14, 20, 0, 0, TimeSpan.Zero));
    private readonly WebApplication _host;
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

    public HomePageTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");

        var plugin = new PluginInfo("pvpc", "PVPC", PvpcOptions.SectionName, 8110) { PageAssembly = typeof(PvpcFeed).Assembly };
        var builder = FeedPluginHost.CreateGridPriceBuilder<PvpcFeed>([$"--DataDirectory={_directory}", "--Urls=http://127.0.0.1:0"], plugin);

        // As Program.cs has them, with the fakes behind the clients and a fixed clock.
        builder.Services.AddSingleton(new PvpcOptions());
        builder.Services.AddSingleton(Fixtures.NewReeClient(_stub));
        builder.Services.AddSingleton(Fixtures.NewEsiosClient(_stub));
        builder.Services.AddSingleton<EsiosToken>();
        builder.Services.AddSingleton<TimeProvider>(_time);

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

    private PvpcFeed Feed => _host.Services.GetRequiredService<PvpcFeed>();

    private EsiosToken Token => _host.Services.GetRequiredService<EsiosToken>();

    private async Task PrimeAsync(bool tomorrow = true)
    {
        _stub.Ree(Dec13, Fixtures.Ree(Dec13));
        _stub.Ree(Dec14, Fixtures.File("ree-2026-12-14.json"));
        _stub.Esios(Dec14, Fixtures.File("esios-1739-latest-2026-12-14.json"));
        if (tomorrow)
        {
            _stub.Ree(Dec15, Fixtures.File("ree-2026-12-15.json"));
        }

        await Feed.GetPricesAsync(Welcome, CancellationToken.None);
    }

    [Fact]
    public void SaysWhatThePricesAreAndWhereFrom()
    {
        Assert.Same(Feed, _host.Services.GetRequiredService<PluginFeed>());

        var page = Render<Home>();

        Assert.Contains("Set distribution to 0 in Gleanvolt.", page.Find("#import-terms").TextContent, StringComparison.Ordinal);
        Assert.Contains("a negative price kept negative", page.Find("#export-terms").TextContent, StringComparison.Ordinal);
        Assert.Contains("cannot exceed its energy cost", page.Find("#export-terms").TextContent, StringComparison.Ordinal);
        Assert.Equal("Source: Red Eléctrica (REE), REData and ESIOS.", page.Find("#attribution").TextContent.Trim());
        Assert.Equal("The PVPC and the surplus price with charts, on REE's page: esios.ree.es/en/pvpc", page.Find("#source-link").TextContent.Trim());
        Assert.Equal("https://www.esios.ree.es/en/pvpc", page.Find("#source-link a").GetAttribute("href"));
    }

    [Fact]
    public async Task ShowsREEsLastUpdate()
    {
        Token.Save("test-token-not-real");
        await PrimeAsync();

        var page = Render<Home>();

        // REE's terms ask for the date of the data's last update: tomorrow's PVPC, 14 December at 20:46 in Madrid.
        Assert.Equal("Last updated by REE: 2026-12-14 20:46.", page.Find("#updated-at").TextContent.Trim());
    }

    [Fact]
    public async Task ListsTodayAndTomorrow()
    {
        Token.Save("test-token-not-real");
        await PrimeAsync();

        var page = Render<Home>();

        var today = page.FindAll("#prices-today tbody tr");
        Assert.Equal(96, today.Count);
        Assert.Equal("00:00", today[0].Children[0].TextContent);
        Assert.Equal("0.21277", today[0].Children[1].TextContent);
        Assert.Equal("0.21880", today[0].Children[2].TextContent);

        // Tomorrow has no surplus price in this fake ESIOS: import only, export a dash.
        var tomorrow = page.FindAll("#prices-tomorrow tbody tr");
        Assert.Equal(96, tomorrow.Count);
        Assert.Equal("0.22020", tomorrow[0].Children[1].TextContent);
        Assert.Equal("–", tomorrow[0].Children[2].TextContent);
        Assert.False(page.Find("#prices-today").HasAttribute("open"));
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
    public void SavesTheTokenWithoutShowingItBack()
    {
        var page = Render<Home>();
        Assert.Equal("Not set", page.Find("#esios-token").GetAttribute("placeholder"));
        Assert.Contains("No token", page.Find("#token-source").TextContent, StringComparison.Ordinal);

        page.Find("#esios-token").Input("  test-token-not-real ");
        page.Find("#token-save").Click();

        page.WaitForAssertion(() => Assert.Contains("ok", page.Find("#token-message").ClassList));
        Assert.Equal("test-token-not-real", Token.Current);
        Assert.Equal(string.Empty, page.Find("#esios-token").GetAttribute("value") ?? string.Empty);
        Assert.DoesNotContain("test-token-not-real", page.Markup, StringComparison.Ordinal);
        Assert.Equal("Saved (not shown)", page.Find("#esios-token").GetAttribute("placeholder"));
    }

    [Fact]
    public void RemovesTheToken()
    {
        Token.Save("test-token-not-real");
        var page = Render<Home>();

        page.Find("#token-remove").Click();

        page.WaitForAssertion(() => Assert.Equal("Removed.", page.Find("#token-message").TextContent));
        Assert.Null(Token.Current);
    }

    [Fact]
    public void CzechPage()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("cs");

        var page = Render<Home>();

        Assert.Equal("Zdroj: Red Eléctrica (REE), REData a ESIOS.", page.Find("#attribution").TextContent.Trim());
        Assert.StartsWith("PVPC a cenu přebytků v grafech najdete na stránce REE:", page.Find("#source-link").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Contains(page.FindAll("h2"), h2 => h2.TextContent == "Ceny elektřiny");
        Assert.Contains("nastavte distribuci na 0", page.Find("#import-terms").TextContent, StringComparison.Ordinal);
    }
}
