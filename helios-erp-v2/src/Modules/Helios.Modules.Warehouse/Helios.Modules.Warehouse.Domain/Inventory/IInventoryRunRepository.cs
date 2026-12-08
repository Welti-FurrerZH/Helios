namespace Helios.Modules.Warehouse.Domain.Inventory;

/// <summary>Suche der Inventurläufe (R-L46; alle Angaben wahlweise).</summary>
/// <param name="DepartmentId">Bereich; leer = alle (nur Administrator).</param>
/// <param name="Name">Bezeichnung enthält (ohne Gross-/Kleinschreibung).</param>
/// <param name="Date">Datum der Inventur (gleicher Tag).</param>
/// <param name="Status">Status.</param>
public sealed record InventorySearch(Guid? DepartmentId, string? Name, DateOnly? Date, InventoryStatus? Status);

/// <summary>Inventurläufe (Entwurf «Lager» 8.3).</summary>
public interface IInventoryRunRepository
{
    /// <summary>Verfolgt, mit Zählungen und Zeilen.</summary>
    Task<InventoryRun?> GetAsync(InventoryRunId id, CancellationToken ct = default);

    /// <summary>Ohne Zählungen und Zeilen, nach Bezeichnung (R-L46), geblättert (<paramref name="take"/> 1 bis 500).</summary>
    Task<(IReadOnlyList<InventoryRun> Items, int Total)> SearchAsync(InventorySearch criteria, int skip, int take, CancellationToken ct = default);

    /// <summary>Nur Übernahme: der Lauf zur Altsystem-Nummer, auch gelöscht.</summary>
    Task<InventoryRun?> FindByLegacyIdAsync(int legacyId, CancellationToken ct = default);

    void Add(InventoryRun run);

    void Update(InventoryRun run);

    /// <summary>
    /// Markiert den Lauf als geändert, auch wenn nur Zählungen oder Zeilen geändert sind, damit die Versionsmarke
    /// wechselt (wie <c>IStorageLocationRepository.Touch</c>).
    /// </summary>
    void Touch(InventoryRun run) => Update(run);
}

/// <summary>Nummern des Lagers (Tabelle <c>warehouse.warehouse_counters</c>, Gesamtplan 3.3).</summary>
public interface IWarehouseCounter
{
    /// <summary>Nächste «Inventar ID» (höchste vergebene + 1; gleichzeitige Aufrufe erhalten verschiedene Nummern).</summary>
    Task<int> NextInventoryNumberAsync(CancellationToken ct = default);
}
