namespace Helios.Shared.Domain.Pricing;

/// <summary>
/// Art einer Position. Die Werte sind die Art der Artikelgruppe; 31 steht für Miete mit dem
/// Kennzeichen «Lagermiete».
/// Fundstelle: <c>docs/geschaeft/geschaeftskern-vertrag.md</c>, Abschnitt 4.2.
/// </summary>
public enum PriceLineKind
{
    /// <summary>Übrige Arten (Artikelgruppen 5, 8, 9 und unbekannte).</summary>
    Other = 0,

    /// <summary>Verkauf.</summary>
    Sales = 1,

    /// <summary>Dienstleistung; der Faktor (Stunden) zählt.</summary>
    Service = 2,

    /// <summary>Miete; der Faktor (Periode) zählt.</summary>
    Rent = 3,

    /// <summary>Gebühr; ein Rabatt der einzelnen Zeile gilt nie.</summary>
    Fee = 4,

    /// <summary>Pauschal national.</summary>
    FlatNational = 6,

    /// <summary>Pauschal international.</summary>
    FlatInternational = 7,

    /// <summary>Lagermiete: Artikelgruppe der Art Miete (3) mit Kennzeichen «Lagermiete»; der Faktor (Periode) zählt.</summary>
    WarehouseRent = 31,
}

/// <summary>
/// Abbildung zwischen der Art der Artikelgruppe und <see cref="PriceLineKind"/>, dazu die Frage,
/// ob der Faktor zählt, und die Reihenfolge der Anzeige.
/// Fundstelle: <c>docs/geschaeft/geschaeftskern-vertrag.md</c>, Abschnitt 4.2 und 4.3, RK-2; Testfall T-29.
/// </summary>
public static class PriceLineKinds
{
    private const int RentGroupTypeNumber = 3;

    /// <summary>
    /// Reihenfolge der Arten in Anzeige und Druck: Dienstleistung, Verkauf, Miete, Lagermiete,
    /// Gebühr, Pauschal national, Pauschal international, Übrige (2, 1, 3, 31, 4, 6, 7, 0).
    /// Fundstelle: Vertrag 4.2.
    /// </summary>
    public static IReadOnlyList<PriceLineKind> DisplayOrder { get; } = Array.AsReadOnly<PriceLineKind>(
    [
        PriceLineKind.Service,
        PriceLineKind.Sales,
        PriceLineKind.Rent,
        PriceLineKind.WarehouseRent,
        PriceLineKind.Fee,
        PriceLineKind.FlatNational,
        PriceLineKind.FlatInternational,
        PriceLineKind.Other,
    ]);

    /// <summary>
    /// Art der Position aus der Art der Artikelgruppe. Regel: 1, 2, 4, 6, 7 ergeben die gleichnamige
    /// Art; 3 ergibt Miete, mit Kennzeichen «Lagermiete» <see cref="PriceLineKind.WarehouseRent"/>;
    /// 5, 8, 9 und jede unbekannte Nummer ergeben <see cref="PriceLineKind.Other"/>. Das Kennzeichen
    /// wirkt nur bei der Art 3.
    /// Fundstelle: Vertrag 4.2; Testfall T-29.
    /// </summary>
    /// <param name="groupTypeNumber">Art der Artikelgruppe.</param>
    /// <param name="isWarehouseRent">Kennzeichen «Lagermiete» des Artikels.</param>
    /// <returns>Die Art der Position.</returns>
    public static PriceLineKind FromItemGroup(int groupTypeNumber, bool isWarehouseRent) => groupTypeNumber switch
    {
        1 => PriceLineKind.Sales,
        2 => PriceLineKind.Service,
        RentGroupTypeNumber => isWarehouseRent ? PriceLineKind.WarehouseRent : PriceLineKind.Rent,
        4 => PriceLineKind.Fee,
        6 => PriceLineKind.FlatNational,
        7 => PriceLineKind.FlatInternational,
        _ => PriceLineKind.Other,
    };

    /// <summary>
    /// Art der Artikelgruppe zu einer Art der Position. Regel: Lagermiete (31) ergibt 3, jede andere
    /// Art ihre eigene Nummer; ein Wert ausserhalb der Aufzählung ergibt 0 wie
    /// <see cref="PriceLineKind.Other"/>.
    /// Fundstelle: Vertrag 4.2; Testfall T-29.
    /// </summary>
    /// <param name="kind">Die Art der Position.</param>
    /// <returns>Die Art der Artikelgruppe.</returns>
    public static int ToGroupTypeNumber(PriceLineKind kind) => kind switch
    {
        PriceLineKind.WarehouseRent => RentGroupTypeNumber,
        PriceLineKind.Sales
            or PriceLineKind.Service
            or PriceLineKind.Rent
            or PriceLineKind.Fee
            or PriceLineKind.FlatNational
            or PriceLineKind.FlatInternational => (int)kind,
        _ => (int)PriceLineKind.Other,
    };

    /// <summary>
    /// Gibt an, ob bei dieser Art der Faktor (Stunden bzw. Periode) in die Zeile eingeht. Regel:
    /// wahr für Dienstleistung, Miete und Lagermiete. Ob die Zeile «Pauschalpreis» trägt, prüft
    /// <see cref="PriceLineCalculator.Factor"/>.
    /// Fundstelle: Vertrag 4.2 und 4.3, RK-2.
    /// </summary>
    /// <param name="kind">Die Art der Position.</param>
    /// <returns><c>true</c>, wenn der Faktor zählt.</returns>
    public static bool UsesFactor(PriceLineKind kind) =>
        kind is PriceLineKind.Service or PriceLineKind.Rent or PriceLineKind.WarehouseRent;
}
