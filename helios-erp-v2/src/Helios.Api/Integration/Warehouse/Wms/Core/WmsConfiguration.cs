using System.Globalization;
using Helios.Modules.Warehouse.Application.Wms.Common;

namespace Helios.Api.Integration.Warehouse.Wms.Core;

/// <summary>Liest den Abschnitt <c>Helios:Warehouse:Wms</c> einmal beim Start und prüft ihn (Entwurf «WMS-Kern» 8.2).</summary>
public static class WmsConfiguration
{
    /// <summary>Kleinstes Intervall des Abgleichs in Minuten.</summary>
    public const int MinSyncIntervalMinutes = 1;

    /// <summary>Grösstes Intervall des Abgleichs in Minuten (ein Tag).</summary>
    public const int MaxSyncIntervalMinutes = 1440;

    /// <summary>Höchstens so viele Tage bis zur Meldung offener Umlagerungen.</summary>
    public const int MaxOpenRelocationWarnDays = 365;

    public static WmsSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(WmsSettings.SectionName);
        var settings = section.Get<WmsSettings>() ?? new WmsSettings();

        // Eine Liste aus der Konfiguration ersetzt die Vorgabe nicht, sie ergänzt sie (Binder); darum ausdrücklich lesen.
        var groups = section.GetSection(nameof(WmsSettings.UnboundedOrderGroups));
        var unbounded = groups.Exists()
            ? groups.GetChildren().Select(child => (child.Value ?? string.Empty).Trim()).Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : WmsSettings.Default.UnboundedOrderGroups.ToList();

        Ensure(
            TimeOnly.TryParseExact((settings.HistoryTime ?? string.Empty).Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            nameof(WmsSettings.HistoryTime),
            "eine Uhrzeit im Format HH:mm sein");
        Ensure(
            settings.SyncIntervalMinutes is >= MinSyncIntervalMinutes and <= MaxSyncIntervalMinutes,
            nameof(WmsSettings.SyncIntervalMinutes),
            $"zwischen {MinSyncIntervalMinutes} und {MaxSyncIntervalMinutes} liegen");
        Ensure(
            settings.OpenRelocationWarnDays is >= 0 and <= MaxOpenRelocationWarnDays,
            nameof(WmsSettings.OpenRelocationWarnDays),
            $"zwischen 0 und {MaxOpenRelocationWarnDays} liegen");
        Ensure(
            settings.MaxPictureBytes is >= 1 and <= WmsSettings.MaxPictureBytesLimit,
            nameof(WmsSettings.MaxPictureBytes),
            $"zwischen 1 und {WmsSettings.MaxPictureBytesLimit} liegen");
        Ensure(
            string.Equals((settings.FileStore ?? string.Empty).Trim(), WmsSettings.DatabaseFileStore, StringComparison.OrdinalIgnoreCase),
            nameof(WmsSettings.FileStore),
            $"«{WmsSettings.DatabaseFileStore}» sein (eine andere Ablage ist nicht gebaut)");
        Ensure(
            IsTemplate(settings.MonthDossierName),
            nameof(WmsSettings.MonthDossierName),
            "eine Vorlage mit {0} (Monat) und {1} (Jahr) sein");

        return settings with
        {
            HistoryTime = settings.HistoryTime!.Trim(),
            UnboundedOrderGroups = unbounded,
            FileStore = WmsSettings.DatabaseFileStore,
            MonthDossierName = settings.MonthDossierName.Trim(),
        };
    }

    private static bool IsTemplate(string? template)
    {
        if (string.IsNullOrWhiteSpace(template)
            || !template.Contains("{0}", StringComparison.Ordinal)
            || !template.Contains("{1}", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            _ = string.Format(CultureInfo.InvariantCulture, template, "Januar", "2026");
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static void Ensure(bool valid, string name, string requirement)
    {
        if (!valid)
        {
            throw new InvalidOperationException($"{WmsSettings.SectionName}:{name} muss {requirement}.");
        }
    }
}
