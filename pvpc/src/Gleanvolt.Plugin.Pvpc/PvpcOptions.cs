namespace Gleanvolt.Plugin.Pvpc;

/// <summary>
/// The plugin's settings, from the <c>Pvpc</c> section. The ESIOS token is not here: it is entered on the plugin's page,
/// or given as <c>Pvpc:EsiosToken</c> (<see cref="EsiosToken"/>). The data directory is the host's.
/// </summary>
public sealed class PvpcOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Pvpc";

    /// <summary>Base address of REE's REData API (apidatos), for the PVPC and the day-ahead spot price. No token.</summary>
    public string ReeBaseUrl { get; init; } = "https://apidatos.ree.es/";

    /// <summary>Base address of the ESIOS API, for the surplus energy price (indicator 1739). Needs the owner's token.</summary>
    public string EsiosBaseUrl { get; init; } = "https://api.esios.ree.es/";

    /// <summary>How long one call may take. Gleanvolt waits 15 seconds for an answer, so this stays well under it.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>A day that is not complete is read again only when the copy in hand is older than this.</summary>
    public TimeSpan MinimumTimeBetweenReads { get; init; } = TimeSpan.FromMinutes(5);
}
