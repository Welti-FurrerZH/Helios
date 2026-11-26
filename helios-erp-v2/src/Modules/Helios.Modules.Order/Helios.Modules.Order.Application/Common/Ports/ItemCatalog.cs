using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Artikel und Preisvorschlag aus dem Modul Artikel (Entwurf Auftrag 6.1). Adapter (Paket 4):
/// <c>Integration/Order/Tasks/ItemCatalogAdapter.cs</c> mit <c>GetItemOption(id, language)</c> und
/// <c>FindItemPrice(…)</c>; beide verlangen nur eine Anmeldung.
/// </summary>
public interface IItemCatalog
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>Momentaufnahme eines Artikels mit der Bezeichnung in der Sprache des Auftrags; <c>null</c>, wenn unbekannt.</summary>
    /// <param name="itemId">Der Artikel.</param>
    /// <param name="language">Sprache des Auftrags (de, fr, it, en); ohne Übersetzung gilt der deutsche Text.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<ItemSnapshot?> GetAsync(Guid itemId, string language, CancellationToken cancellationToken);

    /// <summary>
    /// Preisvorschlag der Preisfindung (R-25, R-27): Preisliste des Auftrags, sonst Standardpreisliste
    /// der Firma, Stichtag = Auftragsdatum; 0 ohne Preis.
    /// </summary>
    Task<decimal> FindUnitPriceAsync(Guid itemId, DateOnly date, Guid? priceListId, CancellationToken cancellationToken);
}

/// <summary>
/// Momentaufnahme eines Artikels für eine Position (Entwurf Auftrag 3.4, 6.1). Gegenüber 6.1 mit
/// Einheit und Inland-MwSt.-Code, weil die Position beide als Momentaufnahme führt (Vertrag 2.7, 4.4).
/// </summary>
public sealed record ItemSnapshot(
    Guid Id,
    string Number,
    string Name,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    bool IsActive,
    int UnitNumber = 0,
    Guid? VatCodeId = null)
{
    /// <summary>Die Momentaufnahme des Artikels für <c>OrderPosition.Create</c>.</summary>
    public OrderPositionItem ToPositionItem() =>
        new(Id, Number, Name, UnitNumber, GroupTypeNumber, IsWarehouseRent, IsDiscountAllowed, IsFlatPrice, VatCodeId);
}

/// <summary>
/// Ersatz-Umsetzung, solange das Modul Artikel nicht angeschlossen ist (Entwurf 6.1): kein Artikel,
/// Preis 0. <c>AddOrderPositions</c> nimmt dann Momentaufnahme und Preis aus der Anfrage der
/// Oberfläche, die sie über die API des Artikels lädt.
/// </summary>
public sealed class UnavailableItemCatalog : IItemCatalog
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<ItemSnapshot?> GetAsync(Guid itemId, string language, CancellationToken cancellationToken) =>
        Task.FromResult<ItemSnapshot?>(null);

    /// <inheritdoc />
    public Task<decimal> FindUnitPriceAsync(Guid itemId, DateOnly date, Guid? priceListId, CancellationToken cancellationToken) =>
        Task.FromResult(0m);
}
