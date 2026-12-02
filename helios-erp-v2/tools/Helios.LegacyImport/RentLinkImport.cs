using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Verknüpft die übernommenen Rechnungsperioden mit den Positionen des Mietkontos (Befehl
/// <c>rent-links</c>; Entwurf Mietkonto 7.2, 7.4). Nach <c>invoices</c> und <c>rent-accounts</c>. Liest
/// keine Datei.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Füllt nur leere Verweise <c>invoice_line_periods.rent_account_line_id</c> über den alten Schlüssel
/// <c>LegacyRentAccountLineId</c>; ein im neuen System gesetzter Verweis bleibt. Beliebig wiederholbar.
/// </item>
/// <item>
/// Der Setter des Moduls Rechnung ist privat; geschrieben wird darum mit einer Anweisung je Block von
/// 5'000 Perioden über den Primärschlüssel (statt einer Anweisung je Position über den nicht indizierten
/// alten Positionsschlüssel), ohne eine Datei des Moduls Rechnung zu ändern.
/// </item>
/// </list>
/// </remarks>
public static class RentLinkImport
{
    public const string Command = "rent-links";

    public const int BlockSize = 5000;

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(IServiceProvider services, Guid tenantId, bool dryRun, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "invoice_line_periods (übernommen) ↔ rent_account_lines",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var invoices = services.GetRequiredService<InvoiceDbContext>();
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var sql = UpdateSqlFor(invoices);
        var flow = new RentLinkImportFlow
        {
            Run = run,
            Lines = await RentImportLookups.LineIdsAsync(warehouse, tenantId, cancellationToken),
            LoadBlock = async (after, take, ct) =>
            {
                var periods = await RentImportLookups.UnlinkedPeriodsQuery(invoices, tenantId, after)
                    .Select(period => new { LegacyId = period.LegacyId!.Value, period.Id, LegacyLineId = period.LegacyRentAccountLineId!.Value })
                    .Take(take)
                    .ToListAsync(ct);
                return [.. periods.Select(period => new RentUnlinkedPeriod(period.LegacyId, period.Id.Value, period.LegacyLineId))];
            },
            Update = (periodIds, lineIds, ct) => invoices.Database.ExecuteSqlRawAsync(
                sql,
                [periodIds.ToArray(), lineIds.ToArray(), tenantId],
                ct),
        };

        await flow.RunAsync(cancellationToken);
        return report;
    }

    /// <summary>Die Anweisung mit Tabelle und Spalten aus dem Modell der Rechnung.</summary>
    internal static string UpdateSqlFor(InvoiceDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var entity = context.Model.FindEntityType(typeof(InvoiceLinePeriod))
            ?? throw new InvalidOperationException("Die Rechnungsperioden fehlen im Modell.");
        var table = entity.GetSchemaQualifiedTableName()
            ?? throw new InvalidOperationException("Die Tabelle der Rechnungsperioden fehlt im Modell.");
        var store = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        string Column(string property) => entity.FindProperty(property)?.GetColumnName(store)
            ?? throw new InvalidOperationException($"Die Spalte {property} der Rechnungsperioden fehlt im Modell.");

        return RentLinkPlanner.UpdateSql(
            table,
            Column(nameof(InvoiceLinePeriod.Id)),
            Column(nameof(InvoiceLinePeriod.RentAccountLineId)),
            Column(nameof(InvoiceLinePeriod.TenantId)));
    }
}

/// <summary>Eine Periode ohne Verweis, wie <c>rent-links</c> sie liest.</summary>
/// <param name="LegacyId"><c>intInvoiceItemPeriodID</c> (Blättern).</param>
/// <param name="PeriodId">Id der Periode im neuen System.</param>
/// <param name="LegacyLineId">Alter Positionsschlüssel <c>intRentAccountDID</c>.</param>
internal sealed record RentUnlinkedPeriod(int LegacyId, Guid PeriodId, int LegacyLineId);

/// <summary>
/// Blockschleife von <c>rent-links</c> ohne Datenbank: Lesen eines Blocks und Schreiben kommen von aussen,
/// damit Blättern, Zählung und Probelauf ohne Datenbank prüfbar sind.
/// </summary>
internal sealed class RentLinkImportFlow
{
    public required OrderImportRun Run { get; init; }

    /// <summary>Positionen des Mietkontos: alter Schlüssel → Id.</summary>
    public required IReadOnlyDictionary<int, Guid> Lines { get; init; }

    /// <summary>Der nächste Block: Perioden ohne Verweis mit altem Schlüssel grösser als «nach», aufsteigend, höchstens so viele.</summary>
    public required Func<int, int, CancellationToken, Task<IReadOnlyList<RentUnlinkedPeriod>>> LoadBlock { get; init; }

    /// <summary>Setzt die Verweise eines Blocks (Perioden, Positionen); Ergebnis: geänderte Perioden. Nie im Probelauf.</summary>
    public required Func<IReadOnlyList<Guid>, IReadOnlyList<Guid>, CancellationToken, Task<int>> Update { get; init; }

    public int BlockSize { get; init; } = RentLinkImport.BlockSize;

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var after = 0;
        while (true)
        {
            var periods = await LoadBlock(after, BlockSize, cancellationToken);
            if (periods.Count == 0)
            {
                break;
            }

            if (periods[^1].LegacyId <= after)
            {
                throw new InvalidOperationException("Die Perioden kommen nicht aufsteigend nach altem Schlüssel; die Schleife bricht ab.");
            }

            after = periods[^1].LegacyId;
            Report.SourceRows += periods.Count;
            var block = RentLinkPlanner.Plan(periods.Select(period => new RentLinkCandidate(period.PeriodId, period.LegacyLineId)), Lines);
            foreach (var period in periods.Where(period => !Lines.ContainsKey(period.LegacyLineId)))
            {
                Run.Findings.Missing("intRentAccountDID", "Position des Mietkontos", "ohne Verweis gelassen", period.LegacyLineId, "intInvoiceItemPeriodID", period.LegacyId);
            }

            Report.NotImported += block.MissingLineIds.Count;
            if (block.PeriodIds.Count == 0)
            {
                continue;
            }

            if (Run.DryRun)
            {
                Report.Updated += block.PeriodIds.Count;
                continue;
            }

            var changed = await Update(block.PeriodIds, block.LineIds, cancellationToken);
            Report.Updated += changed;
            Report.Unchanged += block.PeriodIds.Count - changed;
            Report.Batches++;
        }

        Report.Count("Perioden ohne Verweis mit altem Positionsschlüssel (gelesen)", Report.SourceRows);
        Run.Finish();
    }
}
