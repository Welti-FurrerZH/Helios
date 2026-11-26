using System.Globalization;
using System.Runtime.CompilerServices;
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

        return new InvoiceImportOptions(fromYear, arguments.Contains(RebuildOption, StringComparer.Ordinal), accounts);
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
