namespace Helios.Modules.Warehouse.Application.Wms.Reports;

/// <summary>
/// Frist der SQL-Befehle einer Auswertung (Abgleich N K8): Npgsql bricht jeden Befehl nach 30 s ab, die Maske
/// «Lager-Auswertungen» wartet auf den Excel-Export aber 10 min. Nur der Export verlängert die Frist, und nur für die
/// Befehle seiner Anfrage; die Seite der Anzeige bleibt bei der Vorgabe des Hosts. Umsetzung in der Infrastruktur
/// über den Datenbank-Kontext der Anfrage.
/// </summary>
public interface IWmsReportCommandTimeout
{
    /// <summary>
    /// Setzt die Frist der SQL-Befehle dieser Anfrage auf <paramref name="timeout"/>, bis die Rückgabe freigegeben
    /// wird; danach gilt wieder die bisherige Frist. Eine schon längere Frist bleibt.
    /// </summary>
    IDisposable Extend(TimeSpan timeout);
}

/// <summary>Wahl der Frist (reine Regel, getestet).</summary>
public static class WmsReportTimeouts
{
    /// <summary>
    /// Frist der SQL-Befehle des Excel-Exports: <see cref="WmsReportSettings.ExportCommandTimeoutSeconds"/>, begrenzt auf
    /// <see cref="WmsReportSettings.MinExportCommandTimeoutSeconds"/> bis <see cref="WmsReportSettings.MaxExportCommandTimeoutSeconds"/>.
    /// </summary>
    public static TimeSpan Export(WmsReportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return TimeSpan.FromSeconds(Math.Clamp(
            settings.ExportCommandTimeoutSeconds,
            WmsReportSettings.MinExportCommandTimeoutSeconds,
            WmsReportSettings.MaxExportCommandTimeoutSeconds));
    }
}
