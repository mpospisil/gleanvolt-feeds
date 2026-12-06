using System.Globalization;
using Gleanvolt.Plugins;

namespace Gleanvolt.Plugin.Spotovky;

/// <summary>
/// The fixed fee per kWh the owner's buyer keeps, in Gleanvolt's currency: saved on the plugin's page as
/// <c>exportFee</c>, or <c>Spotovky:ExportFee</c> in the configuration. 0 when unset; never negative.
/// </summary>
public sealed class ExportFee
{
    /// <summary>The setting's name.</summary>
    public const string Name = "exportFee";

    private readonly SavedSetting _setting;

    public ExportFee(PluginSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _setting = settings.Get(Name);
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
