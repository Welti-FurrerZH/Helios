using System.Globalization;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine übernommene Rechnungsperiode, wie der Prüflauf sie vergleicht.</summary>
/// <param name="LegacyId"><c>intInvoiceItemPeriodID</c>.</param>
/// <param name="DateFrom">«von».</param>
/// <param name="DateTo">«bis».</param>
/// <param name="Quantity">Fakturierte Menge.</param>
/// <param name="Period">Fakturierter Faktor.</param>
public sealed record RentCheckedPeriod(int LegacyId, DateOnly DateFrom, DateOnly DateTo, decimal Quantity, decimal Period);

/// <summary>Ergebnis des Vergleichs einer Periode.</summary>
/// <param name="Legacy">Menge × Faktor des Altsystems.</param>
/// <param name="Rebuilt">Summe Menge × Faktor nach der Regel des Nachbaus (4.6) für denselben Zeitraum.</param>
public sealed record RentPeriodComparison(decimal Legacy, decimal Rebuilt)
{
    /// <summary>Abweichung (Nachbau − Altsystem).</summary>
    public decimal Difference => Rebuilt - Legacy;

    /// <summary>Weicht um mindestens einen halben Rappen der Einheit ab.</summary>
    public bool Deviates => Math.Abs(Difference) >= RentPeriodComparer.Tolerance;
}

/// <summary>Rechnet eine fakturierte Periode des Altsystems nach der Regel des Nachbaus nach (Entwurf 7.6).</summary>
public static class RentPeriodComparer
{
    /// <summary>Kleinste Abweichung, die zählt.</summary>
    public const decimal Tolerance = 0.005m;

    /// <summary>
    /// Fakturiert bis = Tag vor «von», Periodenende = «bis»: so rechnet der Nachbau genau den Zeitraum der
    /// alten Periode (R-31 bis R-36).
    /// </summary>
    public static RentPeriodComparison Compare(
        RentCheckedPeriod period,
        RentGridKind grid,
        DateOnly enteredOn,
        IReadOnlyList<RentMovement> movements)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(movements);
        var segments = RentPeriodCalculator.Calculate(new RentPeriodInput(grid, enteredOn, period.DateFrom.AddDays(-1), period.DateTo, movements));
        var rebuilt = segments.Sum(segment => segment.Quantity * segment.Period);
        return new RentPeriodComparison(period.Quantity * period.Period, rebuilt);
    }

    /// <summary>
    /// Die Bewegungen einer Position für die Periodenrechnung, genau wie die Periodenquelle der Rechnung
    /// (<c>RentPeriodSources.ToInput</c>): Rückgabe ist jede Bewegung mit negativer Menge nach dem Vorzeichen,
    /// nicht die Bewegungsart. So kehrt eine übernommene Korrektur mit negativer Menge die Richtung um, und
    /// der Prüflauf misst dieselbe Regel, nach der Helios fakturiert (R-34 letzter Tag, Rückgaben).
    /// </summary>
    public static IReadOnlyList<RentMovement> Movements(RentAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return RentBalance.MovementsOf(line.Entries);
    }
}

/// <summary>
/// Prüflauf der Mietperioden (Befehl <c>rent-period-check</c>; Entwurf Mietkonto 7.2, 7.6): rechnet für jede
/// übernommene Rechnungsperiode mit Beginn 2025 oder 2026 die Periode nach 4.6 für denselben Zeitraum und
/// nennt Anzahl und Summe der Abweichungen von Menge × Faktor. Schreibt nichts; nennt nur Anzahlen und alte
/// Schlüssel. Grundlage der Antwort auf Frage 1. Reihenfolge: <c>invoices --rebuild</c> (sonst bleiben übernommene,
/// unberührte Rechnungen mit Ersatzdatum und gerundeter Periodenzahl stehen, Fehler A und D), <c>rent-accounts</c>,
/// <c>rent-journal</c>, <c>rent-links</c>, dann dieser Prüflauf.
/// </summary>
/// <remarks>
/// Neben dem bisherigen Vergleich je Periode (unverändert, «nachgeführt» = abweichend) die Messung nach dem Bericht
/// zur Regel C-078, Abschnitt 8 (<see cref="RentPeriodCheckEvaluation"/>, <see cref="RentPeriodCheckSummary"/>):
/// Altwert aus Menge × Faktor der Rechnungszeile, je Zeile einmal; Status, Entwürfe und Gutschriften getrennt;
/// Mindestmenge (Serie je Periodenzeile, sonst nach der Einzelrechnung); Perioden ohne Datum aus
/// <c>tblInvoiceItemPeriod.json</c> im Export-Ordner gesondert; Ende bis zur Rückgabe in derselben Zelle bzw. bis
/// Zellende beim Abschluss ohne Rückgabe, nur für die letzte Periode der Position; Lücken zwischen verbuchten
/// Perioden getrennt, Zeit nur durch Entwurf oder Gutschrift gedeckt daneben; verdeckte Fälle; Franken aus dem Total
/// der Zeile nach allen Rabatten.
/// </remarks>
public static class RentPeriodCheck
{
    public const string Command = "rent-period-check";

    public const int BlockSize = 1000;

    public static readonly DateOnly From = new(2025, 1, 1);

    public static readonly DateOnly To = new(2026, 12, 31);

    /// <summary>Option für die Detailausgabe (<see cref="RentPeriodCheckDetails"/>).</summary>
    public const string DetailsOption = "--details";

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken) =>
        RunAsync(services, exportDirectory, tenantId, dryRun, reportPath, [], cancellationToken);

    /// <summary>Wie oben; mit <c>--details &lt;datei.csv&gt;</c> zusätzlich die Detailausgabe je Periode und Position.</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        IReadOnlyList<string> args,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        ArgumentNullException.ThrowIfNull(args);
        var detailsPath = DetailsPath(args);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => CheckAsync(services, exportDirectory, tenantId, detailsPath, cancellationToken),
            cancellationToken);
    }

    /// <summary>Pfad nach <see cref="DetailsOption"/>, sonst <c>null</c>.</summary>
    internal static string? DetailsPath(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        for (var index = 0; index < args.Count - 1; index++)
        {
            if (args[index] == DetailsOption)
            {
                return Path.GetFullPath(args[index + 1]);
            }
        }

        return null;
    }

    private static async Task<OrderImportReport> CheckAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        string? detailsPath,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "invoice_line_periods (übernommen, Beginn 2025 und 2026), invoice_lines, invoices ↔ rent_account_lines, rent_journal_entries, items; tblInvoiceItemPeriod.json",
            DryRun = true,
            LegacyCompanyId = legacyCompanyId,
        };

        var run = new OrderImportRun(tenantId, dryRun: true, legacyCompanyId, report);
        var undated = await RentPeriodCheckExport.UndatedPeriodsAsync(exportDirectory, cancellationToken);
        var invoices = services.GetRequiredService<InvoiceDbContext>();
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var items = services.GetRequiredService<ItemDbContext>();
        var lineIds = await RentImportLookups.LineIdsAsync(warehouse, tenantId, cancellationToken);
        var totals = new RentPeriodCheckTotals();
        var evaluation = new RentPeriodCheckEvaluation(undated);
        var after = 0;
        while (true)
        {
            var rows = await RentPeriodCheckQueries.PeriodsAsync(invoices, tenantId, From, To, after, BlockSize, cancellationToken);
            if (rows.Count == 0)
            {
                break;
            }

            after = rows[^1].LegacyId;
            report.SourceRows += rows.Count;
            var resolved = rows
                .Select(row => (Row: row,
                    LineId: row.RentAccountLineId ?? (row.LegacyRentAccountLineId is { } legacy && lineIds.TryGetValue(legacy, out var id) ? id : (Guid?)null)))
                .ToList();
            var lines = await RentImportLookups.LinesForCheckAsync(
                warehouse,
                tenantId,
                resolved.Where(entry => entry.LineId is not null).Select(entry => entry.LineId!.Value).Distinct().ToList(),
                cancellationToken);
            var minimums = await RentPeriodCheckQueries.MinQuantitiesAsync(
                items,
                tenantId,
                lines.Values.Select(line => line.ItemId).Distinct().ToList(),
                cancellationToken);
            foreach (var (row, lineId) in resolved)
            {
                var line = lineId is { } key && lines.TryGetValue(key, out var found) ? found : null;
                var period = row.ToPeriod();
                if (totals.Add(run, period, line) is { } comparison && line is not null)
                {
                    evaluation.Add(period, row.IsFinalInvoice, row.Invoice, line, comparison, minimums.GetValueOrDefault(line.ItemId));
                }
            }
        }

        var result = evaluation.Evaluate();
        totals.Summarize(run);
        RentPeriodCheckSummary.Report(run, result, evaluation.KnowsUndated);
        run.Finish();
        if (detailsPath is not null)
        {
            await RentPeriodCheckDetails.WriteAsync(detailsPath, evaluation, result, cancellationToken);
            report.Issues.Add(
                $"Detailausgabe: {detailsPath}, {RentPeriodCheckDetails.LinesPath(detailsPath)} und {RentPeriodCheckDetails.InvoiceLinesPath(detailsPath)}.");
        }

        return report;
    }
}

/// <summary>Zählt die Vergleiche des Prüflaufs (ohne Datenbank prüfbar).</summary>
internal sealed class RentPeriodCheckTotals
{
    public const string Column = "intInvoiceItemPeriodID";

    public const string WithoutLine = "Periode ohne Position im Mietkonto (rent-links oder rent-accounts fehlt, oder Position nicht übernommen)";

    public const string Deviation = "Abweichung von Menge × Faktor zur Regel des Nachbaus";

    public int Checked { get; private set; }

    public int Deviations { get; private set; }

    public decimal LegacySum { get; private set; }

    public decimal RebuiltSum { get; private set; }

    public decimal DifferenceSum { get; private set; }

    public decimal AbsoluteDifferenceSum { get; private set; }

    /// <returns>Der Vergleich, ohne Position <c>null</c>.</returns>
    public RentPeriodComparison? Add(OrderImportRun run, RentCheckedPeriod period, RentAccountLine? line)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(period);
        if (line is null)
        {
            run.Report.NotImported++;
            run.Findings.Add(WithoutLine, Column, period.LegacyId);
            return null;
        }

        var comparison = RentPeriodComparer.Compare(period, line.Item.Grid, RentalValues.SwissDate(line.EnteredAt), RentPeriodComparer.Movements(line));
        Checked++;
        LegacySum += comparison.Legacy;
        RebuiltSum += comparison.Rebuilt;
        if (!comparison.Deviates)
        {
            run.Report.Unchanged++;
            return comparison;
        }

        Deviations++;
        DifferenceSum += comparison.Difference;
        AbsoluteDifferenceSum += Math.Abs(comparison.Difference);
        run.Report.Updated++;
        run.Findings.Add(Deviation, Column, period.LegacyId);
        return comparison;
    }

    /// <summary>Zähler und Zeile des bisherigen Vergleichs, dann die Befunde in den Bericht.</summary>
    public void Finish(OrderImportRun run)
    {
        Summarize(run);
        run.Finish();
    }

    /// <summary>Zähler und Zeile des bisherigen Vergleichs (je Periode, Menge × Periode der alten Periode), ohne die Befunde.</summary>
    public void Summarize(OrderImportRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Report.Count("Perioden verglichen", Checked);
        run.Report.Count("Perioden mit Abweichung", Deviations);
        run.Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Menge × Faktor: Altsystem {RentLegacyValues.Amount(LegacySum)}, Nachbau {RentLegacyValues.Amount(RebuiltSum)}; " +
            $"{Deviations} von {Checked} Perioden weichen ab, Summe der Abweichungen {RentLegacyValues.Amount(DifferenceSum)} " +
            $"(im Betrag {RentLegacyValues.Amount(AbsoluteDifferenceSum)}). «nachgeführt» = abweichend, «unverändert» = gleich."));
    }
}
