namespace Helios.Modules.Warehouse.Application.Common.Ports;

/// <summary>Artikel aus dem Artikelstamm (Momentaufnahme für Buchen, Listen, Mietkonto, Kundenlager).</summary>
/// <param name="Id">Der Artikel.</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Name">Bezeichnung in der verlangten Sprache.</param>
/// <param name="GroupTypeNumber">Gruppenart (1 Verkauf, 3 Miete, 9 Hilfsmaterial, …).</param>
/// <param name="IsWarehouseRent">Lagermiete.</param>
/// <param name="GroupId">Artikelgruppe.</param>
/// <param name="CategoryId">Kategorie.</param>
/// <param name="HasSerialNumbers">Mit Seriennummern.</param>
/// <param name="IsHelperItem">Hilfsartikel.</param>
/// <param name="IsWarehouseBox">Lagerkiste.</param>
/// <param name="IsActive">Aktiv.</param>
public sealed record WarehouseItem(
    Guid Id,
    string Number,
    string Name,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    Guid? GroupId,
    Guid? CategoryId,
    bool HasSerialNumbers,
    bool IsHelperItem,
    bool IsWarehouseBox,
    bool IsActive);

/// <summary>
/// Modulweiter Port (Gesamtplan 3.1): Artikel. Ersetzt Entwurf «Lager» P-L4, Mietkonto
/// <c>IRentItemCatalog.GetManyAsync</c> und Kundenlager <c>P-W2.GetItemsAsync</c>. Adapter:
/// <c>Integration/Warehouse/Core/WarehouseItemCatalogAdapter.cs</c>.
/// </summary>
public interface IWarehouseItemCatalog
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Die Artikel (unbekannte fehlen in der Liste).</summary>
    /// <param name="itemIds">Die Artikel.</param>
    /// <param name="language">Sprache der Bezeichnung (<c>de</c>, <c>fr</c>, …).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WarehouseItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung: leer. Folge: Das Lager bucht nicht («Artikel nicht verfügbar»), Mietkonto und
/// Kundenlager zeigen leere Namen.
/// </summary>
public sealed class UnavailableWarehouseItemCatalog : IWarehouseItemCatalog
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<WarehouseItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseItem>>([]);
}
