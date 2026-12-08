namespace Helios.Modules.Warehouse.Domain.Rental.Rules;

/// <summary>Reine Regeln einer Position des Mietkontos (Entwurf Mietkonto 4.14).</summary>
public static class RentLineRules
{
    /// <summary>Art der Artikelgruppe «Miete» (Typgruppe 1078).</summary>
    public const int RentGroupType = 3;

    /// <summary>Art der Artikelgruppe «Hilfsmaterial» (Typgruppe 1078).</summary>
    public const int HelperGroupType = 9;

    /// <summary>Präfix des Journaltexts einer Lieferung (R-09).</summary>
    public const string DeliveryText = "Lieferung";

    /// <summary>Präfix des Journaltexts einer Rücknahme (R-09).</summary>
    public const string ReturnText = "Rücknahme";

    /// <summary>
    /// R-01, Gesamtplan 3.3: Ins Mietkonto gehört eine Bewegung, wenn der Artikel eine Artikelgruppe der Art 3
    /// «Miete» oder 9 «Hilfsmaterial» ohne «Lagermiete» hat und eine Auftragsposition angegeben ist.
    /// </summary>
    public static bool BelongsToRentAccount(int groupTypeNumber, bool isWarehouseRent, Guid? positionId) =>
        groupTypeNumber is RentGroupType or HelperGroupType
        && !isWarehouseRent
        && positionId is { } position
        && position != Guid.Empty;

    /// <summary>R-07: «Buchung» nur auf eine nicht geschlossene Position.</summary>
    public static bool CanBook(RentAccountLine line) => !Line(line).IsClosed;

    /// <summary>R-11: «Konto schliessen» in der Maske «Mietkonto» nur bei offener Position mit Saldo &gt; 0.</summary>
    public static bool CanClose(RentAccountLine line) => !Line(line).IsClosed && line.Balance > 0m;

    /// <summary>R-12: «Konto öffnen» nur bei geschlossener Position.</summary>
    public static bool CanReopen(RentAccountLine line) => Line(line).IsClosed;

    /// <summary>Reg. C-091: «Festpreis je Periode» setzen oder entfernen nur auf einer nicht geschlossenen Position.</summary>
    public static bool CanSetFixedPrice(RentAccountLine line) => !Line(line).IsClosed;

    /// <summary>R-14: «Offener Saldo Verkauf» nur bei offener Position mit Saldo &gt; 0.</summary>
    public static bool CanSell(RentAccountLine line) => !Line(line).IsClosed && line.Balance > 0m;

    /// <summary>R-43: offener Mietartikel (nicht geschlossen, Menge &gt; Rücknahme, keine Lagermiete).</summary>
    public static bool IsOpenRentItem(RentAccountLine line) =>
        !Line(line).IsClosed && line.Quantity > line.ReturnedQuantity && !line.IsWarehouseRent;

    /// <summary>R-44: offene Güter (nicht geschlossen, Menge ≠ Rücknahme, beide Kontoarten).</summary>
    public static bool HasOpenGoods(RentAccountLine line) => !Line(line).IsClosed && line.Quantity != line.ReturnedQuantity;

    /// <summary>
    /// R-46: Kandidat des Laufs «automatisch schliessen»: mit Auftragsposition, Art 3 ohne Lagermiete, ohne
    /// Seriennummer, Saldo &gt; 0 (Original: ≠ 0, F-11); auch geschlossene.
    /// </summary>
    public static bool IsAutoCloseCandidate(RentAccountLine line) =>
        Line(line).PositionId is not null
        && line.ItemGroupTypeNumber == RentGroupType
        && !line.IsWarehouseRent
        && !line.HasSerialNumbers
        && line.Balance > 0m;

    /// <summary>
    /// R-51: Kandidat für «Bestand» des Mietverlaufs: nicht geschlossen, Art 3 ohne Lagermiete, Saldo &gt; 0,
    /// mit Auftragsposition. Ob ein Dossier besteht, prüft der Lauf.
    /// </summary>
    public static bool IsHistoryCandidate(RentAccountLine line) =>
        !Line(line).IsClosed
        && line.ItemGroupTypeNumber == RentGroupType
        && !line.IsWarehouseRent
        && line.Balance > 0m
        && line.PositionId is not null;

    /// <summary>
    /// R-52: Journalzeile für «Verkauf» des Mietverlaufs: Art «Verkauf» oder «automatische Rücknahme», noch
    /// nicht erfasst, Position geschlossen und ausgeglichen, Art 3 ohne Lagermiete.
    /// </summary>
    public static bool IsHistorySale(RentAccountLine line, RentJournalEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Line(line).IsClosed
            && line.Balance == 0m
            && line.ItemGroupTypeNumber == RentGroupType
            && !line.IsWarehouseRent
            && !entry.IsRecordedInHistory
            && RentJournalEntry.RecordsInHistory(entry.Kind);
    }

    /// <summary>R-30: Quelle der Mietperioden (nicht geschlossen; ob etwas zu fakturieren ist, rechnet <see cref="RentPeriodCalculator"/>).</summary>
    public static bool IsPeriodCandidate(RentAccountLine line) => !Line(line).IsClosed;

    /// <summary>R-63: offene Position für den Transfer (nicht geschlossen, Saldo &gt; 0, Art 3 ohne Lagermiete).</summary>
    public static bool IsTransferCandidate(RentAccountLine line) =>
        !Line(line).IsClosed && line.Balance > 0m && line.ItemGroupTypeNumber == RentGroupType && !line.IsWarehouseRent;

    /// <summary>
    /// R-47: Valuta der automatischen Rücknahme = späteste Valuta des Journals + 1 Tag; ohne Journal Eingang
    /// (Schweizer Zeit) + 1 Tag (Original wählt solche Positionen nie aus, F-11).
    /// </summary>
    public static DateOnly AutoReturnValueDate(DateOnly? latestValueDate, DateTimeOffset enteredAt) =>
        (latestValueDate ?? RentalValues.SwissDate(enteredAt)).AddDays(1);

    /// <summary>
    /// R-41: Die Rechnung schliesst die Position, wenn eine Periode «Abschlussrechnung» trägt oder die Position
    /// ganz zurückgegeben ist und das gemeldete «bis» die letzte Rückgabe erreicht.
    /// </summary>
    /// <param name="isFinalInvoice">Eine gemeldete Periode trägt «Abschlussrechnung».</param>
    /// <param name="balance">Saldo der Position.</param>
    /// <param name="lastReturn">Valuta der letzten Rückgabe, sonst <c>null</c>.</param>
    /// <param name="invoicedThrough">Spätestes gemeldetes «bis».</param>
    public static bool ClosesOnInvoice(bool isFinalInvoice, decimal balance, DateOnly? lastReturn, DateOnly invoicedThrough) =>
        isFinalInvoice || (balance <= 0m && lastReturn is { } last && invoicedThrough >= last);

    /// <summary>
    /// R-09: Text der Journalzeile einer Buchung von Hand: «Lieferung: » bzw. «Rücknahme: » + Buchungstext,
    /// ohne Buchungstext «Lieferung» bzw. «Rücknahme» (Original: leer, F-04).
    /// </summary>
    public static string BookingText(RentMoveType moveType, string? text)
    {
        var prefix = moveType switch
        {
            RentMoveType.Delivery => DeliveryText,
            RentMoveType.Return => ReturnText,
            _ => throw new ArgumentOutOfRangeException(nameof(moveType), moveType, "Unbekannte Bewegungsart."),
        };
        var value = text?.Trim();
        return string.IsNullOrEmpty(value) ? prefix : $"{prefix}: {value}";
    }

    private static RentAccountLine Line(RentAccountLine line) => line ?? throw new ArgumentNullException(nameof(line));
}
