using System.Globalization;
using System.Text;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

namespace Helios.LegacyImport;

/// <summary>
/// Detailausgabe des Prüflaufs (<c>rent-period-check --details &lt;datei.csv&gt;</c>): je verglichene Periode
/// eine Zeile und je Position des Mietkontos eine Zeile in <c>&lt;datei&gt;-lines.csv</c>. Enthält nur Schlüssel,
/// Daten und Mengen, keine Namen. Die Zeile je Position vergleicht die Summe aller alten Perioden mit der
/// Regel des Nachbaus über den ganzen Zeitraum vom ersten «von» bis zum letzten «bis»; so heben sich
/// Teilzellen auf, die eine alte Periode mitten in einer Zelle beendet und die nächste weiterführt.
/// </summary>
internal sealed class RentPeriodCheckDetails
{
    private readonly List<PeriodRow> _periods = [];
    private readonly Dictionary<Guid, RentAccountLine> _lines = [];

    /// <summary>Hält eine verglichene Periode fest.</summary>
    public void Add(RentCheckedPeriod period, Guid invoiceId, bool isFinalInvoice, RentAccountLine line, RentPeriodComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(comparison);
        _lines.TryAdd(line.Id.Value, line);
        _periods.Add(new PeriodRow(period, invoiceId, isFinalInvoice, line.Id.Value, comparison));
    }

    /// <summary>Schreibt beide Dateien.</summary>
    public async Task WriteAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var periods = new StringBuilder();
        periods.AppendLine("period_legacy_id;invoice_id;is_final_invoice;line_legacy_id;grid;entered_on;date_from;date_to;legacy_quantity;legacy_period;legacy_value;rebuilt_value;difference;rebuilt_segments");
        foreach (var row in _periods.OrderBy(row => row.Period.LegacyId))
        {
            var line = _lines[row.LineId];
            var segments = Segments(line, row.Period.DateFrom.AddDays(-1), row.Period.DateTo);
            periods.AppendLine(string.Join(';',
                Text(row.Period.LegacyId),
                row.InvoiceId.ToString("D", CultureInfo.InvariantCulture),
                row.IsFinalInvoice ? "1" : "0",
                Text(line.LegacyId),
                line.Item.Grid.ToString(),
                Text(RentalValues.SwissDate(line.EnteredAt)),
                Text(row.Period.DateFrom),
                Text(row.Period.DateTo),
                Number(row.Period.Quantity),
                Number(row.Period.Period),
                Number(row.Comparison.Legacy),
                Number(row.Comparison.Rebuilt),
                Number(row.Comparison.Difference),
                SegmentsText(segments)));
        }

        var lines = new StringBuilder();
        lines.AppendLine("line_legacy_id;grid;entered_on;item_group_type;is_warehouse_rent;is_closed;legacy_billed_through;periods;first_from;last_to;overlaps;gaps;legacy_sum;rebuilt_window;difference;rebuilt_segments;movements");
        foreach (var group in _periods.GroupBy(row => row.LineId).OrderBy(group => _lines[group.Key].LegacyId))
        {
            var line = _lines[group.Key];
            var ordered = group.OrderBy(row => row.Period.DateFrom).ThenBy(row => row.Period.DateTo).ToList();
            var first = ordered[0].Period.DateFrom;
            var last = ordered.Max(row => row.Period.DateTo);
            var (overlaps, gaps) = Coverage(ordered);
            var segments = Segments(line, first.AddDays(-1), last);
            var legacy = ordered.Sum(row => row.Comparison.Legacy);
            var rebuilt = segments.Sum(segment => segment.Quantity * segment.Period);
            lines.AppendLine(string.Join(';',
                Text(line.LegacyId),
                line.Item.Grid.ToString(),
                Text(RentalValues.SwissDate(line.EnteredAt)),
                Text(line.ItemGroupTypeNumber),
                line.IsWarehouseRent ? "1" : "0",
                line.IsClosed ? "1" : "0",
                line.LegacyBilledThrough is { } billed ? Text(billed) : string.Empty,
                Text(ordered.Count),
                Text(first),
                Text(last),
                Text(overlaps),
                Text(gaps),
                Number(legacy),
                Number(rebuilt),
                Number(rebuilt - legacy),
                SegmentsText(segments),
                MovementsText(line)));
        }

        await File.WriteAllTextAsync(path, periods.ToString(), new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(LinesPath(path), lines.ToString(), new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Pfad der Datei je Position.</summary>
    public static string LinesPath(string path) =>
        Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, Path.GetFileNameWithoutExtension(path) + "-lines" + Path.GetExtension(path));

    /// <summary>Überlappungen und Lücken zwischen aufeinanderfolgenden Perioden einer Position (in Tagen nicht gezählt, nur Anzahl).</summary>
    internal static (int Overlaps, int Gaps) Coverage(IReadOnlyList<PeriodRow> ordered)
    {
        var overlaps = 0;
        var gaps = 0;
        var reached = ordered[0].Period.DateTo;
        for (var index = 1; index < ordered.Count; index++)
        {
            var period = ordered[index].Period;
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

    private static string Text(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Text(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>Eine verglichene Periode.</summary>
    internal sealed record PeriodRow(RentCheckedPeriod Period, Guid InvoiceId, bool IsFinalInvoice, Guid LineId, RentPeriodComparison Comparison);
}
