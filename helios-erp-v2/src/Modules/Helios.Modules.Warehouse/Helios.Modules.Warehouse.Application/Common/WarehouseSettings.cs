namespace Helios.Modules.Warehouse.Application.Common;

/// <summary>Einstellungen des Lagers (Abschnitt <c>Helios:Warehouse</c>; Entwurf «Lager» 8.3).</summary>
public sealed record WarehouseSettings
{
    /// <summary>Abschnitt in der Konfiguration.</summary>
    public const string SectionName = "Helios:Warehouse";

    /// <summary>Kleinstes Intervall des Abgleichs in Minuten.</summary>
    public const int MinSyncIntervalMinutes = 1;

    /// <summary>Grösstes Intervall des Abgleichs in Minuten (ein Tag).</summary>
    public const int MaxSyncIntervalMinutes = 1440;

    /// <summary>Grenze von <c>PrintTable</c>.</summary>
    public const int MaxPrintRows = 5000;

    /// <summary>Die Vorgaben.</summary>
    public static WarehouseSettings Default { get; } = new();

    /// <summary>Der Abgleich der offenen Nachmeldungen läuft (in der Entwicklung aus, wie <c>OfferFollowUpWorker</c>).</summary>
    public bool SyncEnabled { get; init; } = true;

    /// <summary>Intervall des Abgleichs.</summary>
    public int SyncIntervalMinutes { get; init; } = 15;

    /// <summary>Längster Zeitraum einer Liste in Tagen.</summary>
    public int MaxListRangeDays { get; init; } = 366;

    /// <summary>Höchstens so viele Zeilen je Liste.</summary>
    public int MaxListRows { get; init; } = MaxPrintRows;

    /// <summary>
    /// «Artikel Lagerbestand»: nur Artikelnummern kleiner als dieser Text (Textvergleich wie im Original,
    /// R-L50); leer = alle.
    /// </summary>
    public string ItemStockNumberBelow { get; init; } = "4000";
}
