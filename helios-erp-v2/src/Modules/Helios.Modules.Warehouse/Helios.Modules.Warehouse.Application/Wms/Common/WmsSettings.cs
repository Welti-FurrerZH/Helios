namespace Helios.Modules.Warehouse.Application.Wms.Common;

/// <summary>Einstellungen des WMS (Abschnitt <c>Helios:Warehouse:Wms</c>; Entwurf «WMS-Kern» 8.2).</summary>
public sealed record WmsSettings
{
    /// <summary>Abschnitt in der Konfiguration.</summary>
    public const string SectionName = "Helios:Warehouse:Wms";

    /// <summary>Ablage der Dateien in der Datenbank (<c>wms_files</c>); einzige gebaute Ablage.</summary>
    public const string DatabaseFileStore = "Database";

    /// <summary>Grösste erlaubte Bildgrösse (50 MB).</summary>
    public const int MaxPictureBytesLimit = 52_428_800;

    /// <summary>Die Vorgaben.</summary>
    public static WmsSettings Default { get; } = new();

    /// <summary>Der Nachtlauf der Bestandshistorie läuft (Entwicklung aus).</summary>
    public bool HistoryEnabled { get; init; } = true;

    /// <summary>Uhrzeit des Nachtlaufs (<c>HH:mm</c>, Ortszeit Zürich).</summary>
    public string HistoryTime { get; init; } = "23:00";

    /// <summary>Intervall des Abgleichs der Nachmeldungen in Minuten (WR-61).</summary>
    public int SyncIntervalMinutes { get; init; } = 15;

    /// <summary>Auftragsgruppen ohne Datumsgrenze in der Geräteliste (WR-52).</summary>
    public IReadOnlyList<string> UnboundedOrderGroups { get; init; } = ["IET"];

    /// <summary>Offene Umlagerungen älter als so viele Tage werden gemeldet (WR-46).</summary>
    public int OpenRelocationWarnDays { get; init; } = 2;

    /// <summary>Grösste Bildgrösse in Bytes (WR-14).</summary>
    public int MaxPictureBytes { get; init; } = 10_485_760;

    /// <summary>Ablage der Dateien (nur <see cref="DatabaseFileStore"/>).</summary>
    public string FileStore { get; init; } = DatabaseFileStore;

    /// <summary>Vorlage von Name1 des Monatsdossiers (<c>{0}</c> Monat, <c>{1}</c> Jahr; WR-55).</summary>
    public string MonthDossierName { get; init; } = "Lager Monatsdossier {0} {1}";

    /// <summary>
    /// «Paletten (Lagerjournal)»: Umlagerung an Quelle (−) und Ziel (+) zählen (Berichtigung); ohne Eintrag wie im
    /// Original nur am Ziel (WR-81). Entscheid C-097 vom 15.12.2026 (Q-WK-7 (c)): ab dem Stichtag für alle Lagerkunden
    /// eingeschaltet, <c>appsettings.json</c> trägt <c>true</c>; die Vorgabe im Code bleibt <c>false</c>.
    /// </summary>
    public bool JournalPalletsRelocationAtBothBins { get; init; }

    /// <summary>Die Auftragsgruppen ohne Datumsgrenze als Menge (ohne Rücksicht auf Gross- und Kleinschreibung).</summary>
    public IReadOnlySet<string> UnboundedOrderGroupSet() =>
        new HashSet<string>(
            UnboundedOrderGroups.Select(group => (group ?? string.Empty).Trim()).Where(group => group.Length > 0),
            StringComparer.OrdinalIgnoreCase);
}
