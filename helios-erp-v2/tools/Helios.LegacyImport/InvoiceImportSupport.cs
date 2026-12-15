using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;

// Die Tests der Übernahme der Rechnung (tests/Helios.Modules.Invoice.Tests/Import) prüfen Umsetzung
// und Ablauf ohne Datenbank und brauchen dafür die internen Teile des Werkzeugs.
[assembly: InternalsVisibleTo("Helios.Modules.Invoice.Tests")]

namespace Helios.LegacyImport;

// Gemeinsame Teile der Übernahme der Rechnung (Paket R8; Entwurf Rechnung, Abschnitt 7): die
// Schalter, die reinen Umsetzungen der Altwerte und das Lesen der Positionen neben den Rechnungen.
// Bericht, Befunde, Audit-Angaben und der Rahmen der Befehle kommen aus OrderImportSupport.cs. Die
// Befehle stehen in InvoiceImport.cs (Rechnungen mit Positionen, Perioden und MwSt.-Summen) und
// InvoiceNumberCounterImport.cs (Zähler der Rechnungsnummern).

/// <summary>
/// Schalter der Übernahme der Rechnungen (Befehl «invoices»; Register C-067): Stichjahr, Konten des
/// Akontos und «alles neu aufbauen».
/// </summary>
/// <param name="FromYear">
/// <c>--from-year</c>: Rechnungen mit einem Rechnungsdatum (ersatzweise Erstelldatum) vor diesem Jahr
/// bleiben im Altsystem; Vorgabe <see cref="DefaultFromYear"/>.
/// </param>
/// <param name="Rebuild">
/// <c>--rebuild</c>: Bereits übernommene, im neuen System unberührte Rechnungen werden in jedem Fall neu
/// aufgebaut (z. B. nachdem Aufträge oder Dossiers nachträglich übernommen wurden). Ohne den
/// Schalter nur, wenn das Altsystem die Rechnung seither gespeichert hat oder ein Verweis des Kopfs
/// neu zuordenbar ist.
/// </param>
/// <param name="AdvanceAccountNumbers">
/// <c>--advance-accounts</c>: Kontonummern des Akontos, mit Komma getrennt (R-50; dieselben Nummern
/// wie die Einstellung <c>Helios:Invoice:AdvanceAccountNumbers</c>). Ohne Angabe gilt keine Position
/// als Akonto.
/// </param>
public sealed record InvoiceImportOptions(int FromYear, bool Rebuild, IReadOnlyCollection<string> AdvanceAccountNumbers)
{
    public const int DefaultFromYear = 2020;

    public const string FromYearOption = "--from-year";

    public const string RebuildOption = "--rebuild";

    public const string AdvanceAccountsOption = "--advance-accounts";

    /// <summary>Schalter der Detailausgabe zu den Perioden ohne Position (Fehler E; <see cref="OrphanDetailsPath"/>).</summary>
    public const string OrphanDetailsOption = "--orphan-details";

    /// <summary>
    /// <c>--orphan-details &lt;datei.csv&gt;</c>: je Periode ohne Position im Altsystem (Fehler E) eine Zeile mit Ergebnis,
    /// Zeile und Grund (<see cref="InvoiceLegacyOrphanPeriods.DetailsText"/>); der Bericht nennt höchstens
    /// <see cref="OrderFindings.MaxIdsPerIssue"/> Schlüssel je Befund. Ohne Angabe keine Datei.
    /// </summary>
    public string? OrphanDetailsPath { get; init; }

    public const int MinimumYear = 1900;

    public const int MaximumYear = 9999;

    /// <summary>Ab 2020, ohne Neuaufbau, ohne Akontokonten.</summary>
    public static InvoiceImportOptions Default { get; } = new(DefaultFromYear, false, []);

    /// <summary>Das Jahr liegt im Stichjahr oder danach.</summary>
    public bool Includes(int year) => year >= FromYear;

    /// <summary>Die Kontonummer ist ein Akontokonto (R-50).</summary>
    public bool IsAdvanceAccount(string? accountNumber)
    {
        var wanted = (accountNumber ?? string.Empty).Trim();
        return wanted.Length > 0 && AdvanceAccountNumbers.Contains(wanted, StringComparer.Ordinal);
    }

    /// <summary>Liest die Schalter aus der Befehlszeile. Andere Angaben werden übergangen.</summary>
    /// <exception cref="ArgumentException">Ein Schalter ohne gültigen Wert.</exception>
    public static InvoiceImportOptions Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var fromYear = DefaultFromYear;
        if (ValueOf(arguments, FromYearOption, out var yearText))
        {
            if (!int.TryParse(yearText, NumberStyles.None, CultureInfo.InvariantCulture, out fromYear)
                || fromYear is < MinimumYear or > MaximumYear)
            {
                throw new ArgumentException($"{FromYearOption} erwartet ein vierstelliges Jahr, z. B. «{FromYearOption} 2020».", nameof(arguments));
            }
        }

        IReadOnlyCollection<string> accounts = [];
        if (ValueOf(arguments, AdvanceAccountsOption, out var accountText))
        {
            accounts = (accountText ?? string.Empty)
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (accounts.Count == 0)
            {
                throw new ArgumentException($"{AdvanceAccountsOption} erwartet Kontonummern, mit Komma getrennt.", nameof(arguments));
            }
        }

        string? details = null;
        if (ValueOf(arguments, OrphanDetailsOption, out var detailsText))
        {
            details = string.IsNullOrWhiteSpace(detailsText)
                ? throw new ArgumentException($"{OrphanDetailsOption} erwartet einen Dateinamen, z. B. «{OrphanDetailsOption} fehler-e.csv».", nameof(arguments))
                : detailsText.Trim();
        }

        return new InvoiceImportOptions(fromYear, arguments.Contains(RebuildOption, StringComparer.Ordinal), accounts)
        {
            OrphanDetailsPath = details,
        };
    }

    /// <summary>Der Wert nach dem letzten Vorkommen des Schalters; <c>false</c>, wenn der Schalter fehlt.</summary>
    private static bool ValueOf(IReadOnlyList<string> arguments, string option, out string? value)
    {
        value = null;
        var found = false;
        for (var position = 0; position < arguments.Count; position++)
        {
            if (string.Equals(arguments[position], option, StringComparison.Ordinal))
            {
                found = true;
                value = position + 1 < arguments.Count && !arguments[position + 1].StartsWith("--", StringComparison.Ordinal)
                    ? arguments[position + 1]
                    : null;
            }
        }

        return found;
    }
}

/// <summary>Die Zahlungsreferenz einer Rechnung des Altsystems nach der Umsetzung.</summary>
/// <param name="Reference">Die Stellen zwischen «&gt;» und «+», ohne Leerzeichen; leer ohne Referenz.</param>
/// <param name="Type"><see cref="PaymentReferenceType.Qrr"/> bei 27 Ziffern und Zahlschein «QR», sonst ohne.</param>
/// <param name="IsLost">Die Codierzeile trug etwas, das keine Referenz ergab (zu lang oder ohne Ziffern).</param>
public readonly record struct InvoiceLegacyReference(string Reference, PaymentReferenceType Type, bool IsLost);

/// <summary>Was die Neuberechnung einer übernommenen Rechnung gegenüber den gespeicherten Beträgen ergibt.</summary>
/// <param name="GrossDiffers">Gesamtbetrag weicht um mehr als die Toleranz ab.</param>
/// <param name="VatDiffers">MwSt. weicht um mehr als die Toleranz ab.</param>
/// <param name="NetDiffers">Netto weicht um mehr als die Toleranz ab.</param>
/// <param name="DiscountDiffers">Rabatt weicht um mehr als die Toleranz ab.</param>
public readonly record struct InvoiceRecalculationDifference(bool GrossDiffers, bool VatDiffers, bool NetDiffers, bool DiscountDiffers)
{
    public bool Any => GrossDiffers || VatDiffers || NetDiffers || DiscountDiffers;
}

/// <summary>
/// Reine Umsetzungen der Altwerte der Rechnung (Entwurf Rechnung 7.4). Ohne Datenbank und ohne
/// Bericht, damit sie sich einzeln prüfen lassen. Beträge werden nie gerechnet, nur übernommen.
/// </summary>
public static class InvoiceLegacyValues
{
    /// <summary>Ab dieser Abweichung nennt der Bericht eine Rechnung (Entwurf 7.2, 7.6).</summary>
    public const decimal Tolerance = 0.05m;

    /// <summary>Schlüssel des Zählers der Rechnungsnummern in <c>xst_AutoId</c> (Register C-019).</summary>
    public const string CounterKey = "INVOICE_NO";

    /// <summary>Grösster Betrag, den eine Prozent-Spalte (<c>decimal(5,2)</c>) fasst.</summary>
    public const decimal PercentColumnMax = 999.99m;

    private const string CDataStart = "<![CDATA[";

    private const string CDataEnd = "]]>";

    /// <summary>
    /// Jahr einer Rechnung für das Stichjahr: das Jahr des Rechnungsdatums; ohne Rechnungsdatum (leer,
    /// 01.01.1900) das Jahr des Erstelldatums; ohne beides <c>null</c>.
    /// </summary>
    public static int? Year(DateTime? invoiceDate, DateTime? createdAt) =>
        OrderLegacyValues.Date(invoiceDate)?.Year ?? OrderLegacyValues.Date(createdAt)?.Year;

    /// <summary>Rechnungsnummer; 0 und negativ ergeben <c>null</c>.</summary>
    public static long? Number(int legacyNumber) => legacyNumber > 0 ? legacyNumber : null;

    /// <summary>
    /// Status: 35, 40 und 45 bleiben; jeder andere Wert (auch leer) wird mit Nummer 45, ohne Nummer 35
    /// und ist als unbekannt zu zählen.
    /// </summary>
    public static (int Status, bool IsKnown) Status(int? legacyStatus, bool hasNumber) => legacyStatus switch
    {
        InvoiceStatus.Draft => (InvoiceStatus.Draft, true),
        InvoiceStatus.LegacyClosed => (InvoiceStatus.LegacyClosed, true),
        InvoiceStatus.Final => (InvoiceStatus.Final, true),
        _ => (hasNumber ? InvoiceStatus.Final : InvoiceStatus.Draft, false),
    };

    /// <summary>Rechnungsart: 1 → Rechnung, sonst Gutschrift.</summary>
    public static InvoiceKind Kind(int legacyPaymentType) =>
        legacyPaymentType == 1 ? InvoiceKind.Invoice : InvoiceKind.CreditNote;

    /// <summary>Art des Zahlteils: 0 ohne, 1 ESR (nur Altdaten), 2 QR; jeder andere Wert «ohne» und unbekannt.</summary>
    public static (PaymentSlipKind Kind, bool IsKnown) PaymentSlip(int legacyValue) => legacyValue switch
    {
        0 => (PaymentSlipKind.None, true),
        1 => (PaymentSlipKind.LegacyEsr, true),
        2 => (PaymentSlipKind.Qr, true),
        _ => (PaymentSlipKind.None, false),
    };

    /// <summary>Kurs: leer, 0 und negativ ergeben 1; sonst unverändert (das Altsystem führt vier Stellen).</summary>
    public static (decimal Rate, bool WasReplaced) ExchangeRate(decimal? legacyRate) =>
        legacyRate is { } rate && rate > 0m ? (rate, false) : (1m, true);

    /// <summary>
    /// Rundung: Das Altsystem führt «gerechnet − gerundet», der Nachbau den Betrag, der zum
    /// Gesamtbetrag führt (R-36): umgekehrtes Vorzeichen.
    /// </summary>
    public static decimal RoundingDifference(decimal legacyValue) => -legacyValue;

    /// <summary>
    /// Zahlungsreferenz aus der Codierzeile (<c>usp_INVO_SaveInvoice.sql:1120-1128</c>): die Stellen
    /// zwischen «&gt;» und «+»; ohne die beiden Zeichen die ganze Zeile. Leerzeichen entfallen. Ergibt
    /// das mehr als 27 Zeichen oder etwas anderes als Ziffern und Buchstaben, bleibt die Referenz leer
    /// und gilt als verloren. Art <see cref="PaymentReferenceType.Qrr"/> bei genau 27 Ziffern und
    /// Zahlschein «QR» (<paramref name="legacyPaymentSlip"/> = 2), sonst ohne.
    /// </summary>
    public static InvoiceLegacyReference PaymentReference(string? codingLine, int legacyPaymentSlip)
    {
        var line = (codingLine ?? string.Empty).Trim();
        if (line.Length == 0)
        {
            return new InvoiceLegacyReference(string.Empty, PaymentReferenceType.None, false);
        }

        var start = line.IndexOf('>', StringComparison.Ordinal);
        var end = line.IndexOf('+', StringComparison.Ordinal);
        var raw = start >= 0 && end > start ? line[(start + 1)..end] : line;
        var reference = string.Concat(raw.Where(character => !char.IsWhiteSpace(character)));
        if (reference.Length == 0
            || reference.Length > InvoiceValues.PaymentReferenceMaxLength
            || !reference.All(char.IsAsciiLetterOrDigit))
        {
            return new InvoiceLegacyReference(string.Empty, PaymentReferenceType.None, true);
        }

        var isQrr = legacyPaymentSlip == 2
            && reference.Length == InvoiceValues.PaymentReferenceMaxLength
            && reference.All(char.IsAsciiDigit);
        return new InvoiceLegacyReference(reference, isQrr ? PaymentReferenceType.Qrr : PaymentReferenceType.None, false);
    }

    /// <summary>Entfernt die CDATA-Hülle, in der das Altsystem Texte vereinzelt ablegt.</summary>
    public static string StripCData(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.StartsWith(CDataStart, StringComparison.Ordinal))
        {
            text = text[CDataStart.Length..];
            if (text.EndsWith(CDataEnd, StringComparison.Ordinal))
            {
                text = text[..^CDataEnd.Length];
            }
        }

        return text;
    }

    /// <summary>
    /// Prozentsatz, wie gespeichert, auf zwei Stellen; ausserhalb dessen, was die Spalte fasst
    /// (±999.99), begrenzt. Ein Wert ausserhalb 0 bis 100 bleibt erhalten und ist zu zählen.
    /// </summary>
    public static (decimal Value, bool IsOutOfRange) Percent(decimal legacyValue)
    {
        var rounded = Math.Round(legacyValue, InvoiceValues.PercentScale, MidpointRounding.AwayFromZero);
        var limited = Math.Clamp(rounded, -PercentColumnMax, PercentColumnMax);
        return (limited, limited is < 0m or > 100m);
    }

    /// <summary>Herkunft der Position: Auftragsposition, wenn sie eine trägt; Mietkonto, wenn Perioden bestehen; sonst von Hand.</summary>
    public static InvoiceLineOrigin Origin(bool hasOrderPosition, bool hasPeriods) =>
        hasOrderPosition ? InvoiceLineOrigin.OrderPosition
        : hasPeriods ? InvoiceLineOrigin.RentAccount
        : InvoiceLineOrigin.Manual;

    /// <summary>Miete «mit Rücklieferungen»: <c>strReturnDeliveries = '*'</c>.</summary>
    public static bool HasReturns(string? legacyValue) =>
        string.Equals((legacyValue ?? string.Empty).Trim(), "*", StringComparison.Ordinal);

    /// <summary>
    /// Stichtag einer Position: das Datum der Rückmeldung, wenn es nicht leer (01.01.1900) ist; sonst
    /// leer (der Druck nimmt dann wie das Original das Valutadatum).
    /// </summary>
    public static DateOnly? ServiceDate(DateTime? reportDate) => OrderLegacyValues.Date(reportDate);

    /// <summary>
    /// Die MwSt.-Summen einer Rechnung aus ihren Zeilen, wie gespeichert (Entwurf 7.4): je Code und Satz
    /// Basis = Σ (Netto − Rabatte 1 bis 4) und MwSt. = Σ MwSt. der Zeilen, in beiden Währungen. In der
    /// Reihenfolge des ersten Vorkommens. Es wird nur summiert, kein Satz angewendet.
    /// </summary>
    public static IReadOnlyList<InvoiceVatGroup> VatTotals(IEnumerable<InvoiceLegacyLineData> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var order = new List<(Guid? Code, decimal? Rate)>();
        var sums = new Dictionary<(Guid? Code, decimal? Rate), (decimal Base, decimal Vat, decimal BaseForeign, decimal VatForeign)>();
        foreach (var line in lines)
        {
            var key = (line.Line.VatCodeId, line.Line.VatRatePercent);
            if (!sums.TryGetValue(key, out var sum))
            {
                order.Add(key);
            }

            sums[key] = (
                sum.Base + line.Home.Net - line.Home.Discount,
                sum.Vat + line.VatAmount,
                sum.BaseForeign + line.Foreign.Net - line.Foreign.Discount,
                sum.VatForeign + line.VatAmountForeign);
        }

        return order
            .Select(key => new InvoiceVatGroup(key.Code, key.Rate, sums[key].Base, sums[key].Vat, sums[key].BaseForeign, sums[key].VatForeign))
            .ToList();
    }

    /// <summary>
    /// Prüfung 7.6: Die Summe der Zeilen-Gesamtbeträge minus Rundung (Vorzeichen des Altsystems)
    /// entspricht nicht dem Gesamtbetrag des Kopfs (Abweichung über <see cref="Tolerance"/>).
    /// </summary>
    public static bool HeadDiffersFromLines(decimal headGross, decimal lineGrossSum, decimal legacyRounding) =>
        Math.Abs(lineGrossSum - legacyRounding - headGross) > Tolerance;

    /// <summary>
    /// Vergleicht die gespeicherten Kopfbeträge mit einer Neuberechnung. Nur für den Bericht: Die
    /// gespeicherten Beträge bleiben in jedem Fall, wie sie sind.
    /// </summary>
    public static InvoiceRecalculationDifference Compare(
        decimal storedNet,
        decimal storedDiscount,
        decimal storedVat,
        decimal storedGross,
        InvoiceAmountsResult recalculated)
    {
        ArgumentNullException.ThrowIfNull(recalculated);
        return new InvoiceRecalculationDifference(
            Math.Abs(recalculated.GrossAmount - storedGross) > Tolerance,
            Math.Abs(recalculated.VatAmount - storedVat) > Tolerance,
            Math.Abs(recalculated.NetAmount - storedNet) > Tolerance,
            Math.Abs(recalculated.DiscountAmount - storedDiscount) > Tolerance);
    }

    /// <summary>
    /// Neuer Stand des Zählers der Rechnungsnummern (Entwurf 7.3): das Grösste aus dem Zähler des
    /// Altsystems, der höchsten Rechnungsnummer des Exports und dem heutigen Stand im neuen System.
    /// </summary>
    public static long CounterValue(long? legacyCounter, long highestLegacyNumber, long currentValue) =>
        Math.Max(Math.Max(legacyCounter ?? 0L, highestLegacyNumber), Math.Max(currentValue, 0L));
}

/// <summary>Woher ein Datum einer übernommenen Periode stammt (Bericht Mietperioden 08.12.2026, Fehler A).</summary>
public enum InvoiceLegacyDateSource
{
    /// <summary>Die Periode selbst (<c>tblInvoiceItemPeriod</c>).</summary>
    Period,

    /// <summary>Die Position (<c>tblInvoiceDetail.dtmDateFrom</c> bzw. <c>dtmDateTo</c>).</summary>
    Line,

    /// <summary>Das Periodenende der Rechnung (<c>tblInvoice.dtmPeriodEndDate</c>, Stichtag des Laufs).</summary>
    InvoicePeriodEnd,

    /// <summary>Das Rechnungsdatum, ersatzweise das Erstelldatum (Rechnung ohne Periodenende).</summary>
    InvoiceDate,

    /// <summary>Der Tag nach dem spätesten «bis» der früheren Perioden derselben Mietkonto-Position.</summary>
    PreviousPeriod,

    /// <summary>Der Tag nach «bis», zurückgerechnet um die Periodenzahl in halben Monaten (aufgerundet).</summary>
    PeriodCount,
}

/// <summary>Woher die Periodenzahl einer übernommenen Periode stammt (F-23).</summary>
public enum InvoiceLegacyPeriodCountSource
{
    /// <summary>Die gespeicherte Zahl; sie ist zugleich der Faktor der Position.</summary>
    Stored,

    /// <summary>Der Faktor der Position; seine Rundung ergibt die gespeicherte Zahl.</summary>
    LineFactor,

    /// <summary>Die gespeicherte Zahl; sie ist nicht der gerundete Faktor der Position (Befund).</summary>
    Mismatch,
}

/// <summary>«von» und «bis» einer übernommenen Periode mit ihrer Herkunft.</summary>
/// <param name="DateFrom">«von».</param>
/// <param name="DateTo">«bis».</param>
/// <param name="FromSource">Herkunft von «von».</param>
/// <param name="ToSource">Herkunft von «bis».</param>
public readonly record struct InvoiceLegacyPeriodDates(
    DateOnly DateFrom,
    DateOnly DateTo,
    InvoiceLegacyDateSource FromSource,
    InvoiceLegacyDateSource ToSource)
{
    /// <summary>Die Periode hat im Altsystem kein «von».</summary>
    public bool IsFromMissing => FromSource != InvoiceLegacyDateSource.Period;

    /// <summary>Die Periode hat im Altsystem kein «bis».</summary>
    public bool IsToMissing => ToSource != InvoiceLegacyDateSource.Period;
}

/// <summary>Eine Periode mit Mietkonto-Position für <see cref="InvoiceLegacyPeriods.DraftOverlaps"/>.</summary>
/// <param name="PeriodId"><c>intInvoiceItemPeriodID</c>.</param>
/// <param name="InvoiceId"><c>intInvoiceID</c> der Rechnung.</param>
/// <param name="RentAccountLineId"><c>intRentAccountDID</c>.</param>
/// <param name="DateFrom">«von», wie die Übernahme es setzt (<see cref="InvoiceLegacyPeriods.Dates"/>).</param>
/// <param name="DateTo">«bis», wie die Übernahme es setzt.</param>
/// <param name="IsDraft">Periode eines übernommenen Entwurfs; sonst einer verbuchten Rechnung.</param>
public readonly record struct InvoiceLegacyRentSpan(int PeriodId, int InvoiceId, int RentAccountLineId, DateOnly DateFrom, DateOnly DateTo, bool IsDraft);

/// <summary>
/// Reine Regeln für die Perioden der Mietpositionen (<c>tblInvoiceItemPeriod</c>; Bericht Mietperioden
/// 08.12.2026, Fehler A, C und D). Das Altsystem schreibt beim Speichern einer Rechnung Datum von, Datum
/// bis, Periodenzahl und Menge der Position in jede ihrer Perioden
/// (<c>usp_INVO_SaveInvoice.sql:1003-1009</c>, <c>usp_INVOv3_SaveInvoiceSeries.sql:952-958</c>):
/// Eine Periode ohne Datum stammt also von einer Position ohne Datum, und die Periodenzahl ist der
/// Faktor der Position, gerundet auf die Spalte <c>intPeriod decimal(10,0)</c>.
/// </summary>
public static class InvoiceLegacyPeriods
{
    /// <summary>Höchstens so viele Monate leitet <see cref="Dates"/> aus der Periodenzahl ab (100 Jahre).</summary>
    public const int MaxDerivedMonths = 1200;

    /// <summary>Erster Tag des zweiten Halbmonats (C-078: Halbmonate 1.–15. und 16.–Monatsende).</summary>
    public const int HalfMonthStart = 16;

    /// <summary>
    /// Endet die Periode eines übernommenen Entwurfs mehr als so viele Monate nach dem Periodenende der
    /// Rechnung, nennt der Bericht sie (Fehler C: ein Entwurf hält seine Perioden gegen eine zweite Rechnung).
    /// </summary>
    public const int DraftFarAheadMonths = 12;

    /// <summary>
    /// Periodenzahl (F-23): Das Altsystem legt den Faktor der Position (<c>decHRPeriod decimal(18,2)</c>)
    /// in <c>intPeriod decimal(10,0)</c> ab; SQL Server rundet dabei kaufmännisch (halbe weg von null),
    /// aus 0.5 wird 1, aus 0.25 wird 0. Ergibt die Rundung des Faktors die gespeicherte Zahl, gilt der
    /// Faktor (die Zahl vor der Rundung). Sonst bleibt die gespeicherte Zahl: Dann hat ein anderer Weg
    /// die Periode geschrieben oder die Position wurde danach geändert; der Befehl meldet sie.
    /// </summary>
    /// <param name="storedPeriod"><c>tblInvoiceItemPeriod.intPeriod</c>.</param>
    /// <param name="lineFactor"><c>tblInvoiceDetail.decHRPeriod</c> der Position der Periode.</param>
    public static (decimal Period, InvoiceLegacyPeriodCountSource Source) Count(decimal storedPeriod, decimal lineFactor)
    {
        if (lineFactor == storedPeriod)
        {
            return (storedPeriod, InvoiceLegacyPeriodCountSource.Stored);
        }

        return Math.Round(lineFactor, 0, MidpointRounding.AwayFromZero) == storedPeriod
            ? (lineFactor, InvoiceLegacyPeriodCountSource.LineFactor)
            : (storedPeriod, InvoiceLegacyPeriodCountSource.Mismatch);
    }

    /// <summary>
    /// «von» und «bis» einer Periode (Fehler A). Bisher setzte die Übernahme bei fehlendem Datum still den
    /// Stichtag als «von» = «bis»; «fakturiert bis» und der Prüflauf sahen dann eine Periode von einem Tag.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>
    /// «bis»: das der Periode, sonst das der Position, sonst das Periodenende der Rechnung (Stichtag des
    /// Laufs), sonst das Rechnungsdatum. Dieselbe Reihenfolge wie der Export von «fakturiert bis» am
    /// Mietkonto (<c>COALESCE(IIP.dtmDateTo, ID.dtmDateTo, I.dtmPeriodEndDate)</c>), damit Rechnung und
    /// Mietkonto dasselbe Ende sehen.
    /// </item>
    /// <item>
    /// «von»: das der Periode, sonst das der Position, wenn es nicht nach «bis» liegt. Sonst abgeleitet als
    /// das Spätere aus (a) dem Tag nach dem spätesten «bis» der früheren Perioden derselben
    /// Mietkonto-Position – so bestimmt das Altsystem den Beginn einer neuen Periode
    /// (<c>usp_INVOv3_InitInvoiceMakeRentItem.sql:284</c>) – und (b) dem Tag nach «bis», zurückgerechnet
    /// um die Periodenzahl. (a) verhindert, dass die Periode eine bereits verrechnete überdeckt; (b) begrenzt sie auf die Länge, die das Altsystem verrechnet hat, damit eine
    /// Lücke davor nicht als verrechnet gilt. Ohne Periodenzahl (0 oder kleiner) gilt «von» = «bis».
    /// </item>
    /// <item>
    /// Zurückgerechnet wird in halben Monaten (C-078: Halbmonat 0.5, angebrochen zählt ganz, also auf
    /// 0.5 aufgerundet): die ganzen Monate mit <see cref="DateOnly.AddMonths"/> (vom 01.04. ein Monat
    /// zurück der 01.03., vom 16.04. der 16.03.), ein übriger halber Monat bis zum Beginn des Halbmonats
    /// (1. oder 16.), in dem der Vortag liegt. Aus «bis» 31.03. und 0.5 wird «von» 16.03., aus 1.5 der
    /// 16.02.; aus «bis» 19.04. und 1.5 der 16.03. (16.03.–19.04. berührt drei Halbmonate).
    /// </item>
    /// <item>
    /// Liegt ein ersetztes «bis» vor dem «von» der Periode, gilt «bis» = «von» (sonst wäre die Periode leer).
    /// </item>
    /// </list>
    /// </remarks>
    /// <param name="periodFrom">«von» der Periode; leer, wenn das Altsystem keines nennt.</param>
    /// <param name="periodTo">«bis» der Periode.</param>
    /// <param name="lineFrom">«von» der Position.</param>
    /// <param name="lineTo">«bis» der Position.</param>
    /// <param name="invoicePeriodEnd">Periodenende der Rechnung; leer, wenn das Altsystem keines nennt.</param>
    /// <param name="invoiceDate">Rechnungsdatum (ersatzweise Erstelldatum) der Rechnung.</param>
    /// <param name="period">Periodenzahl nach <see cref="Count"/>.</param>
    /// <param name="latestBefore">Das späteste «bis» der übrigen Perioden derselben Mietkonto-Position vor dem genannten Tag.</param>
    public static InvoiceLegacyPeriodDates Dates(
        DateOnly? periodFrom,
        DateOnly? periodTo,
        DateOnly? lineFrom,
        DateOnly? lineTo,
        DateOnly? invoicePeriodEnd,
        DateOnly invoiceDate,
        decimal period,
        Func<DateOnly, DateOnly?> latestBefore)
    {
        ArgumentNullException.ThrowIfNull(latestBefore);
        var (to, toSource) = periodTo is { } ownTo ? (ownTo, InvoiceLegacyDateSource.Period)
            : lineTo is { } positionTo ? (positionTo, InvoiceLegacyDateSource.Line)
            : invoicePeriodEnd is { } end ? (end, InvoiceLegacyDateSource.InvoicePeriodEnd)
            : (invoiceDate, InvoiceLegacyDateSource.InvoiceDate);

        if (periodFrom is { } ownFrom)
        {
            return new InvoiceLegacyPeriodDates(ownFrom, toSource != InvoiceLegacyDateSource.Period && to < ownFrom ? ownFrom : to, InvoiceLegacyDateSource.Period, toSource);
        }

        if (lineFrom is { } positionFrom && positionFrom <= to)
        {
            return new InvoiceLegacyPeriodDates(positionFrom, to, InvoiceLegacyDateSource.Line, toSource);
        }

        var byCount = FromCount(to, period);
        return latestBefore(to) is { } previous && previous < to && previous.AddDays(1) >= byCount
            ? new InvoiceLegacyPeriodDates(previous.AddDays(1), to, InvoiceLegacyDateSource.PreviousPeriod, toSource)
            : new InvoiceLegacyPeriodDates(byCount, to, InvoiceLegacyDateSource.PeriodCount, toSource);
    }

    /// <summary>
    /// Der Tag nach <paramref name="to"/>, zurückgerechnet um die Periodenzahl in halben Monaten
    /// (aufgerundet; Regel in <see cref="Dates"/>). Am Rand des Kalenders bleibt <paramref name="to"/>.
    /// </summary>
    private static DateOnly FromCount(DateOnly to, decimal period)
    {
        if (period <= 0m || to == DateOnly.MaxValue)
        {
            return to;
        }

        var halves = (int)Math.Ceiling(Math.Min(period, MaxDerivedMonths) * 2m);
        var months = halves / 2;
        var start = to.AddDays(1);
        if (start.Year * 12 + start.Month - months <= 12)
        {
            return to;
        }

        var from = start.AddMonths(-months);
        if (halves % 2 == 0)
        {
            return from;
        }

        if (from == DateOnly.MinValue)
        {
            return to;
        }

        var dayBefore = from.AddDays(-1);
        return new DateOnly(dayBefore.Year, dayBefore.Month, dayBefore.Day >= HalfMonthStart ? HalfMonthStart : 1);
    }

    /// <summary>
    /// Perioden übernommener Entwürfe, die sich mit einer anderen Periode derselben Mietkonto-Position
    /// überschneiden (Bericht Mietperioden 08.12.2026, Fehler C; Tage einschliesslich, wie die Sperre
    /// <c>InvoiceLinks.EnsureRentPeriodsFreeAsync</c>). Verglichen wird nur mit Perioden anderer Rechnungen:
    /// <list type="bullet">
    /// <item>
    /// mit einer verbuchten: Die Sperre lässt übernommene verbuchte Rechnungen weg, ihre Zeit trägt
    /// «fakturiert bis» am Mietkonto. Wird der Entwurf in Helios abgeschlossen, ist die Periode doppelt
    /// verrechnet; keine Prüfung des Nachbaus bemerkt es.
    /// </item>
    /// <item>
    /// mit einem anderen übernommenen Entwurf: Speichern lehnt die zweite ab, «Abschliessen» ohne
    /// vorheriges Speichern prüft die Perioden nicht (Nachprüfung RU, offen 1).
    /// </item>
    /// </list>
    /// </summary>
    /// <param name="spans">Die Perioden mit Mietkonto-Position: übernommene Entwürfe und verbuchte Rechnungen.</param>
    /// <returns>Die Schlüssel der Entwurfsperioden je Fall, aufsteigend; eine Periode kann in beiden stehen.</returns>
    public static (IReadOnlyList<int> WithBooked, IReadOnlyList<int> WithDraft) DraftOverlaps(IEnumerable<InvoiceLegacyRentSpan> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);
        var withBooked = new SortedSet<int>();
        var withDraft = new SortedSet<int>();
        foreach (var group in spans.GroupBy(span => span.RentAccountLineId))
        {
            var list = group.ToList();
            foreach (var draft in list.Where(span => span.IsDraft))
            {
                foreach (var other in list)
                {
                    if (other.InvoiceId == draft.InvoiceId || other.DateFrom > draft.DateTo || draft.DateFrom > other.DateTo)
                    {
                        continue;
                    }

                    (other.IsDraft ? withDraft : withBooked).Add(draft.PeriodId);
                }
            }
        }

        return ([.. withBooked], [.. withDraft]);
    }
}

/// <summary>Ergebnis der Zuordnung einer Periode ohne Position im Altsystem (Bericht Mietperioden, Fehler E).</summary>
public enum InvoiceLegacyOrphanOutcome
{
    /// <summary>Der Zeile <see cref="InvoiceLegacyOrphanMatch.LineId"/> derselben Rechnung zugeordnet.</summary>
    Assigned,

    /// <summary>Keine nicht gelöschte Zeile der Rechnung mit demselben Artikel (und, falls die Periode einen trägt, demselben Auftrag).</summary>
    NoLine,

    /// <summary>
    /// Mehrere solche Zeilen, nicht genau eine trägt Zeitraum und Menge der Periode, und die Zeilen, die beides tragen,
    /// lassen sich nicht nach Regel 6 paaren bzw. trägt keine beides, und keine andere Periode derselben
    /// Mietkonto-Position kam nach Regel 6 an genau eine dieser Zeilen (<see cref="InvoiceLegacyOrphanPeriods"/>).
    /// </summary>
    Ambiguous,

    /// <summary>Die gefundene Zeile trägt schon eine eigene Periode derselben Mietkonto-Position; die verwaiste ist ihre Vorgängerin.</summary>
    Superseded,

    /// <summary>
    /// Mehrere verwaiste Perioden derselben Mietkonto-Position fielen auf dieselbe Zeile, und eine andere trägt als einzige
    /// Zeitraum und Menge der Zeile (mit ihren gleichen, <see cref="InvoiceLegacyOrphanPeriods.IsSame"/>); diese ist ihre
    /// Vorgängerin. Ebenso (Regel 6): Keine der Zeilen trägt ihren Zeitraum und ihre Menge, und eine andere derselben
    /// Mietkonto-Position kam gepaart an eine ihrer Zeilen.
    /// </summary>
    SupersededByOrphan,

    /// <summary>
    /// Mehrere verwaiste Perioden derselben Mietkonto-Position fielen auf dieselbe Zeile, keine oder mehr als eine Gruppe
    /// gleicher (<see cref="InvoiceLegacyOrphanPeriods.IsSame"/>) trägt Zeitraum und Menge der Zeile, und sie sind nicht alle gleich.
    /// </summary>
    AmbiguousRentLine,

    /// <summary>
    /// Doppel (Entscheid C-096 (4)): Eine gleiche, jüngere verwaiste Periode derselben Mietkonto-Position
    /// (<see cref="InvoiceLegacyOrphanPeriods.IsSame"/>) kam an die Zeile <see cref="InvoiceLegacyOrphanMatch.LineId"/>; deren
    /// Zeitraum trägt die Zeile damit schon.
    /// </summary>
    Duplicate,
}

/// <summary>Zuordnung einer Periode ohne Position im Altsystem.</summary>
/// <param name="PeriodId"><c>intInvoiceItemPeriodID</c>.</param>
/// <param name="Outcome">Ergebnis.</param>
/// <param name="LineId"><c>intInvoiceDID</c> der gefundenen Zeile; 0 ohne.</param>
public readonly record struct InvoiceLegacyOrphanMatch(int PeriodId, InvoiceLegacyOrphanOutcome Outcome, int LineId);

/// <summary>
/// Perioden, deren Position es im Altsystem nicht mehr gibt (Bericht Mietperioden 08.12.2026, Fehler E;
/// Export-Spalte <c>IsLineMissing</c>). Herkunft: Speichern einer bestehenden Rechnung gibt jeder Zeile einen neuen
/// Schlüssel, weil der alte schon besteht (<c>usp_INVO_SaveInvoice.sql:391-416</c>), löscht die alten Zeilen
/// (<c>:534</c>) und legt sie neu an. Perioden entstehen dabei nur aus <c>tblInvoiceItemPeriod_Tmp</c>, also nur,
/// wenn die Mietpositionen neu ermittelt wurden (<c>:964-998</c>). Die gespeicherten Perioden behalten den alten
/// Zeilenschlüssel und ihre Rechnung (<c>intInvoiceID</c>); das Altsystem zählt sie weiter für «fakturiert bis»
/// (<c>usp_INVOv3_InitInvoiceMakeRentItem.sql:264-284</c>, LEFT JOIN auf die Zeile).
/// </summary>
/// <remarks>
/// Regeln von <see cref="Match"/>, je Periode und nur innerhalb ihrer Rechnung:
/// <list type="number">
/// <item>
/// Kandidaten sind die nicht gelöschten Zeilen mit demselben Artikel (<c>intItemID</c>) und, wenn die Periode
/// einen Auftrag trägt, demselben Auftrag. Keine: nicht zugeordnet.
/// </item>
/// <item>Genau ein Kandidat: diese Zeile.</item>
/// <item>
/// Mehrere: nur die Zeile, die als einzige genau den Zeitraum («von» und «bis», beide datiert) und die Menge der
/// Periode trägt (<see cref="Fits"/>). Begründung: Bei jedem Speichern schreibt das Altsystem Datum von, Datum bis
/// und Menge der Zeile in ihre Perioden (<c>usp_INVO_SaveInvoice.sql:1003-1009</c>). Die verwaiste Periode trägt
/// also die Werte ihrer alten Zeile beim letzten Speichern, und die neu angelegte Nachfolgerin einer unveränderten
/// Zeile trägt dieselben. Der Zeitraum allein genügt nicht (mehrere Mietpositionen desselben Artikels können
/// denselben Zeitraum mit anderer Menge haben), die Menge allein auch nicht (eine geänderte Zeile träfe zufällig
/// eine andere). Die Periodenzahl zählt nicht mit, weil Pauschalen den Faktor der Zeile von Hand ändern (C-091).
/// Trägt keine oder mehr als eine Zeile beides: mehrdeutig, nicht übernommen, ausser Regel 6 paart sie.
/// </item>
/// <item>
/// Trägt die gefundene Zeile schon eine eigene Periode derselben Mietkonto-Position (<c>intRentAccountDID</c>),
/// wurden die Mietpositionen beim letzten Speichern neu ermittelt: Die verwaiste ist die überholte Vorgängerin (die
/// neue beginnt nach ihr, <c>usp_INVOv3_InitInvoiceMakeRentItem.sql:284</c>), ihre Zeit verrechnet die Zeile nicht
/// mehr. Sie wird nicht übernommen; sonst zählte der Prüflauf die Mietposition an der Zeile doppelt, und eine
/// Gutschrift schriebe sie doppelt ab.
/// </item>
/// <item>
/// Fallen zwei oder mehr verwaiste Perioden derselben Mietkonto-Position auf dieselbe Zeile, kommt nur eine an die
/// Zeile: die, die als einzige Zeitraum und Menge der Zeile trägt (<see cref="Fits"/>); die übrigen sind ihre überholten
/// Vorgängerinnen (<see cref="InvoiceLegacyOrphanOutcome.SupersededByOrphan"/>). Begründung: Eine Zeile trägt je
/// Mietkonto-Position nur einen Zeitraum, weil das Altsystem beim Speichern den Zeitraum der Zeile in jede ihrer Perioden
/// schreibt (<c>usp_INVO_SaveInvoice.sql:1003-1009</c>). Mehrere verwaiste derselben Position entstehen, wenn die Miete
/// zwischen zwei Speicherungen neu ermittelt wurde: Die neue Periode beginnt nach der alten, weil diese weiter als
/// verrechnet zählt (<c>usp_INVOv3_InitInvoiceMakeRentItem.sql:264-284</c>), und die Zeile verrechnet nur die neue. Die
/// neue trägt die Werte der Zeile beim letzten Speichern, die alten nicht; auch wenn sie sich nicht überschneiden, käme
/// sonst Zeit an die Zeile, die sie nie verrechnet hat (doppelt im Prüflauf und in der Abschrift einer Gutschrift,
/// fälschlich frei nach einem Storno, C-092).
/// <para>
/// Gleiche Perioden (<see cref="IsSame"/>: Auftrag, Artikel, Periodenzahl, Menge, «von» und «bis») zählen dabei als eine
/// (Entscheid C-096 (4)): Es sind Abschriften derselben Periode aus mehreren Speicherungen (im Export mit derselben
/// Erfassung); welche an die Zeile kommt, ändert an Menge, Zeitraum und Betrag nichts. An die Zeile kommt die jüngste
/// (grösster Schlüssel; das Altsystem vergibt sie aufsteigend, <c>usp_SYST_GetNextID.sql</c>), die übrigen gleichen sind
/// ihre Doppel (<see cref="InvoiceLegacyOrphanOutcome.Duplicate"/>). Nur im Abschluss-Kennzeichen dürfen gleiche sich
/// unterscheiden: Das Speichern setzt es auf 1, sobald die Mietposition ganz zurück ist
/// (<c>usp_INVO_SaveInvoice.sql:1013-1018</c>), die jüngste trägt also den letzten Stand. Sind alle gleich und trägt keine
/// Zeitraum und Menge der Zeile (die Zeile wurde danach von Hand geändert), kommt die jüngste ebenso an die Zeile wie eine
/// einzelne nach Regel 2.
/// </para>
/// <para>
/// Trägt keine oder mehr als eine Gruppe gleicher Zeitraum und Menge der Zeile und sind nicht alle gleich, ist nicht
/// sicher, welche gilt: keine wird übernommen (<see cref="InvoiceLegacyOrphanOutcome.AmbiguousRentLine"/>). Perioden ohne
/// Mietkonto-Position zählen für Sperre und «fakturiert bis» nicht und kommen ohne diese Prüfung an die Zeile.
/// </para>
/// </item>
/// <item>
/// Tragen mehrere Zeilen Zeitraum und Menge der Periode (Regel 3) und sind sie gleichwertig (<see cref="IsSameLine"/>,
/// auch dieselbe Auftragsposition und Etappe; keine trägt eine eigene Periode), ändert die Wahl der Zeile an Menge,
/// Zeitraum, Betrag und Herkunft nichts (Entscheid C-096 (4)). Die verwaisten Perioden, die genau diese Zeilen treffen,
/// bilden je Mietkonto-Position eine Einheit, wenn sie gleich sind (<see cref="IsSame"/>; sonst bleiben alle
/// mehrdeutig), ohne Mietkonto-Position jede für sich. Gibt es höchstens so viele Einheiten wie Zeilen, kommt der Reihe
/// nach je Einheit eine Zeile dran (Einheiten nach dem Schlüssel ihrer jüngsten, Zeilen nach ihrem Schlüssel, je
/// aufsteigend): die jüngste der Einheit an die Zeile, die übrigen sind ihre Doppel
/// (<see cref="InvoiceLegacyOrphanOutcome.Duplicate"/>). So trägt jede Zeile je Mietkonto-Position höchstens einen
/// Zeitraum (Regel 5), und es kommt nur Zeit an eine Zeile, die sie mit Zeitraum und Menge verrechnet. Mit mehr Einheiten
/// als Zeilen ist nicht bekannt, welche Mietkonto-Positionen eine Zeile zusammen verrechnete: mehrdeutig. Die
/// Auftragsposition der Mietkonto-Position steht nicht im Export der Perioden; Zeilen verschiedener Auftragspositionen
/// oder Etappen gelten darum nie als gleichwertig. Eine verwaiste Periode derselben Mietkonto-Position, auf die keine ihrer
/// Zeilen passt, ist wie nach Regel 5 die überholte Vorgängerin der gepaarten
/// (<see cref="InvoiceLegacyOrphanOutcome.SupersededByOrphan"/>), wenn die Position an genau eine Zeile kam und diese
/// unter ihren Kandidaten ist.
/// </item>
/// </list>
/// Die Zuordnung hängt nur am Export, nicht an früheren Läufen, am Stichjahr oder an der Reihenfolge der Eingabe: Jeder
/// Lauf ergibt dieselbe.
/// </remarks>
public static class InvoiceLegacyOrphanPeriods
{
    /// <summary>Die Periode zeigt auf keine Position, die es im Altsystem gibt (<c>intInvoiceDID</c> leer oder <c>IsLineMissing</c>).</summary>
    public static bool IsOrphan(LegacyInvoiceLinePeriodRow period)
    {
        ArgumentNullException.ThrowIfNull(period);
        return period.LineId <= 0 || period.IsLineMissing;
    }

    /// <summary>Ordnet die verwaisten Perioden einer Rechnung ihren Zeilen zu (Regeln in der Beschreibung der Klasse).</summary>
    /// <param name="lines">Die Zeilen der Rechnung; gelöschte zählen nicht.</param>
    /// <param name="orphans">Die verwaisten, nicht gelöschten Perioden der Rechnung.</param>
    /// <param name="linkedPeriods">Die eigenen (nicht verwaisten) Perioden einer Zeile nach <c>intInvoiceDID</c>.</param>
    /// <returns>Je Periode ein Ergebnis, nach <c>intInvoiceItemPeriodID</c> aufsteigend.</returns>
    public static IReadOnlyList<InvoiceLegacyOrphanMatch> Match(
        IReadOnlyList<LegacyInvoiceLineRow> lines,
        IReadOnlyList<LegacyInvoiceLinePeriodRow> orphans,
        Func<int, IReadOnlyList<LegacyInvoiceLinePeriodRow>> linkedPeriods)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(orphans);
        ArgumentNullException.ThrowIfNull(linkedPeriods);
        var active = lines.Where(line => !line.IsDeleted).ToList();
        var byId = new Dictionary<int, LegacyInvoiceLinePeriodRow>();
        var results = new SortedDictionary<int, InvoiceLegacyOrphanMatch>();
        var tied = new List<(LegacyInvoiceLinePeriodRow Orphan, List<LegacyInvoiceLineRow> Lines)>();
        var unfit = new List<(LegacyInvoiceLinePeriodRow Orphan, List<LegacyInvoiceLineRow> Candidates)>();
        foreach (var orphan in orphans.OrderBy(period => period.Id))
        {
            byId[orphan.Id] = orphan;
            var (match, candidates, fitting) = MatchOne(active, orphan, linkedPeriods);
            results[orphan.Id] = match;
            if (match.Outcome == InvoiceLegacyOrphanOutcome.Ambiguous)
            {
                if (fitting.Count > 1)
                {
                    tied.Add((orphan, fitting));
                }
                else if (fitting.Count == 0)
                {
                    unfit.Add((orphan, candidates));
                }
            }
        }

        // Regel 6 und die Vorgängerinnen der gepaarten Mietkonto-Positionen, auf die keine Zeile passt.
        var paired = PairSameLines(tied, linkedPeriods, results);
        foreach (var (orphan, candidates) in unfit)
        {
            if (orphan.RentAccountLineId > 0
                && paired.TryGetValue(orphan.RentAccountLineId, out var pairedLine)
                && pairedLine > 0
                && candidates.Exists(line => line.Id == pairedLine))
            {
                results[orphan.Id] = new InvoiceLegacyOrphanMatch(orphan.Id, InvoiceLegacyOrphanOutcome.SupersededByOrphan, pairedLine);
            }
        }

        // Je Zeile und Mietkonto-Position höchstens eine (Regel 5): die jüngste der gleichen, die als einzige Zeitraum und
        // Menge der Zeile tragen, oder die jüngste, wenn alle gleich sind.
        var groups = results.Values
            .Where(match => match.Outcome == InvoiceLegacyOrphanOutcome.Assigned && byId[match.PeriodId].RentAccountLineId > 0)
            .GroupBy(match => (match.LineId, byId[match.PeriodId].RentAccountLineId))
            .Select(group => group.Select(match => byId[match.PeriodId]).ToList())
            .Where(group => group.Count > 1)
            .ToList();
        foreach (var group in groups)
        {
            var lineId = results[group[0].Id].LineId;
            var line = active.First(candidate => candidate.Id == lineId);
            var copies = SameGroups(group);
            var fitting = copies.Where(copy => Fits(line, copy[0])).ToList();
            var kept = fitting.Count == 1 ? fitting[0]
                : fitting.Count == 0 && copies.Count == 1 ? copies[0]
                : null;
            foreach (var period in group)
            {
                var outcome = kept is null ? InvoiceLegacyOrphanOutcome.AmbiguousRentLine
                    : !kept.Exists(copy => copy.Id == period.Id) ? InvoiceLegacyOrphanOutcome.SupersededByOrphan
                    : period.Id == kept[^1].Id ? InvoiceLegacyOrphanOutcome.Assigned
                    : InvoiceLegacyOrphanOutcome.Duplicate;
                results[period.Id] = new InvoiceLegacyOrphanMatch(period.Id, outcome, lineId);
            }
        }

        return [.. results.Values];
    }

    /// <summary>
    /// Die Periode ist überholt oder ein Doppel: Die Zeile verrechnet ihre Zeit nicht
    /// (<see cref="InvoiceLegacyOrphanOutcome.Superseded"/>, <see cref="InvoiceLegacyOrphanOutcome.SupersededByOrphan"/>) oder
    /// trägt sie schon mit der gleichen, die an die Zeile kam (<see cref="InvoiceLegacyOrphanOutcome.Duplicate"/>). Sie zählt
    /// weder in der Prüfung auf Überschneidungen noch als nicht gesperrt; die übrigen nicht zugeordneten können ihre Zeit
    /// verrechnen.
    /// </summary>
    public static bool IsSuperseded(InvoiceLegacyOrphanOutcome outcome) =>
        outcome is InvoiceLegacyOrphanOutcome.Superseded or InvoiceLegacyOrphanOutcome.SupersededByOrphan or InvoiceLegacyOrphanOutcome.Duplicate;

    /// <summary>
    /// Die beiden Perioden sind gleich, Abschriften derselben Periode (Regel 5 und 6, Entscheid C-096 (4)): dieselbe
    /// Mietkonto-Position, derselbe Auftrag und Artikel, dieselbe Periodenzahl und Menge, «von» und «bis» als Datum gleich
    /// (beide leer zählt als gleich). Das Abschluss-Kennzeichen zählt nicht; es kommt von der jüngsten.
    /// </summary>
    public static bool IsSame(LegacyInvoiceLinePeriodRow first, LegacyInvoiceLinePeriodRow second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return first.RentAccountLineId == second.RentAccountLineId
            && first.OrderId == second.OrderId
            && first.ItemId == second.ItemId
            && first.Period == second.Period
            && first.Quantity == second.Quantity
            && OrderLegacyValues.Date(first.DateFrom) == OrderLegacyValues.Date(second.DateFrom)
            && OrderLegacyValues.Date(first.DateTo) == OrderLegacyValues.Date(second.DateTo);
    }

    /// <summary>
    /// Die beiden Zeilen sind gleichwertig (Regel 6, Entscheid C-096 (4)): derselbe Artikel und Auftrag, dieselbe
    /// Auftragsposition (<c>intOrderDID</c>), Rückmeldung, Etappe und Etappennummer, «von» und «bis» als Datum gleich,
    /// dieselbe Menge, derselbe Faktor, Preis und Rabatt, derselbe Netto- und Bruttobetrag und dieselbe Angabe
    /// «Abschlussrechnung». Welche eine Periode trägt, ändert an Menge, Zeitraum, Betrag und Herkunft nichts. Zeilen
    /// verschiedener Auftragspositionen oder Etappen verrechnen verschiedene Mietkonto-Positionen; welche zu welcher gehört,
    /// sagt der Export der Perioden nicht, darum sind sie nie gleichwertig.
    /// </summary>
    public static bool IsSameLine(LegacyInvoiceLineRow first, LegacyInvoiceLineRow second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return first.ItemId == second.ItemId
            && first.OrderId == second.OrderId
            && first.OrderPositionId == second.OrderPositionId
            && first.ReportId == second.ReportId
            && first.TaskId == second.TaskId
            && first.DocumentNumber == second.DocumentNumber
            && OrderLegacyValues.Date(first.DateFrom) == OrderLegacyValues.Date(second.DateFrom)
            && OrderLegacyValues.Date(first.DateTo) == OrderLegacyValues.Date(second.DateTo)
            && first.Quantity == second.Quantity
            && first.Factor == second.Factor
            && first.UnitPrice == second.UnitPrice
            && first.DiscountPercent == second.DiscountPercent
            && first.NetAmount == second.NetAmount
            && first.GrossAmount == second.GrossAmount
            && first.IsFinalInvoice == second.IsFinalInvoice;
    }

    /// <summary>
    /// Die Zeile trägt genau den Zeitraum («von» und «bis», beide datiert) und die Menge der Periode, wie das
    /// Altsystem sie beim Speichern aus der Zeile in die Periode schreibt (<c>usp_INVO_SaveInvoice.sql:1003-1009</c>).
    /// </summary>
    public static bool Fits(LegacyInvoiceLineRow line, LegacyInvoiceLinePeriodRow period)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(period);
        return OrderLegacyValues.Date(period.DateFrom) is { } from
            && OrderLegacyValues.Date(period.DateTo) is { } to
            && OrderLegacyValues.Date(line.DateFrom) == from
            && OrderLegacyValues.Date(line.DateTo) == to
            && line.Quantity == period.Quantity;
    }

    /// <summary>Grund im Bericht für eine nicht zugeordnete Periode.</summary>
    public static string Reason(InvoiceLegacyOrphanOutcome outcome) => outcome switch
    {
        InvoiceLegacyOrphanOutcome.NoLine => "keine Zeile der Rechnung mit demselben Artikel (und Auftrag)",
        InvoiceLegacyOrphanOutcome.Ambiguous =>
            "mehrdeutig, mehrere Zeilen der Rechnung mit demselben Artikel (und Auftrag), keine mit ihrem Zeitraum und ihrer Menge oder mehrere, die sich nicht paaren lassen (nicht gleichwertig oder mehr Mietkonto-Positionen als Zeilen, Regel 6)",
        InvoiceLegacyOrphanOutcome.Superseded =>
            "überholt, die Zeile trägt bereits eine eigene Periode derselben Mietkonto-Position (intRentAccountDID)",
        InvoiceLegacyOrphanOutcome.SupersededByOrphan =>
            "überholt, eine andere Periode ohne Position derselben Mietkonto-Position (intRentAccountDID) trägt Zeitraum und Menge der Zeile",
        InvoiceLegacyOrphanOutcome.AmbiguousRentLine =>
            "mehrdeutig, mehrere Perioden ohne Position derselben Mietkonto-Position fielen auf dieselbe Zeile, sie sind nicht alle gleich, und nicht genau eine Gruppe gleicher trägt deren Zeitraum und Menge",
        InvoiceLegacyOrphanOutcome.Duplicate =>
            "Doppel, eine gleiche jüngere Periode ohne Position derselben Mietkonto-Position (intRentAccountDID, gleicher Zeitraum, gleiche Menge und Periodenzahl) kam an die Zeile",
        _ => "zugeordnet",
    };

    /// <summary>Kopf der Detailausgabe (<c>--orphan-details</c>; <see cref="DetailsText"/>).</summary>
    public const string DetailsHeader = "period_legacy_id;invoice_legacy_id;rent_account_line_legacy_id;item_legacy_id;invoice_state;result;line_legacy_id;reason";

    /// <summary>
    /// Die Detailausgabe: je Periode ohne Position eine Zeile, nach Schlüssel aufsteigend. Nur Schlüssel, Zustand und
    /// Ergebnis, keine Namen und keine Beträge; Trennzeichen «;», UTF-8 ohne BOM, Zeilenende LF.
    /// </summary>
    public static string DetailsText(IEnumerable<InvoiceLegacyOrphanDetail> details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var text = new StringBuilder(DetailsHeader).Append('\n');
        foreach (var detail in details.OrderBy(entry => entry.PeriodId))
        {
            text.Append(CultureInfo.InvariantCulture, $"{detail.PeriodId};{detail.InvoiceId};{detail.RentAccountLineId};{detail.ItemId};")
                .Append(detail.InvoiceState).Append(';')
                .Append(detail.Result).Append(';')
                .Append(detail.LineId > 0 ? detail.LineId.ToString(CultureInfo.InvariantCulture) : string.Empty).Append(';')
                .Append(detail.Reason.Replace(';', ',')).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Schreibt die Detailausgabe (<see cref="DetailsText"/>); legt den Ordner an.</summary>
    public static async Task WriteDetailsAsync(string path, IEnumerable<InvoiceLegacyOrphanDetail> details, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(path, DetailsText(details), new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Eine Zeile des Berichts mit jeder Zuordnung als Paar «Periode → Zeile», nach Periode aufsteigend; wie die
    /// übrigen Befunde höchstens <see cref="OrderFindings.MaxIdsPerIssue"/> Paare, danach die Anzahl der übrigen.
    /// </summary>
    public static string DescribeAssignments(string text, IEnumerable<(int PeriodId, int LineId)> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        var list = pairs.OrderBy(pair => pair.PeriodId).ToList();
        var shown = string.Join(
            ", ",
            list.Take(OrderFindings.MaxIdsPerIssue).Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.PeriodId} → {pair.LineId}")));
        var rest = list.Count > OrderFindings.MaxIdsPerIssue
            ? string.Create(CultureInfo.InvariantCulture, $" … und {list.Count - OrderFindings.MaxIdsPerIssue} weitere")
            : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{list.Count} × {text} (intInvoiceItemPeriodID → intInvoiceDID: {shown}{rest}).");
    }

    /// <summary>
    /// Regeln 1 bis 4 für eine Periode; dazu die Kandidaten (Regel 1) und, wenn es mehrere Kandidaten sind, die Zeilen, die
    /// ihren Zeitraum und ihre Menge tragen (Regel 3).
    /// </summary>
    private static (InvoiceLegacyOrphanMatch Match, List<LegacyInvoiceLineRow> Candidates, List<LegacyInvoiceLineRow> Fitting) MatchOne(
        List<LegacyInvoiceLineRow> lines,
        LegacyInvoiceLinePeriodRow orphan,
        Func<int, IReadOnlyList<LegacyInvoiceLinePeriodRow>> linkedPeriods)
    {
        var candidates = orphan.ItemId <= 0
            ? []
            : lines.Where(line => line.ItemId == orphan.ItemId && (orphan.OrderId <= 0 || line.OrderId == orphan.OrderId)).ToList();
        if (candidates.Count == 0)
        {
            return (new InvoiceLegacyOrphanMatch(orphan.Id, InvoiceLegacyOrphanOutcome.NoLine, 0), candidates, []);
        }

        var fitting = candidates.Count == 1 ? candidates : candidates.Where(line => Fits(line, orphan)).ToList();
        if (fitting.Count != 1)
        {
            return (new InvoiceLegacyOrphanMatch(orphan.Id, InvoiceLegacyOrphanOutcome.Ambiguous, 0), candidates, fitting);
        }

        var target = fitting[0];
        var isSuperseded = orphan.RentAccountLineId > 0
            && linkedPeriods(target.Id).Any(period => !period.IsDeleted && period.RentAccountLineId == orphan.RentAccountLineId);
        return (new InvoiceLegacyOrphanMatch(
            orphan.Id,
            isSuperseded ? InvoiceLegacyOrphanOutcome.Superseded : InvoiceLegacyOrphanOutcome.Assigned,
            target.Id), candidates, fitting);
    }

    /// <summary>
    /// Regel 6: Perioden, die mehrere gleichwertige Zeilen ohne eigene Perioden treffen (<see cref="IsSameLine"/>), je
    /// Mietkonto-Position als Einheit gleicher (<see cref="IsSame"/>) der Reihe nach einer Zeile zuordnen, wenn es höchstens
    /// so viele Einheiten wie Zeilen gibt; sonst bleiben sie mehrdeutig.
    /// </summary>
    /// <returns>
    /// Je gepaarte Mietkonto-Position (<c>intRentAccountDID</c>) die Zeile, an die sie kam; 0, wenn sie in mehreren
    /// Gruppen an verschiedene Zeilen kam.
    /// </returns>
    private static Dictionary<int, int> PairSameLines(
        List<(LegacyInvoiceLinePeriodRow Orphan, List<LegacyInvoiceLineRow> Lines)> tied,
        Func<int, IReadOnlyList<LegacyInvoiceLinePeriodRow>> linkedPeriods,
        SortedDictionary<int, InvoiceLegacyOrphanMatch> results)
    {
        var paired = new Dictionary<int, int>();
        var groups = tied.GroupBy(entry => string.Join(
            ',',
            entry.Lines.Select(line => line.Id).Order().Select(id => id.ToString(CultureInfo.InvariantCulture))));
        foreach (var group in groups)
        {
            var lines = group.First().Lines.OrderBy(line => line.Id).ToList();
            if (lines.Exists(line => !IsSameLine(lines[0], line))
                || lines.Exists(line => linkedPeriods(line.Id).Any(period => !period.IsDeleted)))
            {
                continue;
            }

            var orphans = group.Select(entry => entry.Orphan).OrderBy(period => period.Id).ToList();
            var units = orphans.Where(period => period.RentAccountLineId <= 0).Select(period => new List<LegacyInvoiceLinePeriodRow> { period }).ToList();
            var isSame = true;
            foreach (var rentLine in orphans.Where(period => period.RentAccountLineId > 0).GroupBy(period => period.RentAccountLineId))
            {
                var copies = SameGroups([.. rentLine]);
                isSame &= copies.Count == 1;
                units.Add(copies[0]);
            }

            if (!isSame || units.Count > lines.Count)
            {
                continue;
            }

            var index = 0;
            foreach (var unit in units.OrderBy(entry => entry[^1].Id))
            {
                var line = lines[index++];
                foreach (var period in unit)
                {
                    var outcome = period.Id == unit[^1].Id ? InvoiceLegacyOrphanOutcome.Assigned : InvoiceLegacyOrphanOutcome.Duplicate;
                    results[period.Id] = new InvoiceLegacyOrphanMatch(period.Id, outcome, line.Id);
                }

                var rentLineId = unit[0].RentAccountLineId;
                if (rentLineId > 0)
                {
                    paired[rentLineId] = paired.TryGetValue(rentLineId, out var earlier) && earlier != line.Id ? 0 : line.Id;
                }
            }
        }

        return paired;
    }

    /// <summary>Teilt Perioden in Gruppen gleicher (<see cref="IsSame"/>); jede nach Schlüssel aufsteigend, die jüngste zuletzt.</summary>
    private static List<List<LegacyInvoiceLinePeriodRow>> SameGroups(List<LegacyInvoiceLinePeriodRow> periods)
    {
        var groups = new List<List<LegacyInvoiceLinePeriodRow>>();
        foreach (var period in periods.OrderBy(period => period.Id))
        {
            var group = groups.Find(candidate => IsSame(candidate[0], period));
            if (group is null)
            {
                groups.Add([period]);
            }
            else
            {
                group.Add(period);
            }
        }

        return groups;
    }
}

/// <summary>Eine Zeile der Detailausgabe zu den Perioden ohne Position (<see cref="InvoiceLegacyOrphanPeriods.DetailsText"/>).</summary>
/// <param name="PeriodId"><c>intInvoiceItemPeriodID</c>.</param>
/// <param name="InvoiceId"><c>intInvoiceID</c>; 0 ohne.</param>
/// <param name="RentAccountLineId"><c>intRentAccountDID</c>; 0 ohne.</param>
/// <param name="ItemId"><c>intItemID</c>.</param>
/// <param name="InvoiceState">«Entwurf», «verbucht», «Gutschrift» oder leer, wenn die Rechnung nicht im Export steht.</param>
/// <param name="Result">«zugeordnet», «zugeordnet, unverändert» oder «nicht übernommen».</param>
/// <param name="LineId"><c>intInvoiceDID</c> der Zeile, an die sie kam bzw. käme; 0 ohne.</param>
/// <param name="Reason">Grund wie im Bericht.</param>
public sealed record InvoiceLegacyOrphanDetail(
    int PeriodId,
    int InvoiceId,
    int RentAccountLineId,
    int ItemId,
    string InvoiceState,
    string Result,
    int LineId,
    string Reason);

/// <summary>
/// Liest die Positionen (<c>tblInvoiceDetail.json</c>, sortiert nach Rechnung) neben den Rechnungen
/// mit: Zu jeder angefragten Rechnung (aufsteigend) liefert er ihre Positionen und davor die
/// Positionen kleinerer Schlüssel, die niemand angefragt hat (Rechnung fehlt im Export). So stehen
/// nie mehr Positionen im Speicher als die einer Rechnung.
/// </summary>
internal sealed class InvoiceLineReader : IAsyncDisposable
{
    /// <summary>Blockgrösse beim Lesen der Positionen nach der letzten Rechnung.</summary>
    public const int RestBlockSize = 5000;

    private readonly OfferJsonRows<LegacyInvoiceLineRow> _rows;
    private readonly HashSet<int> _ids = [];
    private LegacyInvoiceLineRow? _pending;
    private int _lastKey = int.MinValue;
    private bool _done;

    private InvoiceLineReader(OfferJsonRows<LegacyInvoiceLineRow> rows) => _rows = rows;

    /// <summary>Gelesene Zeilen.</summary>
    public int ReadRows => _rows.RowNumber;

    public static InvoiceLineReader Open(string path, CancellationToken cancellationToken) =>
        new(OfferJsonRows<LegacyInvoiceLineRow>.Open(path, LegacyInvoiceLineRow.Parse, cancellationToken));

    /// <summary>
    /// Die Positionen der Rechnung <paramref name="invoiceId"/> (in der Reihenfolge ihres Schlüssels)
    /// und die übergangenen Positionen mit kleinerem Schlüssel der Rechnung.
    /// </summary>
    /// <exception cref="InvalidDataException">Der Export ist nicht sortiert oder nennt einen Schlüssel doppelt.</exception>
    public async Task<(List<LegacyInvoiceLineRow> Lines, List<LegacyInvoiceLineRow> Orphans)> TakeAsync(int invoiceId)
    {
        var lines = new List<LegacyInvoiceLineRow>();
        var orphans = new List<LegacyInvoiceLineRow>();
        while (await PeekAsync() is { } row)
        {
            if (row.InvoiceId > invoiceId)
            {
                break;
            }

            (row.InvoiceId == invoiceId ? lines : orphans).Add(row);
            _pending = null;
        }

        return (lines, orphans);
    }

    /// <summary>Die übrigen Positionen nach der letzten Rechnung, in Blöcken.</summary>
    public async IAsyncEnumerable<List<LegacyInvoiceLineRow>> RestAsync(int blockSize)
    {
        var block = new List<LegacyInvoiceLineRow>(blockSize);
        while (await PeekAsync() is { } row)
        {
            block.Add(row);
            _pending = null;
            if (block.Count >= blockSize)
            {
                yield return block;
                block = new List<LegacyInvoiceLineRow>(blockSize);
            }
        }

        if (block.Count > 0)
        {
            yield return block;
        }
    }

    public ValueTask DisposeAsync() => _rows.DisposeAsync();

    private async ValueTask<LegacyInvoiceLineRow?> PeekAsync()
    {
        if (_pending is not null || _done)
        {
            return _pending;
        }

        _pending = await _rows.NextAsync();
        if (_pending is null)
        {
            _done = true;
            return null;
        }

        if (_pending.InvoiceId < _lastKey)
        {
            throw new InvalidDataException(
                $"Der Export '{_rows.FileName}' ist nicht nach intInvoiceID sortiert (Zeile {_rows.RowNumber}); die Abfrage unter exports/ sortiert ihn, bitte unverändert ausführen.");
        }

        if (!_ids.Add(_pending.Id))
        {
            throw new InvalidDataException(
                string.Create(CultureInfo.InvariantCulture, $"Der Export '{_rows.FileName}' enthält intInvoiceDID {_pending.Id} mehrfach."));
        }

        _lastKey = _pending.InvoiceId;
        return _pending;
    }
}

/// <summary>Hilfen zum Lesen kleiner Exporte der Rechnung.</summary>
internal static class InvoiceExports
{
    /// <summary>Die Perioden aller Mietpositionen nach Position (<c>intInvoiceDID</c>); die Tabelle ist klein (rund 76'000 Zeilen).</summary>
    public static async Task<List<LegacyInvoiceLinePeriodRow>> ReadPeriodsAsync(string path, CancellationToken cancellationToken)
    {
        var rows = await OrderRowReader.ReadAllAsync(path, LegacyInvoiceLinePeriodRow.Parse, cancellationToken);
        var duplicates = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        return duplicates.Count == 0
            ? rows
            : throw new InvalidDataException(
                $"Der Export '{Path.GetFileName(path)}' enthält intInvoiceItemPeriodID mehrfach: {OrderFindings.JoinIds(duplicates)}.");
    }

    /// <summary>Der Stand des Zählers <c>INVOICE_NO</c>; <c>null</c>, wenn der Export ihn nicht nennt.</summary>
    public static async Task<long?> ReadCounterAsync(string path, CancellationToken cancellationToken)
    {
        var rows = await OrderRowReader.ReadAllAsync(path, LegacyInvoiceCounterRow.Parse, cancellationToken);
        var counter = rows.FirstOrDefault(row => string.Equals(row.Key, InvoiceLegacyValues.CounterKey, StringComparison.OrdinalIgnoreCase));
        return counter?.Value;
    }
}
