using System.Globalization;
using Gleanvolt.Plugins;

namespace Gleanvolt.Plugin.Spotovky;

/// <summary>
/// A fixed fee per kWh in Gleanvolt's currency, saved on the plugin's page or set in the configuration. 0 when unset;
/// never negative. <see cref="ImportFee"/> and <see cref="ExportFee"/> are the two.
/// </summary>
public abstract class Fee
{
    private readonly SavedSetting _setting;

    protected Fee(PluginSettings settings, string name)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _setting = settings.Get(name);
        _setting.Changed += () => Changed?.Invoke();
    }

    /// <summary>Raised when the fee is saved or cleared on the page.</summary>
    public event Action? Changed;

    /// <summary>The fee in use: the saved or configured one, or 0 when there is none or it is not a fee.</summary>
    public decimal Current => TryParse(_setting.Current, out var fee) ? fee : 0m;

    /// <summary>Whether the fee in use was saved on the page.</summary>
    public bool IsSaved => _setting.Source == SettingSource.Page;

    /// <summary>Makes <paramref name="fee"/> the fee in use and saves it. False when it could not be written; it is in use either way.</summary>
    public bool Save(decimal fee)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fee);
        return _setting.Save(fee.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Forgets the page's fee: the configured one, or 0, is in use again.</summary>
    public void Clear() => _setting.Clear();

    /// <summary>A fee of 0 or more, with a point or a comma. A sign, text or more than one separator is not a fee.</summary>
    public static bool TryParse(string? text, out decimal fee)
    {
        fee = 0;
        return text is not null
            && decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out fee);
    }
}

/// <summary>
/// What the owner's supplier adds to the spot price per imported kWh (their margin, before distribution, which
/// Gleanvolt adds from its tariff): <c>importFee</c> on the page, or <c>Spotovky:ImportFee</c> in the configuration.
/// </summary>
public sealed class ImportFee(PluginSettings settings) : Fee(settings, Name)
{
    /// <summary>The setting's name.</summary>
    public const string Name = "importFee";
}

/// <summary>
/// What the owner's buyer keeps per exported kWh: <c>exportFee</c> on the page, or <c>Spotovky:ExportFee</c> in the
/// configuration.
/// </summary>
public sealed class ExportFee(PluginSettings settings) : Fee(settings, Name)
{
    /// <summary>The setting's name.</summary>
    public const string Name = "exportFee";
}
