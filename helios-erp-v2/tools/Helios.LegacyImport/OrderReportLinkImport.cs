using System.Globalization;
using System.Text.Json;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Trägt den Rechnungsbezug der Ist-Zeilen nach, sobald die Rechnungen übernommen sind (Befehl
/// <c>order-report-links</c>; Entwurf Rückmeldung 7). Nach «order-task-reports» und nach der
/// Übernahme der Rechnungen.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Liest den Export der Ist-Zeilen (<c>tblPostOrderTaskResource.json</c>) nochmals als Strom und
/// füllt nur <b>leere</b> <c>InvoiceId</c>; gesetzte bleiben. 0 und der Platzhalter 999'999 heissen
/// «keine Rechnung».
/// </item>
/// <item>
/// Solange das Modul Rechnung keine Rechnungen mit Schlüssel des Altsystems führt
/// (<see cref="OrderLinkTargets.InvoicesAsync"/>), zählt der Befehl nur, wie viele Ist-Zeilen einen
/// Rechnungsbezug tragen, und ändert nichts. Der Status der Rückmeldungen (35, 40, 45) ist mit
/// «order-task-reports» bereits übernommen.
/// </item>
/// <item>
/// uebernahme/B1 (zusätzlich <c>tblInvoice.json</c>): Eine Rückmeldung im Status 35 mit einer Ist-Zeile
/// eines nicht übernommenen Entwurfs (vor dem Stichjahr, gescheitert, im Altsystem gelöscht oder nicht
/// im Export) fällt auf 30 zurück, wenn keine ihrer Ist-Zeilen an einer Rechnung hängt
/// (<see cref="OrderInvoiceLinks.CanReleaseReport"/>; wie <c>usp_INVO_DeleteInvoice.sql:121-130</c>), und
/// wird je Rechnung im Bericht genannt. Sonst blieben ihre Stunden gesperrt und verborgen.
/// </item>
/// <item>Wiederholbar: Ein späterer Lauf trägt nach, was inzwischen übernommen ist; ohne Ziel bleibt der Verweis leer.</item>
/// </list>
/// </remarks>
public static class OrderReportLinkImport
{
    public const string Command = "order-report-links";

    public const int BlockSize = 5000;

    private const string Column = "intPostTaskResourceID";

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
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// Aus <c>tblPostOrderTaskResource.json</c>: Rechnung (<c>intInvoiceID</c>); 0 und 999'999 sind
    /// «keine Rechnung» (Ziel 0).
    /// </summary>
    public static LegacyOrderLinkRow ParseResource(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, Column),
        OrderJson.Key(row, "intCompanyID"),
        OrderJson.IsDeleted(row),
        OrderReportLegacyValues.InvoiceKey(OrderJson.Int(row, "intInvoiceID")),
        0);

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var path = OrderImportRunner.RequireFile(exportDirectory, OrderTaskReportImport.ResourceFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblPostOrderTaskResource (Verweise)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();
        var invoices = await OrderLinkTargets.InvoicesAsync(services, tenantId, cancellationToken);
        var states = invoices is null ? null : await OrderInvoiceLinks.ReadStatesAsync(exportDirectory, report, cancellationToken);

        var withInvoice = 0;
        var linked = 0;

        // uebernahme/B1: Rückmeldungen mit einer Ist-Zeile eines nicht übernommenen Entwurfs (mit dessen
        // altem Schlüssel) und solche, die in diesem Lauf eine Ist-Zeile an einer Rechnung erhalten.
        var draftReports = new Dictionary<OrderTaskReportId, int>();
        var linkedReports = new HashSet<OrderTaskReportId>();
        await foreach (var block in OrderRowReader.ReadBlocksAsync(path, ParseResource, BlockSize, null, cancellationToken))
        {
            report.SourceRows += block.Count;
            var rows = new Dictionary<int, LegacyOrderLinkRow>();
            foreach (var row in block)
            {
                if (row.CompanyId > 0 && row.CompanyId != legacyCompanyId)
                {
                    report.OtherCompany++;
                }
                else if (!row.IsDeleted && row.TargetId > 0)
                {
                    rows.TryAdd(row.Id, row);
                }
            }

            withInvoice += rows.Count;
            if (invoices is null || rows.Count == 0)
            {
                continue;
            }

            var ids = rows.Keys.ToList();
            var resources = await context.Set<OrderTaskReportResource>()
                .IgnoreQueryFilters()
                .AsTracking()
                .Where(resource => resource.TenantId == tenantId
                    && !resource.IsDeleted
                    && resource.LegacyId != null
                    && ids.Contains(resource.LegacyId!.Value)
                    && resource.InvoiceId == null)
                .ToListAsync(cancellationToken);

            foreach (var resource in resources)
            {
                var row = rows[resource.LegacyId!.Value];
                if (invoices.TryGetValue(row.TargetId, out var invoiceId))
                {
                    resource.SetInvoice(invoiceId);
                    linkedReports.Add(resource.ReportId);
                    linked++;
                }
                else
                {
                    if (OrderInvoiceLinks.IsUnimportedDraft(row.TargetId, invoices, states))
                    {
                        draftReports.TryAdd(resource.ReportId, row.TargetId);
                    }

                    run.Findings.Missing("intInvoiceID", "Rechnung", OrderInvoiceLinks.Consequence(row.TargetId, states), row.TargetId, Column, row.Id);
                }
            }

            if (!dryRun)
            {
                await context.SaveChangesAsync(cancellationToken);
            }

            context.ChangeTracker.Clear();
            report.Batches++;
        }

        var reportsReleased = 0;
        foreach (var chunk in draftReports.Keys.Where(id => !linkedReports.Contains(id)).Chunk(BlockSize))
        {
            var ids = chunk.ToList();
            var reports = await context.Set<OrderTaskReport>()
                .IgnoreQueryFilters()
                .AsTracking()
                .Where(entry => entry.TenantId == tenantId
                    && !entry.IsDeleted
                    && entry.Status == OrderStatusRules.InvoiceCaptured
                    && ids.Contains(entry.Id))
                .ToListAsync(cancellationToken);

            foreach (var entry in reports.Where(OrderInvoiceLinks.CanReleaseReport))
            {
                entry.ResetToReported();
                reportsReleased++;
                run.Findings.Add(OrderInvoiceLinks.PerInvoice(OrderInvoiceLinks.ReportReleased, draftReports[entry.Id]), "intPostOrderTaskID", entry.LegacyId ?? 0);
            }

            if (!dryRun)
            {
                await context.SaveChangesAsync(cancellationToken);
            }

            context.ChangeTracker.Clear();
            report.Batches++;
        }

        report.Count("Ist-Zeilen mit Rechnungsbezug im Altsystem (intInvoiceID, ohne 0 und 999999)", withInvoice);
        if (invoices is null)
        {
            report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Rechnung (InvoiceId der Ist-Zeilen): Das Modul Rechnung übernimmt noch keine Rechnungen mit Schlüssel des Altsystems; " +
                $"{withInvoice} Verweise bleiben offen, der Status der Rückmeldungen ist übernommen. Diesen Befehl nach der Übernahme der Rechnungen wiederholen."));
        }
        else
        {
            report.Count("Rechnung nachgetragen (InvoiceId)", linked);
            report.Count(OrderInvoiceLinks.ReportsReleasedCount, reportsReleased);
            report.Updated += linked + reportsReleased;
        }

        run.Finish();
        return report;
    }
}
