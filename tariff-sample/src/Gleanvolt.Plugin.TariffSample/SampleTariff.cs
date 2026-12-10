using System.Globalization;
using Gleanvolt.Feeds;
using Gleanvolt.Providers.Client.Tariff;
using Gleanvolt.Providers.Contracts.Tariff;

namespace Gleanvolt.Plugin.TariffSample;

/// <summary>
/// The same pattern every time: low tariff 22:00–06:00 and 13:00–15:00, high otherwise, for today and tomorrow in the
/// installation's time zone (from the welcome), so the windows always cover the moment they are sent.
///
/// <para>The page's two settings, <c>lowPrice</c> and <c>highPrice</c>, are the prices per kWh on those windows, in
/// the welcome's currency. A price left empty is <c>null</c> on its windows: Gleanvolt uses the owner's shared price.
/// A saved price takes effect on the next answer.</para>
///
/// <para>Two more, <c>lowExportPrice</c> and <c>highExportPrice</c>, are what a kWh exported on those windows earns
/// (gleanvolt#538). Empty is <c>null</c> again: the owner's export price. Gleanvolt uses them when the owner prices
/// export from the tariff; an older Gleanvolt ignores them.</para>
/// </summary>
public sealed class SampleTariff(TimeProvider time, PluginSettings settings) : PluginFeed, ITariffSource
{
    private static readonly (TimeOnly Start, TimeOnly End)[] LowPeriods =
    [
        (new TimeOnly(0, 0), new TimeOnly(6, 0)),
        (new TimeOnly(13, 0), new TimeOnly(15, 0)),
        (new TimeOnly(22, 0), TimeOnly.MaxValue),
    ];

    /// <summary>The price on the low windows, or null: the owner's.</summary>
    public decimal? LowPrice => Price(settings.Get("lowPrice").Current);

    /// <summary>The price on the high windows, or null: the owner's.</summary>
    public decimal? HighPrice => Price(settings.Get("highPrice").Current);

    /// <summary>What a kWh exported on the low windows earns, or null: the owner's.</summary>
    public decimal? LowExportPrice => Price(settings.Get("lowExportPrice").Current);

    /// <summary>What a kWh exported on the high windows earns, or null: the owner's.</summary>
    public decimal? HighExportPrice => Price(settings.Get("highExportPrice").Current);

    public Task<TariffData> GetTariffAsync(TariffWelcome site, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var data = Build(site, now);

        Healthy();
        Published(now);
        return Task.FromResult(data);
    }

    /// <summary>
    /// A decimal number, with a point or a comma, negative allowed (prices may be negative). Whitespace, text and
    /// anything with more than one separator is not a price.
    /// </summary>
    public static bool TryParsePrice(string? text, out decimal price)
    {
        price = 0;
        return text is not null
            && decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out price);
    }

    /// <summary>The pattern for today and tomorrow around <paramref name="now"/>.</summary>
    public TariffData Build(TariffWelcome site, DateTimeOffset now)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(site.TimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var low = LowPrice;
        var high = HighPrice;
        var lowExport = LowExportPrice;
        var highExport = HighExportPrice;
        var windows = new List<TariffWindow>();

        foreach (var day in new[] { today, today.AddDays(1) })
        {
            var cursor = Utc(day, TimeOnly.MinValue, zone);

            foreach (var (start, end) in LowPeriods)
            {
                var lowStart = Utc(day, start, zone);
                var lowEnd = end == TimeOnly.MaxValue ? Utc(day.AddDays(1), TimeOnly.MinValue, zone) : Utc(day, end, zone);

                if (lowStart > cursor)
                {
                    windows.Add(new TariffWindow(cursor, lowStart, TariffRate.High, high, highExport));
                }

                windows.Add(new TariffWindow(lowStart, lowEnd, TariffRate.Low, low, lowExport));
                cursor = lowEnd;
            }
        }

        // 22:00–24:00 and the next 00:00–06:00 are one low window; Gleanvolt would join them too.
        return new TariffData(now, null, site.Currency, Join(windows));
    }

    private static decimal? Price(string? text) => TryParsePrice(text, out var price) ? price : null;

    private static List<TariffWindow> Join(List<TariffWindow> windows)
    {
        var joined = new List<TariffWindow>();

        foreach (var window in windows)
        {
            if (joined.Count > 0 && joined[^1].Rate == window.Rate && joined[^1].PricePerKwh == window.PricePerKwh
                && joined[^1].ExportPricePerKwh == window.ExportPricePerKwh)
            {
                joined[^1] = joined[^1] with { End = window.End };
            }
            else
            {
                joined.Add(window);
            }
        }

        return joined;
    }

    private static DateTimeOffset Utc(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(time);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
