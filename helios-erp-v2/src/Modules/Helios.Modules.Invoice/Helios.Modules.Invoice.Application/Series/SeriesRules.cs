using System.Globalization;
using System.Security.Cryptography;
using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Application.Series;

/// <summary>Eine Mietperiode, die auf einer nicht gelöschten Rechnung steht: Mietkonto-Position und Zeitraum (R-86).</summary>
public readonly record struct BilledRentPeriod(Guid RentAccountLineId, DateOnly DateFrom, DateOnly DateTo);

/// <summary>
/// Reine Regeln der Serienfakturierung (Entwurf «Rechnung» 4.15): Periodenende aus dem Quartal,
/// Schlüssel der Zeilen, Zustände. Ohne Zugriff auf Daten, darum für sich getestet.
/// </summary>
public static class SeriesRules
{
    /// <summary>Typgruppe der Versandart des Auftrags (Spalte «Versand», Original <c>udf_COMM_TypeMasterName(1217, …)</c>).</summary>
    public const int DeliveryTypeGroupKey = 1217;

    /// <summary>Höchstzahl der Rechnungen eines Aufrufs (je Auftrag des Dossiers eine).</summary>
    public const int MaxInvoicesPerCall = 500;

    /// <summary>Höchstzahl der Positionen einer Rechnung in einem Aufruf.</summary>
    public const int MaxLinesPerInvoice = 2000;

    /// <summary>Zustand der Zeile des Laufs (wie <c>InvoiceSeriesItemState</c> der Domäne).</summary>
    public static class ItemState
    {
        public const int Proposed = 0;
        public const int Saved = 1;
        public const int Finalized = 2;
        public const int Failed = 3;
    }

    /// <summary>Zustand des Laufs (wie <c>InvoiceSeriesRunState</c> der Domäne).</summary>
    public static class RunState
    {
        public const int Open = 0;
        public const int Finalized = 1;
    }

    /// <summary>
    /// Letzter Tag des Quartals (R-80): Das Feld «Quartal» des Dialogs «Neue Serie erstellen» setzt
    /// das Periodenende. <paramref name="quarter"/> 1 bis 4.
    /// </summary>
    public static DateOnly QuarterEnd(int year, int quarter)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quarter, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quarter, 4);
        var month = quarter * 3;
        return new DateOnly(year, month, DateTime.DaysInMonth(year, month));
    }

    /// <summary>Quartal (1 bis 4) eines Datums.</summary>
    public static int QuarterOf(DateOnly date) => ((date.Month - 1) / 3) + 1;

    /// <summary>
    /// Schlüssel einer Mietposition des Vorschlags: Mietkonto-Position und Zeitraum. Derselbe offene
    /// Zeitraum trägt in jedem Vorschlag denselben Schlüssel; daran erkennt das Speichern, welche
    /// Eingabe der Maske zu welcher Zeile gehört.
    /// </summary>
    public static string RentLineKey(Guid rentAccountLineId, DateOnly dateFrom, DateOnly dateTo) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"r:{rentAccountLineId:N}:{dateFrom:yyyyMMdd}:{dateTo:yyyyMMdd}");

    /// <summary>Schlüssel einer gespeicherten Zeile.</summary>
    public static string StoredLineKey(Guid lineId) => string.Create(CultureInfo.InvariantCulture, $"l:{lineId:N}");

    /// <summary>Der Schlüssel gehört zu einer vorgeschlagenen Mietposition (nicht zu einer Position von Hand).</summary>
    public static bool IsRentLineKey(string? key) => key is not null && key.StartsWith("r:", StringComparison.Ordinal);

    /// <summary>Schlüssel einer vorgeschlagenen Gebühr des Auftrags: die Auftragsposition (in jedem Vorschlag derselbe).</summary>
    public static string FeeLineKey(Guid orderPositionId) => string.Create(CultureInfo.InvariantCulture, $"f:{orderPositionId:N}");

    /// <summary>Der Schlüssel gehört zu einer vorgeschlagenen Gebühr des Auftrags.</summary>
    public static bool IsFeeLineKey(string? key) => key is not null && key.StartsWith("f:", StringComparison.Ordinal);

    /// <summary>Der Schlüssel gehört zu einer Zeile, die der Vorschlag selbst bildet (Miete oder Gebühr), nicht zu einer Position von Hand.</summary>
    public static bool IsProposedLineKey(string? key) => IsRentLineKey(key) || IsFeeLineKey(key);

    /// <summary>
    /// R-82: Die Menge einer Mietposition ist mindestens die Mindestmenge des Artikels (Original
    /// <c>usp_INVOv3_InitNewInvoiceSeries.sql:756</c>). Die Periode für das Mietkonto trägt im Vorschlag
    /// die tatsächliche Menge. Mit den Eingaben der Maske (die Oberfläche sendet jede Zeile) übernimmt sie
    /// beim Speichern die Menge der Position, also mindestens die Mindestmenge, wie im Original
    /// (<c>usp_INVO_SaveInvoice.sql:1005-1011</c>).
    /// </summary>
    public static decimal RentQuantity(decimal quantity, decimal minQuantity) => Math.Max(quantity, minQuantity);

    /// <summary>
    /// Zahlteil der Serienrechnung ohne Eingabe der Maske: der der Vorrechnung (Original
    /// <c>usp_INVOv3_InitNewInvoiceSeries.sql:598-600</c>). «Ohne» bleibt ohne; ESR gibt es nicht mehr
    /// und wird QR (D-Inv-03). Ohne Vorrechnung gilt QR wie bei jeder neuen Rechnung (R-08); das
    /// Original setzte dann «ohne», weil <c>ISNULL(…, 0)</c> die Vorgabe 1 überschrieb.
    /// </summary>
    public static PaymentSlipKind SlipFromPrevious(PaymentSlipKind? previous) =>
        previous == PaymentSlipKind.None ? PaymentSlipKind.None : PaymentSlipKind.Qr;

    /// <summary>Zahlteil aus der Eingabe der Maske: 0 = ohne Zahlteil, jeder andere Wert = QR.</summary>
    public static PaymentSlipKind SlipFromInput(int value) =>
        value == (int)PaymentSlipKind.None ? PaymentSlipKind.None : PaymentSlipKind.Qr;

    /// <summary>
    /// Anzahl Teile des Sammeldrucks: Ein Teil fasst höchstens <paramref name="partSize"/> Rechnungen
    /// (die Grenze eines Sammeldrucks); ohne Rechnung 0.
    /// </summary>
    public static int PrintPartCount(int invoiceCount, int partSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(partSize, 1);
        return invoiceCount <= 0 ? 0 : ((invoiceCount - 1) / partSize) + 1;
    }

    /// <summary>
    /// Stand des Sammeldrucks (Befund serie/B6): Fingerabdruck aus Ausgabe, Reihenfolge und allen
    /// Rechnungen in der Reihenfolge des Drucks. Die Teile eines grossen Laufs werden einzeln verlangt.
    /// Ändert sich die Auswahl dazwischen (bei «Nur Papier» nach einer Sammelmail, durch weitere
    /// abgeschlossene Rechnungen oder einen neuen Kundennamen), verschieben sich die Grenzen der Teile;
    /// am Stand erkennen Server und Oberfläche das, statt Rechnungen zu überspringen oder doppelt zu drucken.
    /// </summary>
    public static string PrintStamp(SeriesPrintKind kind, SeriesPrintSort sort, IEnumerable<Guid> orderedInvoiceIds)
    {
        ArgumentNullException.ThrowIfNull(orderedInvoiceIds);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        ReadOnlySpan<byte> head = [(byte)kind, (byte)sort];
        hash.AppendData(head);
        Span<byte> buffer = stackalloc byte[16];
        foreach (var id in orderedInvoiceIds)
        {
            id.TryWriteBytes(buffer);
            hash.AppendData(buffer);
        }

        return Convert.ToHexString(hash.GetHashAndReset(), 0, 12);
    }

    /// <summary>
    /// R-86: Eine offene Periode ist schon fakturiert, wenn eine Periode derselben Mietkonto-Position auf
    /// einer nicht gelöschten Rechnung steht und sich die Zeiträume überschneiden (beide Grenzen
    /// eingeschlossen). Eine überschneidende Periode wird nie ein zweites Mal vorgeschlagen; wie sie
    /// aufzuteilen wäre, entscheidet das Mietkonto.
    /// </summary>
    public static bool IsBilled(Guid rentAccountLineId, DateOnly dateFrom, DateOnly dateTo, IReadOnlyCollection<BilledRentPeriod> billed)
    {
        ArgumentNullException.ThrowIfNull(billed);
        foreach (var entry in billed)
        {
            if (entry.RentAccountLineId == rentAccountLineId && entry.DateFrom <= dateTo && dateFrom <= entry.DateTo)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Meldung auf die Länge der Zeile des Laufs gekürzt (höchstens <paramref name="maxLength"/> Zeichen).</summary>
    public static string Shorten(string? message, int maxLength)
    {
        var text = (message ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : string.Concat(text.AsSpan(0, Math.Max(0, maxLength - 1)), "…");
    }

    /// <summary>
    /// Reihenfolge des Sammeldrucks (Entwurf 5.9): nach Rechnungsnummer oder nach Kunde, bei gleichem
    /// Kunden nach Nummer.
    /// </summary>
    public static IReadOnlyList<T> SortForPrint<T>(
        IEnumerable<T> invoices,
        SeriesPrintSort sort,
        Func<T, long?> number,
        Func<T, string> customerName)
    {
        ArgumentNullException.ThrowIfNull(invoices);
        ArgumentNullException.ThrowIfNull(number);
        ArgumentNullException.ThrowIfNull(customerName);
        return sort == SeriesPrintSort.Customer
            ? [.. invoices.OrderBy(customerName, StringComparer.CurrentCultureIgnoreCase).ThenBy(invoice => number(invoice) ?? long.MaxValue)]
            : [.. invoices.OrderBy(invoice => number(invoice) ?? long.MaxValue)];
    }
}
