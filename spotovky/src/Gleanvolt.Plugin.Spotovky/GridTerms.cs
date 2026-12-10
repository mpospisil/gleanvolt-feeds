using Gleanvolt.Providers.Contracts.GridPrice;

namespace Gleanvolt.Plugin.Spotovky;

/// <summary>
/// The owner's terms with their supplier. Import costs the spot price plus a fixed fee, before distribution, which
/// Gleanvolt adds from its tariff. Export pays the spot price minus a fixed fee. A negative spot price passes through
/// both ways: spot −0.50 with an export fee of 0.30 pays −0.80. No percentage, no floor. CZK uses spotovky.cz's
/// CZK/kWh; EUR its EUR/MWh over 1000.
/// </summary>
public static class GridTerms
{
    /// <summary>Whether spotovky.cz has prices in <paramref name="currency"/>: CZK and EUR only.</summary>
    public static bool Supports(string currency) =>
        string.Equals(currency, "CZK", StringComparison.OrdinalIgnoreCase) || string.Equals(currency, "EUR", StringComparison.OrdinalIgnoreCase);

    /// <summary>The import and export price of every slot of <paramref name="days"/>, in UTC and in order.</summary>
    public static IReadOnlyList<GridPriceSlot> Apply(IEnumerable<SpotovkyDay> days, string currency, decimal importFee, decimal exportFee)
    {
        ArgumentNullException.ThrowIfNull(days);
        var euro = string.Equals(currency, "EUR", StringComparison.OrdinalIgnoreCase);

        if (!euro && !string.Equals(currency, "CZK", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"spotovky.cz has no prices in {currency}.", nameof(currency));
        }

        return [.. days
            .SelectMany(day => day.Slots)
            .OrderBy(slot => slot.Start)
            .Select(slot =>
            {
                var spot = euro ? slot.EurPerMwh / 1000m : slot.Czk;
                return new GridPriceSlot(
                    slot.Start.ToUniversalTime(),
                    slot.End.ToUniversalTime(),
                    new GridSlotPrice(spot, spot + importFee),
                    new GridSlotPrice(spot, spot - exportFee));
            })];
    }
}
