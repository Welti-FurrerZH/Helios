using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>
/// Ein Artikel, wie die Offerte ihn beim Einfügen einer Position abschreibt (Entwurf Offerte 3.4,
/// 6.2; Anbieter: Modul Artikel, <c>GetItemOption</c>).
/// </summary>
/// <param name="ItemId">Id des Artikels.</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Name">Bezeichnung in der verlangten Sprache (ersatzweise Deutsch).</param>
/// <param name="GroupTypeNumber">Art der Artikelgruppe (Typ 1078); 0 ohne Gruppe.</param>
/// <param name="IsWarehouseRent">Kennzeichen «Lagermiete» der Gruppe.</param>
/// <param name="UnitNumber">Mengeneinheit (Typ 1072).</param>
/// <param name="VatCodeDomesticId">MwSt.-Code Inland.</param>
/// <param name="IsDiscountAllowed">«Rabatt berechtigt».</param>
/// <param name="IsFlatPrice">«Pauschalpreis».</param>
/// <param name="IsActive">Der Artikel ist aktiv.</param>
/// <param name="IsHelperItem">Hilfsartikel (mit 4. Artikelnummer); in der Auswahl der Offerte nicht wählbar.</param>
public sealed record OfferCatalogItem(
    Guid ItemId,
    string Number,
    string Name,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    int UnitNumber,
    Guid? VatCodeDomesticId,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    bool IsActive,
    bool IsHelperItem);

/// <summary>Artikel für die Positionen der Offerte (Port; Anbieter: Modul Artikel).</summary>
public interface IOfferItemCatalog
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die genannten Artikel, auch nicht aktive und Hilfsartikel, mit Texten in der Sprache der
    /// Offerte. Artikel, die es nicht (mehr) gibt, fehlen in der Antwort.
    /// </summary>
    /// <param name="itemIds">Die gesuchten Ids; doppelte schaden nicht.</param>
    /// <param name="language">Sprache der Offerte (de, fr, it, en).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<OfferCatalogItem>>> GetItemsAsync(
        IReadOnlyCollection<Guid> itemIds,
        string language,
        CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): Ohne Artikel lässt
/// sich keine Position einfügen; bestehende Positionen bleiben bearbeitbar.
/// </summary>
public sealed class UnavailableOfferItemCatalog : IOfferItemCatalog
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<OfferCatalogItem>>> GetItemsAsync(
        IReadOnlyCollection<Guid> itemIds,
        string language,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<IReadOnlyList<OfferCatalogItem>>(IntegrationErrors.Unavailable("offer_item_catalog")));
}
