using System.Globalization;
using System.Text;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

namespace Helios.LegacyImport;

/// <summary>
/// Detailausgabe des Prüflaufs (<c>rent-period-check --details &lt;datei.csv&gt;</c>): je verglichene Periode
/// eine Zeile, je Position des Mietkontos eine Zeile in <c>&lt;datei&gt;-lines.csv</c> und je Rechnungszeile eine
/// Zeile in <c>&lt;datei&gt;-invoice-lines.csv</c>. Enthält nur Schlüssel, Daten, Mengen und Preise, keine Namen.
/// Die Zeile je Position vergleicht die Summe aller alten Perioden mit der Regel des Nachbaus über den ganzen
/// Zeitraum vom ersten «von» bis zum letzten «bis»; so heben sich Teilzellen auf, die eine alte Periode mitten in
/// einer Zelle beendet und die nächste weiterführt.
/// </summary>
/// <remarks>
/// Rückwärtsverträglich: Die bisherigen Spalten bleiben in Reihenfolge und Bedeutung (bisheriger Vergleich je
/// Periode); neue Spalten stehen hinten (Bericht Mietperioden, Abschnitt 8; Nachprüfung). <c>gap_count</c> und
/// <c>gap_rebuilt</c> zählen die Lücken zwischen verbuchten Perioden; Zeit, die nur ein Entwurf bzw. eine Gutschrift
/// deckt, steht in <c>gap_draft_*</c> bzw. <c>gap_credit_*</c>. <c>rebuilt_checked</c> je Periode rechnet die
/// Mindestmenge je Periodenzeile (Serie); die Datei je Rechnungszeile rechnet ohne Serie nach der Einzelrechnung.
/// <c>end_reason</c>: 0 «bis», 1 Rückgabe in derselben Zelle, 2 Zellende beim Abschluss ohne Rückgabe, 3 nicht
/// verlängert, weil eine weitere Periode der Position folgt.
/// </remarks>
internal static class RentPeriodCheckDetails
{
    /// <summary>Kopf der Datei je Periode: bisherige Spalten, dann die neuen.</summary>
    public const string PeriodHeader =
        "period_legacy_id;invoice_id;is_final_invoice;line_legacy_id;grid;entered_on;date_from;date_to;legacy_quantity;legacy_period;legacy_value;rebuilt_value;difference;rebuilt_segments" +
        ";invoice_legacy_id;invoice_status;invoice_kind;is_series;invoice_date;invoice_line_legacy_id;line_quantity;line_factor;line_period_count" +
        ";date_missing;check_end;end_reason;min_quantity;rebuilt_checked;negative_balance;other_position;cause";

    /// <summary>Kopf der Datei je Position: bisherige Spalten, dann die neuen.</summary>
    public const string LineHeader =
        "line_legacy_id;grid;entered_on;item_group_type;is_warehouse_rent;is_closed;legacy_billed_through;periods;first_from;last_to;overlaps;gaps;legacy_sum;rebuilt_window;difference;rebuilt_segments;movements" +
        ";min_quantity;rebuilt_inside;gap_count;gap_rebuilt;movements_detail" +
        ";gap_next_to_undated;gap_draft_count;gap_draft_rebuilt;gap_credit_count;gap_credit_rebuilt";

    /// <summary>Kopf der Datei je Rechnungszeile (neu).</summary>
    public const string InvoiceLineHeader =
        "invoice_line_legacy_id;invoice_legacy_id;invoice_status;invoice_kind;is_series;invoice_date;grid;positions;position_legacy_ids;periods;line_period_count;complete" +
        ";line_quantity;line_factor;legacy_value;period_legacy_value;rebuilt_raw;rebuilt_end;rebuilt_checked;difference;raw_difference;cause;hidden" +
        ";unit_price;discount_percent;exchange_rate;chf_per_unit;chf_difference;chf_raw_difference" +
        ";total_amount";

    /// <summary>Schreibt die drei Dateien.</summary>
    public static async Task WriteAsync(string path, RentPeriodCheckEvaluation evaluation, RentPeriodCheckResult result, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(evaluation);
        ArgumentNullException.ThrowIfNull(result);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var encoding = new UTF8Encoding(false);
        await File.WriteAllTextAsync(path, PeriodsText(evaluation, result), encoding, cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(LinesPath(path), LinesText(evaluation, result), encoding, cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(InvoiceLinesPath(path), InvoiceLinesText(evaluation, result), encoding, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Pfad der Datei je Position.</summary>
    public static string LinesPath(string path) => Sibling(path, "-lines");

    /// <summary>Pfad der Datei je Rechnungszeile.</summary>
    public static string InvoiceLinesPath(string path) => Sibling(path, "-invoice-lines");

    /// <summary>Inhalt der Datei je Periode.</summary>
    internal static string PeriodsText(RentPeriodCheckEvaluation evaluation, RentPeriodCheckResult result)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        ArgumentNullException.ThrowIfNull(result);
        var causes = new Dictionary<Guid, RentLineCause>();
        foreach (var line in result.Lines)
        {
            causes[line.Invoice.LineId] = line.Cause;
        }

        var text = new StringBuilder();
        text.Append(PeriodHeader).Append('\n');
        foreach (var entry in evaluation.Entries.OrderBy(entry => entry.Period.LegacyId))
        {
            var line = evaluation.Positions[entry.PositionId];
            var period = entry.Period;
            var invoice = entry.Invoice;
            var segments = Segments(line, period.DateFrom.AddDays(-1), period.DateTo);
            text.Append(string.Join(';',
                Text(period.LegacyId),
                invoice.InvoiceId.ToString("D", CultureInfo.InvariantCulture),
                Flag(entry.IsFinalInvoice),
                Text(line.LegacyId),
                line.Item.Grid.ToString(),
                Text(RentalValues.SwissDate(line.EnteredAt)),
                Text(period.DateFrom),
                Text(period.DateTo),
                Number(period.Quantity),
                Number(period.Period),
                Number(entry.Raw.Legacy),
                Number(entry.Raw.Rebuilt),
                Number(entry.Raw.Difference),
                SegmentsText(segments),
                Text(invoice.InvoiceLegacyId),
                Text(invoice.Status),
                Text(invoice.Kind),
                Flag(invoice.IsSeries),
                Text(invoice.InvoiceDate),
                Text(invoice.LineLegacyId),
                Number(invoice.LineQuantity),
                Number(invoice.LineFactor),
                Text(invoice.LinePeriodCount),
                Flag(entry.DateMissing),
                Text(entry.Measure.CheckEnd),
                Text((int)entry.Measure.EndReason),
                Number(entry.MinQuantity),
                Number(entry.Measure.RebuiltChecked),
                Flag(entry.Measure.NegativeBalance),
                Flag(result.OtherPositionPeriods.Contains(period.LegacyId)),
                causes.TryGetValue(invoice.LineId, out var cause) ? CauseCode(cause) : string.Empty)).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Inhalt der Datei je Position.</summary>
    internal static string LinesText(RentPeriodCheckEvaluation evaluation, RentPeriodCheckResult result)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        ArgumentNullException.ThrowIfNull(result);
        var gaps = result.Gaps.ToLookup(gap => gap.PositionId);
        var text = new StringBuilder();
        text.Append(LineHeader).Append('\n');
        foreach (var group in evaluation.Entries.GroupBy(entry => entry.PositionId).OrderBy(group => evaluation.Positions[group.Key].LegacyId))
        {
            var line = evaluation.Positions[group.Key];
            var ordered = group.OrderBy(entry => entry.Period.DateFrom).ThenBy(entry => entry.Period.DateTo).ToList();
            var first = ordered[0].Period.DateFrom;
            var last = ordered.Max(entry => entry.Period.DateTo);
            var (overlaps, gapCount) = Coverage(ordered.Select(entry => entry.Period).ToList());
            var segments = Segments(line, first.AddDays(-1), last);
            var legacy = ordered.Sum(entry => entry.Raw.Legacy);
            var rebuilt = segments.Sum(segment => segment.Quantity * segment.Period);
            var lineGaps = gaps[group.Key].Where(gap => gap.Cover == RentGapCover.Open).ToList();
            var draftGaps = gaps[group.Key].Where(gap => gap.Cover == RentGapCover.Draft).ToList();
            var creditGaps = gaps[group.Key].Where(gap => gap.Cover == RentGapCover.CreditNote).ToList();
            text.Append(string.Join(';',
                Text(line.LegacyId),
                line.Item.Grid.ToString(),
                Text(RentalValues.SwissDate(line.EnteredAt)),
                Text(line.ItemGroupTypeNumber),
                Flag(line.IsWarehouseRent),
                Flag(line.IsClosed),
                line.LegacyBilledThrough is { } billed ? Text(billed) : string.Empty,
                Text(ordered.Count),
                Text(first),
                Text(last),
                Text(overlaps),
                Text(gapCount),
                Number(legacy),
                Number(rebuilt),
                Number(rebuilt - legacy),
                SegmentsText(segments),
                MovementsText(line),
                Number(evaluation.MinQuantityOf(group.Key)),
                Number(ordered.Sum(entry => entry.Measure.RebuiltChecked)),
                Text(lineGaps.Count),
                Number(lineGaps.Sum(gap => gap.Rebuilt)),
                MovementsDetailText(line),
                Text(lineGaps.Count(gap => gap.NextToUndated)),
                Text(draftGaps.Count),
                Number(draftGaps.Sum(gap => gap.Rebuilt)),
                Text(creditGaps.Count),
                Number(creditGaps.Sum(gap => gap.Rebuilt)))).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Inhalt der Datei je Rechnungszeile.</summary>
    internal static string InvoiceLinesText(RentPeriodCheckEvaluation evaluation, RentPeriodCheckResult result)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        ArgumentNullException.ThrowIfNull(result);
        var text = new StringBuilder();
        text.Append(InvoiceLineHeader).Append('\n');
        foreach (var line in result.Lines)
        {
            var invoice = line.Invoice;
            var positions = line.Periods
                .Select(entry => evaluation.Positions[entry.PositionId].LegacyId)
                .Distinct()
                .Select(id => Text(id));
            text.Append(string.Join(';',
                Text(invoice.LineLegacyId),
                Text(invoice.InvoiceLegacyId),
                Text(invoice.Status),
                Text(invoice.Kind),
                Flag(invoice.IsSeries),
                Text(invoice.InvoiceDate),
                line.Grid.ToString(),
                Text(line.Positions),
                string.Join('|', positions),
                Text(line.Periods.Count),
                Text(invoice.LinePeriodCount),
                Flag(line.IsComplete),
                Number(invoice.LineQuantity),
                Number(invoice.LineFactor),
                Number(line.LegacyValue),
                Number(line.PeriodLegacyValue),
                Number(line.RebuiltRaw),
                Number(line.RebuiltEnd),
                Number(line.RebuiltChecked),
                Number(line.Difference),
                Number(line.RawDifference),
                CauseCode(line.Cause),
                Flag(line.IsHidden),
                Number(invoice.UnitPrice),
                Number(invoice.DiscountPercent),
                Number(invoice.ExchangeRate),
                Number(line.ChfPerUnit),
                Number(decimal.Round(line.Difference * line.ChfPerUnit, 2, MidpointRounding.AwayFromZero)),
                Number(decimal.Round(line.RawDifference * line.ChfPerUnit, 2, MidpointRounding.AwayFromZero)),
                Number(invoice.TotalAmount))).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Kurzzeichen der Einordnung wie im Bericht (Abschnitt 2).</summary>
    public static string CauseCode(RentLineCause cause) => cause switch
    {
        RentLineCause.Equal => "=",
        RentLineCause.Rule => "R",
        RentLineCause.NegativeBalance => "N",
        RentLineCause.FactorBeyondPeriod => "MF",
        RentLineCause.FlatPrice => "MP",
        RentLineCause.Draft => "S1",
        RentLineCause.Undated => "DD",
        RentLineCause.CreditNote => "GS",
        _ => throw new ArgumentOutOfRangeException(nameof(cause), cause, "Unbekannte Einordnung."),
    };

    /// <summary>Überlappungen und Lücken zwischen aufeinanderfolgenden Perioden einer Position (in Tagen nicht gezählt, nur Anzahl).</summary>
    internal static (int Overlaps, int Gaps) Coverage(IReadOnlyList<RentCheckedPeriod> ordered)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        var overlaps = 0;
        var gaps = 0;
        var reached = ordered[0].DateTo;
        for (var index = 1; index < ordered.Count; index++)
        {
            var period = ordered[index];
            if (period.DateFrom <= reached)
            {
                overlaps++;
            }
            else if (period.DateFrom > reached.AddDays(1))
            {
                gaps++;
            }

            if (period.DateTo > reached)
            {
                reached = period.DateTo;
            }
        }

        return (overlaps, gaps);
    }

    /// <summary>
    /// Punkt 8: die Bewegungen mit Bewegungsart (1 Lieferung, 2 Rücknahme; das Altsystem kennt auch 0, übernommen
    /// als 2), Art der Zeile und altem Schlüssel: <c>Valuta:Menge mit Vorzeichen:Bewegungsart:Art:intRAJournalID</c>.
    /// </summary>
    internal static string MovementsDetailText(RentAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return string.Join('|', line.Entries
            .OrderBy(entry => entry.ValueDate)
            .ThenBy(entry => entry.MovedAt)
            .Select(entry => string.Create(
                CultureInfo.InvariantCulture,
                $"{Text(entry.ValueDate)}:{Number(entry.SignedQuantity)}:{(int)entry.MoveType}:{(int)entry.Kind}:{Text(entry.LegacyId)}")));
    }

    private static string Sibling(string path, string suffix) =>
        Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, Path.GetFileNameWithoutExtension(path) + suffix + Path.GetExtension(path));

    private static IReadOnlyList<RentPeriodSegment> Segments(RentAccountLine line, DateOnly billedThrough, DateOnly end) =>
        RentPeriodCalculator.Calculate(new RentPeriodInput(
            line.Item.Grid,
            RentalValues.SwissDate(line.EnteredAt),
            billedThrough,
            end,
            RentPeriodComparer.Movements(line)));

    private static string SegmentsText(IReadOnlyList<RentPeriodSegment> segments) =>
        string.Join('|', segments.Select(segment => string.Create(
            CultureInfo.InvariantCulture,
            $"{Text(segment.DateFrom)}>{Text(segment.DateTo)}:{Number(segment.Quantity)}x{Number(segment.Period)}{(segment.HasReturns ? "R" : string.Empty)}{(segment.IsFinal ? "F" : string.Empty)}")));

    private static string MovementsText(RentAccountLine line) =>
        string.Join('|', line.Entries
            .OrderBy(entry => entry.ValueDate)
            .ThenBy(entry => entry.MovedAt)
            .Select(entry => string.Create(
                CultureInfo.InvariantCulture,
                $"{Text(entry.ValueDate)}:{Number(entry.SignedQuantity)}:{(int)entry.Kind}")));

    private static string Flag(bool value) => value ? "1" : "0";

    private static string Text(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Text(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
