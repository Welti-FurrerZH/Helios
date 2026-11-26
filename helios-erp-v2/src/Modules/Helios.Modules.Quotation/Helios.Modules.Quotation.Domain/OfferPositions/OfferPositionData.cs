namespace Helios.Modules.Quotation.Domain.OfferPositions;

/// <summary>
/// Abschrift der Artikeldaten, die eine Position beim Einfügen erhält (Entwurf Offerte 3.4). Die
/// Position liest den Artikel danach nicht mehr: Text, Schalter und MwSt.-Code bleiben, wie sie
/// beim Einfügen waren. Das Original las sie bei jedem Laden neu aus dem Artikel
/// (<c>usp_QUOT_GetQuotationDetail.sql:69</c>, <c>:104-105</c>).
/// </summary>
/// <param name="ItemId">Der Artikel (Modul Artikel, nur als Id).</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung in der Sprache der Offerte.</param>
/// <param name="UnitNumber">Mengeneinheit (Wert des Typs 1072).</param>
/// <param name="IsDiscountAllowed">«Rabatt berechtigt».</param>
/// <param name="IsFlatPrice">«Pauschalpreis»: Stunden bzw. Periode zählen nicht.</param>
/// <param name="VatCodeId">Inland-MwSt.-Code des Artikels (Modul Finanzen, nur als Id); leer = ohne Code.</param>
public sealed record OfferPositionItem(
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    int UnitNumber,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    Guid? VatCodeId);

/// <summary>
/// Eingaben einer Position, die der Benutzer ändern kann.
/// </summary>
/// <param name="Quantity">Menge (Altsystem <c>decQty</c>, decimal(10,2)).</param>
/// <param name="Period">Stunden bzw. Periode (Altsystem <c>decHRPeriod</c>, decimal(10,2)).</param>
/// <param name="UnitPrice">Preis in Hauswährung (Altsystem <c>decPrice</c>, decimal(18,2)).</param>
/// <param name="UnitPriceForeign">Preis in Fremdwährung (Altsystem <c>decPriceFC</c>); ohne Fremdwährung derselbe Wert.</param>
/// <param name="DiscountPercent">Rabatt der Zeile in Prozent (Altsystem <c>decDiscount</c>, decimal(5,2)).</param>
public sealed record OfferPositionValues(
    decimal Quantity,
    decimal Period,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent);
