using Gleanvolt.Providers.Contracts.ExportPrice;

namespace Gleanvolt.Plugin.Spotovky;

/// <summary>
/// The owner's export terms: what they are paid per exported kWh is the spot price minus a fixed fee. A negative spot
/// price passes through, the fee subtracted from it too: spot −0.50 with a fee of 0.30 is −0.80. No percentage, no
/// floor. CZK uses spotovky.cz's CZK/kWh; EUR its EUR/MWh over 1000.
/// </summary>
public static class ExportTerms
{
    /// <summary>Whether spotovky.cz has prices in <paramref name="currency"/>: CZK and EUR only.</summary>
    public static bool Supports(string currency) =>
        string.Equals(currency, "CZK", StringComparison.OrdinalIgnoreCase) || string.Equals(currency, "EUR", StringComparison.OrdinalIgnoreCase);

    /// <summary>The export price of every slot of <paramref name="days"/>, in UTC and in order.</summary>
    public static IReadOnlyList<ExportPriceSlot> Apply(IEnumerable<SpotovkyDay> days, string currency, decimal fee)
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
            .Select(slot => new ExportPriceSlot(
                slot.Start.ToUniversalTime(),
                slot.End.ToUniversalTime(),
                (euro ? slot.EurPerMwh / 1000m : slot.Czk) - fee))];
    }
}
