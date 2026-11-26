using FluentResults;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>
/// Preisliste in beiden Formen, die die Preisfindung annimmt: als Id einer Preisliste der Maske
/// «Artikelpreise» und als Schlüssel des Altsystems (gilt nur, solange die Id fehlt).
/// </summary>
/// <param name="PriceListId">Id der Preisliste.</param>
/// <param name="PriceListLegacyId">Schlüssel des Altsystems.</param>
public sealed record OfferPriceListRef(Guid? PriceListId, int? PriceListLegacyId)
{
    /// <summary>Keine Preisliste.</summary>
    public static OfferPriceListRef None { get; } = new(null, null);

    /// <summary>Eine der beiden Formen ist gesetzt.</summary>
    public bool IsSet => (PriceListId is { } id && id != Guid.Empty) || PriceListLegacyId is > 0;
}

/// <summary>Anfrage an die Preisfindung (Anbieter: <c>FindItemPrice</c> im Modul Artikel).</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Date">Stichtag: Offertdatum (Register C-037).</param>
/// <param name="Quantity">Menge; bestimmt nur den Zeilenbetrag der Preisfindung.</param>
/// <param name="PriceList">Preisliste der Offerte, sonst die des Kunden.</param>
/// <param name="FallbackPriceList">Standardpreisliste von Bereich bzw. Firma.</param>
public sealed record OfferPriceRequest(
    Guid ItemId,
    DateOnly Date,
    decimal Quantity,
    OfferPriceListRef PriceList,
    OfferPriceListRef FallbackPriceList);

/// <summary>Ergebnis der Preisfindung.</summary>
/// <param name="HasPrice">Es wurde ein Preis gefunden; sonst ist der Preis 0 (Register A-046).</param>
/// <param name="UnitPrice">Preis je Einheit in Hauswährung.</param>
/// <param name="Source">Herkunft als Text der Preisfindung (z. B. Preisliste, Standardpreisliste, kein Preis).</param>
/// <param name="PriceListId">Preisliste, aus der der Preis stammt.</param>
public sealed record OfferPriceQuote(bool HasPrice, decimal UnitPrice, string Source, Guid? PriceListId)
{
    /// <summary>Kein Preis: 0.</summary>
    public static OfferPriceQuote None { get; } = new(false, 0m, string.Empty, null);
}

/// <summary>
/// Preise für die Positionen der Offerte (Port; Anbieter: Modul Artikel für den Preis, Modul
/// Kunden für die Preisliste des Kunden, Systemverwaltung für die Standardpreisliste von Bereich
/// und Firma). Die Reihenfolge «Offerte → Kunde → Bereich/Firma» bestimmt die Offerte selbst.
/// </summary>
public interface IOfferPriceSource
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Die Standardpreisliste für einen Bereich: die des Bereichs, sonst die der Firma (<c>GetCompanyPricingDefaults</c>).</summary>
    /// <param name="departmentId">Bereich der Offerte.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<OfferPriceListRef>> GetFallbackPriceListAsync(Guid departmentId, CancellationToken cancellationToken);

    /// <summary>Die Preisliste eines Kunden (<c>GetCustomerOption</c>); <see cref="OfferPriceListRef.None"/>, wenn er keine führt.</summary>
    /// <param name="customerId">Kunde der Offerte.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<OfferPriceListRef>> GetCustomerPriceListAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Der Preis eines Artikels (<c>FindItemPrice</c>): Liste → Periode am Stichtag → Standardliste → 0.</summary>
    /// <param name="request">Die Anfrage.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<OfferPriceQuote>> FindPriceAsync(OfferPriceRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): keine Preislisten und
/// kein Preis. Positionen lassen sich mit dem Preis 0 einfügen und von Hand bepreisen.
/// </summary>
public sealed class UnavailableOfferPriceSource : IOfferPriceSource
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<OfferPriceListRef>> GetFallbackPriceListAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(OfferPriceListRef.None));

    /// <inheritdoc />
    public Task<Result<OfferPriceListRef>> GetCustomerPriceListAsync(Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(OfferPriceListRef.None));

    /// <inheritdoc />
    public Task<Result<OfferPriceQuote>> FindPriceAsync(OfferPriceRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(OfferPriceQuote.None));
}
