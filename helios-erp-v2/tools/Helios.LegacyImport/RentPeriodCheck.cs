using System.Globalization;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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
/// Schlüssel. Grundlage der Antwort auf Frage 1. Nach <c>invoices</c>, <c>rent-accounts</c>, <c>rent-journal</c>.
/// </summary>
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
            () => CheckAsync(services, tenantId, detailsPath, cancellationToken),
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

    private static async Task<OrderImportReport> CheckAsync(IServiceProvider services, Guid tenantId, string? detailsPath, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "invoice_line_periods (übernommen, Beginn 2025 und 2026) ↔ rent_account_lines, rent_journal_entries",
            DryRun = true,
            LegacyCompanyId = legacyCompanyId,
        };

        var run = new OrderImportRun(tenantId, dryRun: true, legacyCompanyId, report);
        var invoices = services.GetRequiredService<InvoiceDbContext>();
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var lineIds = await RentImportLookups.LineIdsAsync(warehouse, tenantId, cancellationToken);
        var totals = new RentPeriodCheckTotals();
        var details = detailsPath is null ? null : new RentPeriodCheckDetails();
        var after = 0;
        while (true)
        {
            var periods = await RentImportLookups.CheckPeriodsQuery(invoices, tenantId, From, To, after)
                .Select(period => new
                {
                    LegacyId = period.LegacyId!.Value,
                    period.InvoiceId,
                    period.IsFinalInvoice,
                    period.RentAccountLineId,
                    period.LegacyRentAccountLineId,
                    period.DateFrom,
                    period.DateTo,
                    period.Quantity,
                    period.Period,
                })
                .Take(BlockSize)
                .ToListAsync(cancellationToken);
            if (periods.Count == 0)
            {
                break;
            }

            after = periods[^1].LegacyId;
            report.SourceRows += periods.Count;
            var resolved = periods
                .Select(period => (Period: new RentCheckedPeriod(period.LegacyId, period.DateFrom, period.DateTo, period.Quantity, period.Period),
                    InvoiceId: period.InvoiceId.Value,
                    period.IsFinalInvoice,
                    LineId: period.RentAccountLineId ?? (period.LegacyRentAccountLineId is { } legacy && lineIds.TryGetValue(legacy, out var id) ? id : (Guid?)null)))
                .ToList();
            var lines = await RentImportLookups.LinesForCheckAsync(
                warehouse,
                tenantId,
                resolved.Where(entry => entry.LineId is not null).Select(entry => entry.LineId!.Value).Distinct().ToList(),
                cancellationToken);
            foreach (var (period, invoiceId, isFinalInvoice, lineId) in resolved)
            {
                var line = lineId is { } key && lines.TryGetValue(key, out var found) ? found : null;
                if (totals.Add(run, period, line) is { } comparison && line is not null)
                {
                    details?.Add(period, invoiceId, isFinalInvoice, line, comparison);
                }
            }
        }

        totals.Finish(run);
        if (details is not null)
        {
            await details.WriteAsync(detailsPath!, cancellationToken);
            report.Issues.Add($"Detailausgabe: {detailsPath} und {RentPeriodCheckDetails.LinesPath(detailsPath!)}.");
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

    public void Finish(OrderImportRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Report.Count("Perioden verglichen", Checked);
        run.Report.Count("Perioden mit Abweichung", Deviations);
        run.Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Menge × Faktor: Altsystem {RentLegacyValues.Amount(LegacySum)}, Nachbau {RentLegacyValues.Amount(RebuiltSum)}; " +
            $"{Deviations} von {Checked} Perioden weichen ab, Summe der Abweichungen {RentLegacyValues.Amount(DifferenceSum)} " +
            $"(im Betrag {RentLegacyValues.Amount(AbsoluteDifferenceSum)}). «nachgeführt» = abweichend, «unverändert» = gleich."));
        run.Finish();
    }
}
