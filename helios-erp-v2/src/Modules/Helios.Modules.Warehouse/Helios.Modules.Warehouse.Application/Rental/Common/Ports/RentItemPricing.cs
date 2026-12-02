namespace Helios.Modules.Warehouse.Application.Rental.Common.Ports;

/// <summary>
/// Port zum Artikel (Gesamtplan 3.2, bisher <c>IRentItemCatalog</c>; Namen und Merkmale über
/// <c>IWarehouseItemCatalog</c>): Verkaufsartikel zum Mietartikel (R-15) und Preise der Preisliste (R-55).
/// Adapter: <c>I/Warehouse/Rental/RentItemPricingAdapter.cs</c> (Paket MV).
/// </summary>
public interface IRentItemPricing
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Je Mietartikel die nicht gelöschten Artikel, deren 4. Artikelnummer seine Artikelnummer ist (R-15).</summary>
    Task<IReadOnlyList<RentSaleItem>> FindSaleItemsAsync(IReadOnlyCollection<Guid> rentItemIds, CancellationToken cancellationToken);

    /// <summary>Preise der Preisliste (alter Schlüssel; leer bzw. ohne Preis: Standardpreisliste) am Tag.</summary>
    Task<IReadOnlyList<RentItemRate>> GetRatesAsync(
        IReadOnlyCollection<Guid> itemIds,
        DateOnly date,
        int? priceListLegacyId,
        CancellationToken cancellationToken);
}

/// <summary>Verkaufsartikel eines Mietartikels.</summary>
public sealed record RentSaleItem(Guid RentItemId, IReadOnlyList<Guid> SaleItemIds);

/// <summary>Preis eines Artikels.</summary>
public sealed record RentItemRate(Guid ItemId, bool HasPrice, decimal UnitPrice);

/// <summary>Ersatz-Umsetzung, solange der Artikel nicht angeschlossen ist: leere Listen.</summary>
public sealed class UnavailableRentItemPricing : IRentItemPricing
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "rent_item_pricing";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<RentSaleItem>> FindSaleItemsAsync(IReadOnlyCollection<Guid> rentItemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentSaleItem>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<RentItemRate>> GetRatesAsync(
        IReadOnlyCollection<Guid> itemIds,
        DateOnly date,
        int? priceListLegacyId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentItemRate>>([]);
}
