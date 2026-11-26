using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R5 (Entwurf «Rechnung» 6.1): Artikel (Momentaufnahme für die Position) und Preisfindung
/// (R-23). Adapter: <c>Integration/Invoice/Items/InvoiceItemCatalogAdapter.cs</c> (Paket R7) mit
/// <c>ListItemOptionsByIds</c>, <c>FindItemPrice</c> und <c>GetCompanyPricingDefaults</c>.
/// </summary>
public interface IInvoiceItemCatalog
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Die Artikel mit diesen Ids, Bezeichnung in der Sprache der Rechnung; unbekannte fehlen.</summary>
    Task<IReadOnlyList<InvoiceItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken);

    /// <summary>
    /// Preis des Artikels in Hauswährung am Stichtag: Preisliste der Anfrage, sonst die
    /// Standardpreisliste des Bereichs bzw. der Firma; <c>null</c>, wenn keine Liste einen Preis führt.
    /// </summary>
    Task<decimal?> FindPriceAsync(InvoicePriceRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Die Artikel mit diesen Artikelnummern (Standardpositionen je Bereich, R-09); unbekannte fehlen.
    /// Vorgabe: keine. Ein Adapter überschreibt die Methode, sobald der Artikel die Suche nach Nummern
    /// anbietet; bis dahin schlägt die Rechnung keine Standardpositionen vor.
    /// </summary>
    Task<IReadOnlyList<InvoiceItem>> FindByNumbersAsync(IReadOnlyCollection<string> itemNumbers, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceItem>>([]);
}

/// <summary>Momentaufnahme eines Artikels für die Rechnungsposition (3.2).</summary>
/// <param name="Name">Bezeichnung in der verlangten Sprache, ersatzweise Deutsch.</param>
/// <param name="Kind">Art der Preiszeile aus Artikelgruppe und «Lagermiete».</param>
/// <param name="LedgerAccountId">Inlandkonto des Artikels (R-55); das Exportkonto wird nie gewählt.</param>
/// <param name="IsOverwritable">Die Bezeichnung schreibt der Benutzer (R-26).</param>
/// <param name="IsHelperItem">Hilfsartikel: steht im Dialog nicht zur Wahl (R-28).</param>
/// <param name="MinQuantity">
/// Mindestmenge des Artikels (Altsystem <c>decMinQty</c>): Die Serienfakturierung verrechnet eine
/// Mietposition mindestens mit dieser Menge (R-82). 0 = keine; Vorgabe, solange der Adapter sie nicht liefert.
/// </param>
public sealed record InvoiceItem(
    Guid Id,
    string Number,
    string Name,
    int UnitNumber,
    PriceLineKind Kind,
    Guid? LedgerAccountId,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    bool IsOverwritable,
    bool IsHelperItem,
    bool IsActive,
    decimal MinQuantity = 0m);

/// <summary>Anfrage der Preisfindung (R-23).</summary>
/// <param name="Date">Stichtag: Valutadatum, sonst heute.</param>
/// <param name="PriceListId">Preisliste des Auftrags, sonst des Kunden; <c>null</c> = nur Standardpreisliste.</param>
/// <param name="DepartmentId">Bereich der Rechnung (bestimmt die Standardpreisliste).</param>
public sealed record InvoicePriceRequest(Guid ItemId, DateOnly Date, decimal Quantity, Guid? PriceListId, Guid? DepartmentId);

/// <summary>Ersatz-Umsetzung: keine Artikel, kein Preis. Folge: Positionen von Hand sind nicht möglich.</summary>
public sealed class UnavailableInvoiceItemCatalog : IInvoiceItemCatalog
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<InvoiceItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceItem>>([]);

    /// <inheritdoc />
    public Task<decimal?> FindPriceAsync(InvoicePriceRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<decimal?>(null);
}
