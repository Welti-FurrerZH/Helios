using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Application.Wms.Locations;

// Lagerorte des WMS (Entwurf «WMS-Kern» 3.7, 4.4, 6.6, 8.5; Paket WL): Verträge für die Teile 2 bis 5, die
// Leser der Platzcodes und die Datensätze der Befehle und Abfragen.

/// <summary>
/// Modulinterner Vertrag «WMS-Lagerhaus» (Kern 6.6; ersetzt Teil 2 «Kennzeichen WMS-Lager», WR-M70). Liest ohne
/// Verfolgung; Rechte prüft der Aufrufer.
/// </summary>
public interface IWmsLocationAdmin
{
    /// <summary>
    /// Das Lagerhaus über dem Ort trägt das Kennzeichen «WMS-Lagerhaus» (3.7). <c>false</c> für einen gelöschten oder
    /// unbekannten Ort und für Container und Liftvans «nicht im Lager».
    /// </summary>
    Task<bool> IsWmsWarehouseAsync(Guid locationId, CancellationToken cancellationToken);

    /// <summary>Die nicht gelöschten Lagerhäuser mit dem Kennzeichen «WMS-Lagerhaus».</summary>
    Task<IReadOnlyList<Guid>> ListWmsWarehouseIdsAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Platzcodes und Pfade von Orten (WR-33, R-L10): liest je Ort die Kette der übergeordneten Orte über den Schlüssel
/// (höchstens sechs Ebenen, je 500 Ids). Auch gelöschte Orte (Journal, Altdaten), gekennzeichnet.
/// </summary>
public interface IWmsLocationCodes
{
    /// <summary>Die Orte mit Platzcode und Pfad; unbekannte Ids fehlen.</summary>
    Task<IReadOnlyDictionary<Guid, WmsLocationCodeInfo>> GetAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken cancellationToken);

    /// <summary>
    /// Die nicht gelöschten Fächer (Art 4) unter dem Ort, der Ort selbst eingeschlossen, wenn er ein Fach ist; höchstens
    /// <paramref name="maxRows"/> + 1 (der Aufrufer erkennt so «zu viele»).
    /// </summary>
    Task<IReadOnlyList<WmsLocationCodeInfo>> ListBinsUnderAsync(Guid locationId, int maxRows, CancellationToken cancellationToken);
}

/// <summary>Nutzung von Orten durch Seriennummern (WR-35): liest ohne Verfolgung.</summary>
public interface IWmsLocationUsage
{
    /// <summary>Welche der Orte (höchstens 500) nicht gelöschte Seriennummern tragen, gleich in welchem Zustand.</summary>
    Task<IReadOnlySet<StorageLocationId>> LocationsWithSerialsAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken cancellationToken);
}

/// <summary>Ein Ort mit seinem Platzcode.</summary>
/// <param name="LocationId">Der Ort.</param>
/// <param name="Kind">Art.</param>
/// <param name="Name">Name (Container, Liftvan: Text).</param>
/// <param name="Abbreviation">Kürzel (3.7); leer ohne.</param>
/// <param name="Code">
/// Platzcode «Lager-Geschoss-Regal-Fach» (WR-33) für ein Fach, dessen Kette Lagerhaus, Geschoss, Regal und Fach je mit
/// Kürzel ist; sonst leer.
/// </param>
/// <param name="Path">Pfad ohne Zusätze, mit «/» verbunden (R-L10).</param>
/// <param name="WarehouseId">Lagerhaus über dem Ort; leer bei Containern und Liftvans «nicht im Lager».</param>
/// <param name="IsWmsWarehouse">Das Lagerhaus trägt das Kennzeichen «WMS-Lagerhaus».</param>
/// <param name="IsDeleted">Der Ort ist gelöscht.</param>
public sealed record WmsLocationCodeInfo(
    Guid LocationId,
    StorageLocationKind Kind,
    string Name,
    string Abbreviation,
    string Code,
    string Path,
    Guid? WarehouseId,
    bool IsWmsWarehouse,
    bool IsDeleted)
{
    /// <summary>Der Platzcode ist vollständig.</summary>
    public bool HasCode => Code.Length > 0;

    /// <summary>Platzcode, sonst Pfad (Anzeige in Listen und Meldungen).</summary>
    public string Display => HasCode ? Code : Path;
}

/// <summary>Ergebnis der Auflösung eines Platzcodes (WR-33).</summary>
/// <param name="Code">Der Platzcode, wie er gelesen wurde (getrimmt).</param>
/// <param name="LocationId">Das Fach; leer, wenn kein oder mehr als ein Fach passt.</param>
/// <param name="Path">Pfad des Fachs (R-L10); leer ohne Fach.</param>
/// <param name="Rule">
/// Regelname, wenn kein Fach eindeutig passt: <c>wms.location.unknown</c>, <c>wms.location.ambiguous</c> oder
/// <c>wms.location.code_invalid</c>; leer bei Erfolg.
/// </param>
/// <param name="Message">Meldung (deutsch); leer bei Erfolg.</param>
public sealed record WmsBinRefDto(string Code, Guid? LocationId, string Path, string? Rule, string Message);

/// <summary>Vorgaben des Fachgenerators (WR-34, Teil 2 WR-M72).</summary>
/// <param name="BinFrom">Fach-Nr. von (Vorgabe 1).</param>
/// <param name="BinTo">Fach-Nr. bis (Vorgabe 59).</param>
/// <param name="LevelFrom">Ebene von (Vorgabe 0).</param>
/// <param name="LevelTo">Ebene bis (Vorgabe 10).</param>
/// <param name="LevelStep">Schritt der Ebene (Vorgabe 10).</param>
/// <param name="LengthCm">Länge der Fächer in cm (Vorgabe 120).</param>
/// <param name="WidthCm">Breite in cm (Vorgabe 80).</param>
/// <param name="HeightCm">Höhe in cm (Vorgabe 180).</param>
public sealed record RackBinPlanInput(
    int BinFrom = 1,
    int BinTo = 59,
    int LevelFrom = 0,
    int LevelTo = 10,
    int LevelStep = 10,
    decimal LengthCm = 120m,
    decimal WidthCm = 80m,
    decimal HeightCm = 180m);

/// <summary>Ergebnis bzw. Vorschau von «Fächer generieren» und «Fächer im Regal löschen» (WR-34, WR-35).</summary>
/// <param name="DryRun">Vorschau: nichts geändert.</param>
/// <param name="Count">Angelegte bzw. gelöschte Fächer (Vorschau: die es wären).</param>
/// <param name="SkippedCount">Übersprungene (Name oder Kürzel vorhanden) bzw. behaltene Fächer (mit Inhalt).</param>
/// <param name="Lines">Je Fach eine Zeile, nach Name.</param>
public sealed record RackBinResultDto(bool DryRun, int Count, int SkippedCount, IReadOnlyList<RackBinLineDto> Lines);

/// <summary>Ein Fach in <see cref="RackBinResultDto"/>.</summary>
/// <param name="Name">Name (beim Generator «NN-EE», gleich dem Kürzel).</param>
/// <param name="LocationId">Das Fach (beim Generator leer für übersprungene und in der Vorschau).</param>
/// <param name="Done">Angelegt bzw. gelöscht (Vorschau: würde).</param>
/// <param name="Rule">Grund, wenn übersprungen bzw. behalten (Regelname).</param>
/// <param name="Message">Meldung (deutsch).</param>
public sealed record RackBinLineDto(string Name, Guid? LocationId, bool Done, string? Rule, string Message);

/// <summary>Daten eines Lagerplatz-Etiketts (Teil 2 WR-M62).</summary>
/// <param name="LocationId">Das Fach.</param>
/// <param name="Code">Platzcode; leer, wenn ein Kürzel der Kette fehlt (Teil 2: «ohne Platzcode», FW-14).</param>
/// <param name="Name">Name des Fachs.</param>
/// <param name="Level">Ebene: die zwei Zeichen nach dem ersten «-» des Fach-Kürzels («NN-EE»); leer ohne.</param>
/// <param name="Path">Pfad (R-L10).</param>
public sealed record LocationLabelDto(Guid LocationId, string Code, string Name, string? Level, string Path);
