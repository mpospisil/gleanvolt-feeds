namespace Gleanvolt.Plugin.Spotovky;

/// <summary>
/// The plugin's settings, from the <c>Spotovky</c> section. The export fee is not here: it is set on the plugin's page
/// (<see cref="ExportFee"/>). The data directory is the host's: <c>Spotovky:DataDirectory</c>, or <c>DataDirectory</c>.
/// </summary>
public sealed class SpotovkyOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Spotovky";

    /// <summary>Base address of the spotovky.cz API.</summary>
    public string BaseUrl { get; init; } = "https://api.spotovky.cz/";

    /// <summary>How long one call may take. Gleanvolt waits 15 seconds for an answer, so this stays well under it.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Today and tomorrow are read again only when the copy in hand is older than this. spotovky.cz caches them for
    /// 5 minutes itself, so asking sooner only spends a call.
    /// </summary>
    public TimeSpan MinimumTimeBetweenReads { get; init; } = TimeSpan.FromMinutes(5);
}
