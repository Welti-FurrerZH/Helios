using System.Globalization;
using Helios.Modules.Warehouse.Application.Wms.Printing;

namespace Helios.Api.Integration.Warehouse.Wms.Printing;

/// <summary>
/// Liest die Einstellungen des WMS-Drucks aus <c>Helios:Warehouse:Wms:Desk</c> (Entwurf Teil 2 3.4): <c>Labels:Serial</c>
/// und <c>Labels:Bin</c> mit <c>WidthMm</c>/<c>HeightMm</c>, <c>Labels:MaxPerPrint</c>,
/// <c>DeliveryNote:StoreAtTaskByDefault</c>. Fehlende Werte nehmen die Vorgabe; ungültige brechen den Start mit Meldung
/// ab (Muster <c>WarehouseConfiguration</c>). <c>Reports:*</c> liest OL.
/// </summary>
public static class WmsDeskConfiguration
{
    /// <summary>Liest und prüft die Einstellungen.</summary>
    public static WmsDeskSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(WmsDeskSettings.SectionName);
        var defaults = WmsDeskSettings.Default;

        var serial = Size(section, "Labels:Serial", defaults.SerialLabel);
        var bin = Size(section, "Labels:Bin", defaults.BinLabel);
        var maxPerPrint = Read(section, "Labels:MaxPerPrint", defaults.MaxLabelsPerPrint, value => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture));
        Ensure(
            maxPerPrint is >= 1 and <= WmsDeskSettings.MaxLabelsPerPrintLimit,
            "Labels:MaxPerPrint",
            $"zwischen 1 und {WmsDeskSettings.MaxLabelsPerPrintLimit} liegen");
        var store = Read(section, "DeliveryNote:StoreAtTaskByDefault", defaults.StoreDeliveryNoteByDefault, value => bool.Parse(value));

        return new WmsDeskSettings(serial, bin, maxPerPrint, store);
    }

    private static WmsLabelSize Size(IConfigurationSection section, string key, WmsLabelSize fallback)
    {
        var width = Read(section, $"{key}:WidthMm", fallback.WidthMm, Number);
        var height = Read(section, $"{key}:HeightMm", fallback.HeightMm, Number);
        var requirement = string.Create(CultureInfo.InvariantCulture, $"zwischen {WmsDeskSettings.MinLabelMm} und {WmsDeskSettings.MaxLabelMm} mm liegen");
        Ensure(double.IsFinite(width) && width is >= WmsDeskSettings.MinLabelMm and <= WmsDeskSettings.MaxLabelMm, $"{key}:WidthMm", requirement);
        Ensure(double.IsFinite(height) && height is >= WmsDeskSettings.MinLabelMm and <= WmsDeskSettings.MaxLabelMm, $"{key}:HeightMm", requirement);
        return new WmsLabelSize(width, height);
    }

    private static double Number(string value) => double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static T Read<T>(IConfigurationSection section, string key, T fallback, Func<string, T> parse)
    {
        var raw = section[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        try
        {
            return parse(raw.Trim());
        }
        catch (FormatException)
        {
            throw Invalid(key, "eine gültige Zahl bzw. true/false sein");
        }
        catch (OverflowException)
        {
            throw Invalid(key, "eine gültige Zahl sein");
        }
    }

    private static void Ensure(bool valid, string key, string requirement)
    {
        if (!valid)
        {
            throw Invalid(key, requirement);
        }
    }

    private static InvalidOperationException Invalid(string key, string requirement) =>
        new($"{WmsDeskSettings.SectionName}:{key} muss {requirement}.");
}
