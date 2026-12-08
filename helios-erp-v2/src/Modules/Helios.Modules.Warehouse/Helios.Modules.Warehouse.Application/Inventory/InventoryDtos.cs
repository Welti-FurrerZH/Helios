namespace Helios.Modules.Warehouse.Application.Inventory;

// Antworten der Maske «Lager Inventur» (Entwurf «Lager» 8.4 «L5», 8.5; Paket LN). Status als Zahl der
// Liste 1376 mit ihrem Text; Mengen mit zwei Nachkommastellen.

/// <summary>Zeile der Trefferliste «Inventur suchen» (R-L46).</summary>
/// <param name="Id">Der Lauf.</param>
/// <param name="Number">«Inventar ID».</param>
/// <param name="Name">«Inventarlauf Bezeichnung».</param>
/// <param name="Date">«Datum».</param>
/// <param name="Status">Status 1 bis 4.</param>
/// <param name="StatusText">«Inventarstatus».</param>
/// <param name="DepartmentId">Bereich des Laufs.</param>
/// <param name="DepartmentName">Name des Bereichs; leer ohne Bereich.</param>
public sealed record InventoryRunRowDto(
    Guid Id,
    int Number,
    string Name,
    DateOnly Date,
    int Status,
    string StatusText,
    Guid? DepartmentId,
    string DepartmentName);

/// <summary>Zeile des Reiters «Vergleich und Korrektur» (R-L43).</summary>
/// <param name="LocationId">Ort.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="LineId">Inventurzeile; leer bei «nicht gezählt».</param>
/// <param name="ItemName">«Artikel».</param>
/// <param name="CountedQuantity">«Menge Inventar».</param>
/// <param name="SystemQuantity">
/// «Menge an Lager»: heute, bei einer verbuchten Zeile der festgehaltene Wert; leer bei einer nicht verbuchten
/// Zeile eines abgeschlossenen Laufs oder eines Laufs aus dem Altsystem.
/// </param>
/// <param name="CorrectedQuantity">«Effektive Lagermenge (Korrektur)» einer verbuchten Zeile; sonst leer.</param>
/// <param name="LocationPath">«Lagerort» (R-L10).</param>
/// <param name="IsUncounted">Bestand an einem gezählten Ort ohne Zählung («nicht gezählt»).</param>
/// <param name="IsBooked">Die Zeile ist verbucht.</param>
/// <param name="CanCorrect">Eine Korrektur lässt sich setzen (Lauf im Status 2, Ort im Lager und im Bereich des Laufs, Artikel bekannt).</param>
public sealed record InventoryComparisonRowDto(
    Guid LocationId,
    Guid ItemId,
    Guid? LineId,
    string ItemName,
    decimal CountedQuantity,
    decimal? SystemQuantity,
    decimal? CorrectedQuantity,
    string LocationPath,
    bool IsUncounted,
    bool IsBooked,
    bool CanCorrect);

/// <summary>Zeile des Reiters «Inventardetail (komprimiert)».</summary>
/// <param name="Id">Die Inventurzeile.</param>
/// <param name="LocationId">Ort.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="ItemName">«Artikel».</param>
/// <param name="Quantity">«Menge».</param>
/// <param name="MoveKind">Art der Korrekturbewegung (1 Einlagerung, 2 Auslagerung); leer ohne.</param>
/// <param name="MoveKindText">«Bewegung».</param>
/// <param name="Status">2 komprimiert, 3 verbucht.</param>
/// <param name="StatusText">«Status».</param>
/// <param name="LocationPath">«Lagerort».</param>
public sealed record InventoryLineDto(
    Guid Id,
    Guid LocationId,
    Guid ItemId,
    string ItemName,
    decimal Quantity,
    int? MoveKind,
    string MoveKindText,
    int Status,
    string StatusText,
    string LocationPath);

/// <summary>Zeile des Reiters «Inventar Journal» (eine Zählung).</summary>
/// <param name="Id">Die Zählung.</param>
/// <param name="LocationId">Ort; leer nur in Altdaten.</param>
/// <param name="ItemId">Artikel; leer nur in Altdaten.</param>
/// <param name="ItemName">«Artikel».</param>
/// <param name="Quantity">«Menge».</param>
/// <param name="SerialNumber">«Serien-Nr.» (im Original stets leer, F-L31).</param>
/// <param name="Status">1 erfasst, 2 komprimiert, 3 verbucht.</param>
/// <param name="StatusText">«Status».</param>
/// <param name="LocationPath">«Lagerort».</param>
/// <param name="CanRemove">Die Zählung lässt sich löschen (Status 1, Lauf offen und nicht aus dem Altsystem, Recht <c>edit</c>).</param>
public sealed record InventoryCountDto(
    Guid Id,
    Guid? LocationId,
    Guid? ItemId,
    string ItemName,
    decimal Quantity,
    string SerialNumber,
    int Status,
    string StatusText,
    string LocationPath,
    bool CanRemove);

/// <summary>Ein Inventurlauf: Kopf, Vergleich und Inventurzeilen (die Zählungen liest <see cref="ListInventoryCounts"/>).</summary>
/// <param name="Id">Der Lauf.</param>
/// <param name="Number">«Inventar ID».</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="Date">Datum der Inventur (Valuta der Korrekturen).</param>
/// <param name="Status">Status 1 bis 4.</param>
/// <param name="StatusText">Text des Status (Kopf: «Status: …»).</param>
/// <param name="DepartmentId">Bereich des Laufs.</param>
/// <param name="DepartmentName">Name des Bereichs; leer ohne Bereich.</param>
/// <param name="CountTotal">Anzahl Zählungen.</param>
/// <param name="OpenCountTotal">Zählungen, die sich komprimieren lassen (Status 1 mit Ort und Artikel).</param>
/// <param name="CanRename">«Bezeichnung ändern» (jederzeit, R-L45).</param>
/// <param name="CanAddCount">«Zählung erfassen» (solange der Lauf nicht verbucht ist, R-L41; nie bei einem Lauf aus dem Altsystem).</param>
/// <param name="CanCompress">«Inventardaten komprimieren» (es gibt Zählungen zum Komprimieren, R-L42).</param>
/// <param name="CanBook">«Speichern» (Status 2, alles komprimiert, mindestens eine Zeile mit möglicher Korrektur, R-L44).</param>
/// <param name="Comparison">Reiter «Vergleich und Korrektur».</param>
/// <param name="Lines">Reiter «Inventardetail (komprimiert)».</param>
/// <param name="Version">Versionsmarke.</param>
/// <param name="IsHistory">
/// Der Lauf stammt aus dem Altsystem (Reg. C-088): nur ansehen und «Bezeichnung ändern»; keine Zählung, kein
/// Komprimieren, kein Verbuchen.
/// </param>
public sealed record InventoryRunDto(
    Guid Id,
    int Number,
    string Name,
    DateOnly Date,
    int Status,
    string StatusText,
    Guid? DepartmentId,
    string DepartmentName,
    int CountTotal,
    int OpenCountTotal,
    bool CanRename,
    bool CanAddCount,
    bool CanCompress,
    bool CanBook,
    IReadOnlyList<InventoryComparisonRowDto> Comparison,
    IReadOnlyList<InventoryLineDto> Lines,
    uint Version,
    bool IsHistory = false);

/// <summary>Bereich in der Auswahl des Suchdialogs.</summary>
/// <param name="Id">Der Bereich.</param>
/// <param name="Name">Name.</param>
public sealed record InventoryDepartmentDto(Guid Id, string Name);

/// <summary>Vorgaben der Maske (Rechte, Bereich des Suchdialogs).</summary>
/// <param name="CanEdit">Recht <c>warehouse.inventory.edit</c>.</param>
/// <param name="CanChooseDepartment">Administrator oder Benutzer ohne Bereich: wählt den Bereich (R-L46).</param>
/// <param name="DepartmentId">Der eigene Bereich; für alle anderen fest.</param>
/// <param name="Departments">Die Bereiche zur Auswahl (ohne gelöschte), nach Name.</param>
public sealed record InventoryOptionsDto(
    bool CanEdit,
    bool CanChooseDepartment,
    Guid? DepartmentId,
    IReadOnlyList<InventoryDepartmentDto> Departments);
