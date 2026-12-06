namespace Gleanvolt.Plugin.Spotovky;

/// <summary>One spot-price slot: CZK/kWh without VAT, and EUR/MWh as OTE-ČR publishes it.</summary>
public sealed record SpotSlot(DateTimeOffset Start, DateTimeOffset End, decimal Czk, decimal EurPerMwh);

/// <summary>A Prague delivery day's spot prices, in order. <see cref="Complete"/>: every slot of the day is there.</summary>
public sealed record SpotovkyDay(DateOnly Date, bool Complete, IReadOnlyList<SpotSlot> Slots);

/// <summary>Why a read failed, for the status Gleanvolt shows.</summary>
public enum ReadFailure
{
    /// <summary>No network, a timeout, a server error.</summary>
    Unreachable,

    /// <summary>spotovky.cz is limiting requests.</summary>
    RateLimited,

    /// <summary>An answer this plugin does not understand: it may need an update.</summary>
    ServiceChanged,
}

/// <summary>A read from spotovky.cz that failed, and why.</summary>
public sealed class ReadFailedException(ReadFailure failure, string message, Exception? inner = null) : Exception(message, inner)
{
    public ReadFailure Failure { get; } = failure;
}
