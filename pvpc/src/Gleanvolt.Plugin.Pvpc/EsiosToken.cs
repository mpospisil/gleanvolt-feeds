using Gleanvolt.Plugins;

namespace Gleanvolt.Plugin.Pvpc;

/// <summary>
/// The owner's personal ESIOS token, which REE gives free on request (consultasios@ree.es) and which only the surplus
/// price needs: entered on the plugin's page as <c>esiosToken</c>, kept owner-only in the data directory by the SDK, or
/// given as <c>Pvpc:EsiosToken</c>. Never logged, never shown back.
/// </summary>
public sealed class EsiosToken
{
    /// <summary>The setting's name.</summary>
    public const string Name = "esiosToken";

    private readonly SavedSetting _setting;

    public EsiosToken(PluginSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _setting = settings.Get(Name);
        _setting.Changed += () => Changed?.Invoke();
    }

    /// <summary>Raised when the token in use changes: saved or removed on the page.</summary>
    public event Action? Changed;

    /// <summary>The token in use, or null.</summary>
    public string? Current => string.IsNullOrWhiteSpace(_setting.Current) ? null : _setting.Current.Trim();

    /// <summary>Where <see cref="Current"/> came from.</summary>
    public SettingSource Source => Current is null ? SettingSource.None : _setting.Source;

    /// <summary>Makes <paramref name="token"/> the one in use and saves it. False when it could not be written; it is in use either way.</summary>
    public bool Save(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return _setting.Save(token.Trim());
    }

    /// <summary>Forgets the page's token: the configured one, if any, is in use again.</summary>
    public void Clear() => _setting.Clear();
}
