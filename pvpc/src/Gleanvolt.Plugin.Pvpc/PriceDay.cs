namespace Gleanvolt.Plugin.Pvpc;

/// <summary>One published price for a stretch of time, in EUR/MWh as REE publishes it. In UTC, half-open.</summary>
public sealed record PricePoint(DateTimeOffset Start, DateTimeOffset End, decimal EurPerMwh);

/// <summary>
/// A Madrid day from REE's REData API: the 15-minute day-ahead spot prices (series 600) and the hourly PVPC 2.0TD
/// energy term for Península (series 1001). The spot is published around 13:00 the day before, the PVPC around 20:15,
/// so tomorrow can have spot and no PVPC yet. <see cref="UpdatedAt"/> is REE's <c>last-update</c>.
/// </summary>
public sealed record ReeDay(DateOnly Date, IReadOnlyList<PricePoint> Spot, IReadOnlyList<PricePoint> Pvpc, DateTimeOffset? UpdatedAt)
{
    /// <summary>Every hour of the day has its PVPC (23, 24 or 25 of them).</summary>
    public bool Complete => Pvpc.Count == Madrid.HoursIn(Date);
}

/// <summary>A Madrid day of ESIOS indicator 1739, the hourly surplus energy price. <see cref="UpdatedAt"/> is ESIOS's <c>values_updated_at</c>.</summary>
public sealed record SurplusDay(DateOnly Date, IReadOnlyList<PricePoint> Hours, DateTimeOffset? UpdatedAt)
{
    /// <summary>Every hour of the day has its price.</summary>
    public bool Complete => Hours.Count == Madrid.HoursIn(Date);
}

/// <summary>REE's days are Madrid's (Península; Canarias is an hour behind, and not served by this plugin).</summary>
public static class Madrid
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");

    /// <summary>The Madrid day <paramref name="at"/> falls in.</summary>
    public static DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Zone).DateTime);

    /// <summary>When the Madrid day <paramref name="day"/> starts, in UTC.</summary>
    public static DateTimeOffset StartOf(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>23 on the spring clock change, 25 on the autumn one, 24 otherwise.</summary>
    public static int HoursIn(DateOnly day) => (int)(StartOf(day.AddDays(1)) - StartOf(day)).TotalHours;
}

/// <summary>Why a read failed, for the status Gleanvolt shows.</summary>
public enum ReadFailure
{
    /// <summary>No network, a timeout, a server error.</summary>
    Unreachable,

    /// <summary>The service is limiting requests.</summary>
    RateLimited,

    /// <summary>An answer this plugin does not understand: it may need an update.</summary>
    ServiceChanged,

    /// <summary>ESIOS refused the owner's token.</summary>
    TokenRefused,
}

/// <summary>A read from REE or ESIOS that failed, and why.</summary>
public sealed class ReadFailedException(ReadFailure failure, string message, Exception? inner = null) : Exception(message, inner)
{
    public ReadFailure Failure { get; } = failure;
}
