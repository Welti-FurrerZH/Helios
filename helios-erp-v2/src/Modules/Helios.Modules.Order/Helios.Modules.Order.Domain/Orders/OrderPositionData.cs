namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Die änderbaren Eingaben einer Position (Entwurf Auftrag 3.4; Altsystem <c>tblOrderDetail</c>).
/// Die Beträge sind keine Eingabe: Sie rechnet der Rechenkern
/// (<see cref="OrderPosition.ApplyCalculation"/>).
/// </summary>
public sealed record OrderPositionData
{
    /// <summary>Menge (<c>decQty</c>); Vorgabe 1. Negativ ist zulässig (Gutschrift).</summary>
    public decimal Quantity { get; init; } = 1m;

    /// <summary>Faktor: Stunden bzw. Periode (<c>decHRPeriod</c>); zählt nur nach RK-2.</summary>
    public decimal Factor { get; init; }

    /// <summary>Preis in Hauswährung (<c>decPrice</c>); 0 ist zulässig (R-26).</summary>
    public decimal UnitPrice { get; init; }

    /// <summary>Preis in Fremdwährung (<c>decPriceFC</c>); ohne Fremdwährung derselbe Wert wie <see cref="UnitPrice"/>.</summary>
    public decimal UnitPriceForeign { get; init; }

    /// <summary>Rabatt der Zeile in Prozent (<c>decDiscount</c>).</summary>
    public decimal DiscountPercent { get; init; }

    /// <summary>Faktor brutto (<c>decGrossHRPeriod</c>); ohne Oberfläche, gelesen von Druck, Mobile, Lager.</summary>
    public decimal GrossFactor { get; init; }

    /// <summary>Auftragsart der Zeile (<c>intOrderTyp</c>); ohne Oberfläche, geschrieben von Mietkonto, Lager, Mobile.</summary>
    public int OrderTypeNumber { get; init; }

    /// <summary>Raum (<c>strRoom</c>); ohne Oberfläche.</summary>
    public string? Room { get; init; }
}

/// <summary>
/// Momentaufnahme des Artikels an der Position (Entwurf Auftrag 3.4, N-07; Vertrag 2.7): Das Modul
/// Auftrag liest die Tabellen des Artikels nicht und braucht diese Angaben, um auf dem Server zu
/// rechnen. Spätere Änderungen am Artikel wirken auf bestehende Positionen nicht.
/// </summary>
/// <param name="ItemId">Der Artikel (<c>intItemID</c>) → Modul Artikel.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung in der Sprache des Auftrags.</param>
/// <param name="UnitNumber">Einheit (Typnummer des Artikels).</param>
/// <param name="GroupTypeNumber">Art der Artikelgruppe (<c>tblItemGroup.intType</c>).</param>
/// <param name="IsWarehouseRent">Gruppe mit Kennzeichen Lagermiete.</param>
/// <param name="IsDiscountAllowed">Rabattberechtigt (<c>tblItem.IsDiscountAllowed</c>).</param>
/// <param name="IsFlatPrice">Pauschalpreis (<c>tblItem.IsCalculateFlat</c>).</param>
/// <param name="VatCodeId">Inland-MwSt.-Code des Artikels → Modul Finanzen.</param>
public sealed record OrderPositionItem(
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    int UnitNumber,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    Guid? VatCodeId);
