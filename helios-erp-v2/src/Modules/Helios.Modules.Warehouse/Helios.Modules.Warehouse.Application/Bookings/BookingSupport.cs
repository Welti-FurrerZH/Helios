using System.Globalization;
using Helios.Modules.Warehouse.Domain.Stock;

namespace Helios.Modules.Warehouse.Application.Bookings;

/// <summary>
/// Regelnamen der Lagerbuchungen (Paket LB) zusätzlich zu den Regeln einer Zeile
/// (<c>WarehouseRuleNames.Booking*</c>, R-L20 bis R-L22).
/// </summary>
public static class BookingRuleNames
{
    /// <summary>Die Buchung braucht eine Id (R-L35).</summary>
    public const string BookingIdRequired = "warehouse.booking.booking_id_required";

    /// <summary>Unbekannter Reiter (einlagern, auslagern, umlagern).</summary>
    public const string ModeInvalid = "warehouse.booking.mode_invalid";

    /// <summary>Die Buchung braucht 1 bis <see cref="BookingLimits.MaxLines"/> Zeilen.</summary>
    public const string LinesInvalid = "warehouse.booking.lines_invalid";

    /// <summary>Zeilennummern ab 1 und eindeutig.</summary>
    public const string LineNumberInvalid = "warehouse.booking.line_number_invalid";

    /// <summary>Eine Zeile mit Auftrag, aber der Auftrag ist nicht angeschlossen (P-L1).</summary>
    public const string OrderUnavailable = "warehouse.booking.order_unavailable";

    /// <summary>Auslagern auf Auftrag braucht die Auftragsposition (R-L28).</summary>
    public const string PositionRequired = "warehouse.booking.position_required";

    /// <summary>Die Auftragsposition gibt es nicht.</summary>
    public const string PositionUnknown = "warehouse.booking.position_unknown";

    /// <summary>Die Auftragsposition ist gelöscht oder verrechnet (ab Status 35, R-L28, F-L04).</summary>
    public const string PositionClosed = "warehouse.booking.position_closed";

    /// <summary>Auftrag oder Etappe der Zeile passen nicht zur Position.</summary>
    public const string PositionMismatch = "warehouse.booking.position_mismatch";

    /// <summary>Die Etappe der Rücknahme gibt es nicht.</summary>
    public const string TaskUnknown = "warehouse.booking.task_unknown";

    /// <summary>Der Auftrag des Arbeitsschritts ist gelöscht (wie im Dialog «Artikel einlagern»).</summary>
    public const string OrderDeleted = ProposeReturnLinesHandler.OrderDeletedRule;

    /// <summary>Ersatzartikel einer anderen Art als die Position (R-L30).</summary>
    public const string SubstituteKindMismatch = "warehouse.booking.substitute_kind_mismatch";

    /// <summary>Das Mietkonto lehnt die Zeile ab; die ganze Buchung unterbleibt (Gesamtplan 3.3, G-W02).</summary>
    public const string RentRejected = "warehouse.booking.rent_rejected";

    /// <summary>Eine offene Nachmeldung ohne meldbaren Bezug (Abgleich).</summary>
    public const string NotReportable = "warehouse.booking.not_reportable";

    /// <summary>
    /// Valuta ausserhalb von <see cref="BookingLimits.MaxValueDateDaysBack"/> Tagen zurück bis
    /// <see cref="BookingLimits.MaxValueDateDaysAhead"/> Tagen voraus (Maske und Scanner; die Inventur bucht mit dem
    /// Datum der Inventur, R-L44).
    /// </summary>
    public const string ValueDateOutOfRange = "warehouse.booking.value_date_out_of_range";
}

/// <summary>Grenzen der Lagerbuchungen.</summary>
public static class BookingLimits
{
    /// <summary>Höchstens so viele Zeilen je Buchung (Gesamtplan, Vertrag K-6: 200 Ids je Aufruf an den Auftrag).</summary>
    public const int MaxLines = 200;

    /// <summary>Höchstens so viele Ids je Aufruf eines anderen Moduls (Vertrag K-6).</summary>
    public const int MaxIdsPerCall = 200;

    /// <summary>Höchstens so viele offene Nachmeldungen je Abgleich.</summary>
    public const int MaxSyncTake = 500;

    /// <summary>
    /// Höchstens so viele zusätzliche Aufrufe je Abgleich, um eine scheiternde Meldung zu isolieren (Teilen eines
    /// Aufrufs zu 200 findet eine Meldung mit etwa 16 Aufrufen); was danach offen bleibt, holt der nächste Lauf.
    /// </summary>
    public const int MaxIsolationCalls = 64;

    /// <summary>Höchstens so viele Gründe gescheiterter Versuche nennt der Stand der Warteschlange (die häufigsten).</summary>
    public const int MaxSyncReasons = 20;

    /// <summary>Die Valuta liegt höchstens so viele Tage vor heute (Plausibilität; Tippfehler im Jahr).</summary>
    public const int MaxValueDateDaysBack = 366;

    /// <summary>Die Valuta liegt höchstens so viele Tage nach heute.</summary>
    public const int MaxValueDateDaysAhead = 31;

    /// <summary>Höchstens so viele Zeilen je Seite der Etappenauswahl.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Sprache der Artikelbezeichnungen in den Vorschlägen.</summary>
    public const string Language = "de";
}

/// <summary>Stand der Speicherung einer Bewegung im Kontext des Lagers (Ablauf 3.3, Schritt c).</summary>
public enum MovementSaveState
{
    /// <summary>Neu, noch nicht gespeichert.</summary>
    Pending = 1,

    /// <summary>Gespeichert (eine verschachtelte Speicherung hat sie mitgenommen).</summary>
    Saved = 2,

    /// <summary>Verworfen: Eine gescheiterte Speicherung hat den Kontext geleert.</summary>
    Discarded = 3,
}

/// <summary>
/// Blick der Buchung auf die Klammer des Lagers (Umsetzung in der Infrastruktur, eine Klasse je Anfrage).
/// Die Nachmeldung an den Auftrag läuft über <c>ISender</c> und speichert alle Kontexte mit (Vertrag 1.2,
/// S-2); danach muss die Buchung wissen, ob ihre Bewegungen gespeichert oder mit einem Konflikt verworfen
/// sind.
/// </summary>
public interface IStockBookingSession
{
    /// <summary>Stand der Bewegung im Kontext.</summary>
    MovementSaveState StateOf(StockMovement movement);

    /// <summary>
    /// Verwirft alle noch nicht gespeicherten Änderungen des Lagerkontexts (Muster
    /// <c>IOrderWarehouseStore.DiscardUnsavedChanges</c>): neue Objekte werden gelöst, geänderte erhalten
    /// ihre Werte zurück. Gerufen, wenn das Mietkonto eine Zeile ablehnt.
    /// </summary>
    /// <returns>Anzahl verworfener Objekte.</returns>
    int DiscardUnsavedChanges();
}

/// <summary>Schreibweisen der Lagerbuchungen.</summary>
public static class BookingFormat
{
    private const int OrderBlockSize = 100_000;

    /// <summary>Auftragsnummer wie im Original («150-00123»); leer ohne Nummer.</summary>
    public static string OrderNumber(int orderNumber) =>
        orderNumber <= 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"{orderNumber / OrderBlockSize}-{orderNumber % OrderBlockSize:D5}");

    /// <summary>Spalte «Bestellung»: «Auftragsnummer-M‹Etappe›» (R-L27), z. B. «150-00123-M2».</summary>
    public static string OrderTask(int orderNumber, int taskNumber) =>
        orderNumber <= 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"{OrderNumber(orderNumber)}-M{taskNumber}");
}
