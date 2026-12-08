namespace Helios.Modules.Warehouse.Domain.Locations;

/// <summary>
/// Datenzugriff auf Lagerorte (Entwurf «Lager» 8.3). Ohne gelöschte Orte, ausser wo genannt; mit
/// den Freigaben. Speichert nicht: Der Befehl speichert einmal (Gesamtplan 1.1).
/// </summary>
public interface IStorageLocationRepository
{
    /// <summary>Der Ort mit seinen Freigaben (verfolgt); <c>null</c>, wenn es ihn nicht gibt oder er gelöscht ist.</summary>
    Task<StorageLocation?> GetAsync(StorageLocationId id, CancellationToken ct = default);

    /// <summary>Mehrere Orte mit Freigaben (verfolgt), höchstens 500 Ids; gelöschte fehlen.</summary>
    Task<IReadOnlyList<StorageLocation>> ListAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default);

    /// <summary>Alle Orte der Arten 1 bis 6 ohne gelöschte, mit Freigaben, nicht verfolgt (≈ 1'000 Zeilen).</summary>
    Task<IReadOnlyList<StorageLocation>> ListStructureAsync(CancellationToken ct = default);

    /// <summary>
    /// Die direkten Kinder eines Orts ohne gelöschte, mit Freigaben, nicht verfolgt, je Ebene nach
    /// Bezeichnung wie der Baum (R-L09, <see cref="Rules.LocationRules.LabelOrder"/>); mehr als 50'000
    /// Kinder scheitern, statt still gekürzt zu werden.
    /// </summary>
    Task<IReadOnlyList<StorageLocation>> ListChildrenAsync(StorageLocationId parentId, CancellationToken ct = default);

    /// <summary>
    /// Container bzw. Liftvans (Reiter «Container», «Palettenplatz/Liftvan»), nicht verfolgt, nach
    /// Nummer; <paramref name="search"/> sucht in Nummer und Text (Teiltext, ohne Gross/Klein).
    /// </summary>
    Task<(IReadOnlyList<StorageLocation> Items, int Total)> ListContainersAsync(
        StorageLocationKind kind,
        string? search,
        int skip,
        int take,
        CancellationToken ct = default);

    /// <summary>Ein übernommener Ort über seinen alten Schlüssel, auch gelöscht (Übernahme).</summary>
    Task<StorageLocation?> FindByLegacyMappingIdAsync(int legacyMappingId, CancellationToken ct = default);

    void Add(StorageLocation location);

    void Update(StorageLocation location);

    /// <summary>
    /// Schreibt den Ort beim Speichern, auch wenn sich nur seine Freigaben ändern: Die Versionsmarke wird
    /// geprüft und wechselt, die Prüfspalten werden gestempelt (LE 3.1).
    /// </summary>
    void Touch(StorageLocation location) => Update(location);

    /// <summary>Löscht weich (R-L04); die Bedingungen prüft der Befehl vorher.</summary>
    void Remove(StorageLocation location);
}
