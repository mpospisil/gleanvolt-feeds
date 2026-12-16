using Gleanvolt.Providers.Contracts.GridPrice;

namespace Gleanvolt.Plugin.Pvpc;

/// <summary>
/// The PVPC 2.0TD terms for a customer with compensación simplificada, slot by slot. Slots are the day-ahead spot's
/// (15 minutes), the finer of the two resolutions; each carries the price of the hour it falls in:
///
/// <code>
/// spot   = the slot's day-ahead price (series 600) / 1000
/// import = the hour's PVPC 2.0TD energy term (series 1001) / 1000   — tolls and charges in, taxes out: distribution 0
/// export = the hour's surplus energy price (ESIOS 1739) / 1000      — its sign kept
/// </code>
///
/// Nothing is made up: an hour REE hasn't published has no price in that direction (null), and a slot with neither is
/// not sent. Everything is EUR; a Gleanvolt in another currency is turned away before this.
/// </summary>
public static class GridTerms
{
    /// <summary>The only currency REE publishes in.</summary>
    public const string Currency = "EUR";

    public static bool Supports(string currency) => string.Equals(currency, Currency, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<GridPriceSlot> Apply(IEnumerable<ReeDay> reeDays, IEnumerable<SurplusDay> surplusDays)
    {
        ArgumentNullException.ThrowIfNull(reeDays);
        ArgumentNullException.ThrowIfNull(surplusDays);

        var days = reeDays.ToList();
        var pvpc = days.SelectMany(day => day.Pvpc).ToDictionary(hour => hour.Start, hour => hour.EurPerMwh);
        var surplus = surplusDays.SelectMany(day => day.Hours).ToDictionary(hour => hour.Start, hour => hour.EurPerMwh);
        var slots = new List<GridPriceSlot>();

        foreach (var spot in days.SelectMany(day => day.Spot).OrderBy(slot => slot.Start))
        {
            var hour = HourOf(spot.Start);
            var spotPerKwh = spot.EurPerMwh / 1000m;
            GridSlotPrice? import = pvpc.TryGetValue(hour, out var p) ? new GridSlotPrice(spotPerKwh, p / 1000m) : null;
            GridSlotPrice? export = surplus.TryGetValue(hour, out var s) ? new GridSlotPrice(spotPerKwh, s / 1000m) : null;

            if (import is null && export is null)
            {
                continue;
            }

            slots.Add(new GridPriceSlot(spot.Start.ToUniversalTime(), spot.End.ToUniversalTime(), import, export));
        }

        return slots;
    }

    // Madrid's offsets are whole hours, so its hours start on UTC's.
    private static DateTimeOffset HourOf(DateTimeOffset at)
    {
        var utc = at.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
    }
}
