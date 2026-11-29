using Gleanvolt.Providers.Client;

namespace Gleanvolt.Plugin.OpenWeather;

/// <summary>Where the key in use came from.</summary>
public enum ApiKeySource
{
    /// <summary>No key.</summary>
    None,

    /// <summary>Saved on the plugin's page.</summary>
    Page,

    /// <summary><c>OpenWeather:ApiKey</c> (or <c>OPENWEATHER_API_KEY</c>) in the configuration.</summary>
    Environment,
}

/// <summary>
/// The OpenWeatherMap key (gleanvolt#424), in this order: saved on the plugin's page, <c>OpenWeather:ApiKey</c>, then
/// <c>OPENWEATHER_API_KEY</c>. The page's is kept as <c>api-key</c> in the data directory through the SDK's secret
/// store, the file the plugin has always used, so an upgraded installation keeps its key. Never logged, never shown back.
/// </summary>
public sealed class ApiKey
{
    /// <summary>The secret's name in the data directory.</summary>
    public const string FileName = "api-key";

    private readonly IProviderSecretStore _files;
    private readonly SavedSetting _setting;
    private readonly string? _environment;

    public ApiKey(IProviderSecretStore files, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _files = files;
        _setting = new SavedSetting(files, FileName, configuration, "OpenWeather:ApiKey");
        _environment = string.IsNullOrWhiteSpace(configuration["OPENWEATHER_API_KEY"]) ? null : configuration["OPENWEATHER_API_KEY"]!.Trim();
        _setting.Changed += () => Changed?.Invoke();
    }

    /// <summary>Raised when the key in use changes: saved or removed on the page.</summary>
    public event Action? Changed;

    /// <summary>The key in use, the page's or the configuration's, or null.</summary>
    public string? Current => _setting.Current ?? _environment;

    /// <summary>Where <see cref="Current"/> came from.</summary>
    public ApiKeySource Source => _setting.Source switch
    {
        SettingSource.Page => ApiKeySource.Page,
        SettingSource.Configuration => ApiKeySource.Environment,
        _ => _environment is not null ? ApiKeySource.Environment : ApiKeySource.None,
    };

    /// <summary>Whether the files are encrypted at rest (Windows) or only closed to other users.</summary>
    public bool IsEncrypted => _files.IsEncrypted;

    /// <summary>Makes <paramref name="key"/> the key in use and saves it. False when it could not be written; it is in use either way.</summary>
    public bool Save(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("An OpenWeatherMap key cannot be empty.", nameof(key));
        }

        return _setting.Save(key);
    }

    /// <summary>Forgets the page's key. The configuration's, if any, is in use again.</summary>
    public void Clear() => _setting.Clear();
}
