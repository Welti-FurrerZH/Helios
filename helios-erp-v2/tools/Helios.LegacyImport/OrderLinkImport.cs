using System.Globalization;
using System.Text.Json;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Ein Verweis einer Zeile des Altsystems auf ein anderes Modul: alter Schlüssel der Zeile und des Ziels.</summary>
/// <param name="Id">Alter Schlüssel der Zeile.</param>
/// <param name="CompanyId">Firma des Altsystems (<c>intCompanyID</c>); 0, wenn keine eingetragen ist.</param>
/// <param name="IsDeleted">Im Altsystem gelöscht (<c>dbStatus = 'D'</c>).</param>
/// <param name="TargetId">Alter Schlüssel des Ziels (0 = keiner).</param>
/// <param name="SecondTargetId">Zweiter Verweis derselben Zeile (beim Auftrag die Offerte), sonst 0.</param>
public sealed record LegacyOrderLinkRow(int Id, int CompanyId, bool IsDeleted, int TargetId, int SecondTargetId)
{
    /// <summary>Aus <c>tblOrder.json</c>: Dossier (<c>intProjectID</c>) und Offerte (<c>intQuotationID</c>).</summary>
    public static LegacyOrderLinkRow ParseOrder(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intOrderID"),
        OrderJson.Key(row, "intCompanyID"),
        OrderJson.IsDeleted(row),
        OrderJson.Key(row, "intProjectID"),
        OrderJson.Key(row, "intQuotationID"));

    /// <summary>Aus <c>tblOrderDetail.json</c>: Rechnung (<c>intInvoiceID</c>).</summary>
    public static LegacyOrderLinkRow ParsePosition(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intOrderDID"),
        OrderJson.Key(row, "intCompanyID"),
        OrderJson.IsDeleted(row),
        OrderJson.Key(row, "intInvoiceID"),
        0);

    /// <summary>Aus <c>tblOrderTaskResource.json</c>: Agentur-Bestellung (<c>intOrderTaskResourceGroupID</c>).</summary>
    public static LegacyOrderLinkRow ParseAssignment(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intTaskResourceID"),
        OrderJson.Key(row, "intCompanyID"),
        OrderJson.IsDeleted(row),
        OrderJson.Key(row, "intOrderTaskResourceGroupID"),
        0);

    /// <summary>Aus <c>tblOrderCalculation.json</c>: Zeile des Kalkulationsschemas (<c>intCalculationDID</c>).</summary>
    public static LegacyOrderLinkRow ParseCalculation(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intOrderCalculationID"),
        OrderJson.Key(row, "intCompanyID"),
        OrderJson.IsDeleted(row),
        OrderJson.Key(row, "intCalculationDID"),
        0);
}

/// <summary>
/// Trägt die Verweise des Auftrags in andere Module nach, sobald deren Altdaten übernommen sind
/// (Befehl <c>order-links</c>; Entwurf Auftrag 7; Vertrag 6, Welle 4: nach «dossier-links»).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Liest dieselben Exporte wie die übrigen Befehle nochmals (<c>tblOrder.json</c>,
/// <c>tblOrderDetail.json</c>, <c>tblOrderTaskResource.json</c>, <c>tblOrderCalculation.json</c>) und
/// füllt nur <b>leere</b> Verweise; gesetzte bleiben. Fehlt eine Datei, entfällt dieser Teil (Bericht).
/// </item>
/// <item>
/// Dossier (<c>DossierId</c>, über <see cref="OrderEntry.MoveToDossier"/>), Offerte (<c>QuotationId</c>),
/// Zeile des Kalkulationsschemas (<c>TemplateLineId</c>). Rechnung (<c>InvoiceId</c>) und
/// Agentur-Bestellung (<c>AgencyOrderId</c>) folgen, sobald die Module sie mit Schlüssel des
/// Altsystems führen (<see cref="OrderLinkTargets"/>); bis dahin nennt der Bericht nur, dass sie offen sind.
/// </item>
/// <item>
/// Rechnung (uebernahme/B1, zusätzlich <c>tblInvoice.json</c>): Eine Position im Status 35, deren
/// Rechnung nicht übernommen ist und im Altsystem ein Entwurf, gelöscht oder nicht im Export ist, wird
/// wie beim Löschen des Entwurfs im Altsystem auf 30 ohne Rechnung gesetzt (<see cref="OrderInvoiceLinks"/>)
/// und je Rechnung einzeln im Bericht genannt. Positionen definitiver Rechnungen vor dem Stichjahr bleiben,
/// wie sie sind. Rückmeldungen ohne Ist-Zeilen derselben Etappen im Status 35 fallen auf 30 zurück
/// (<c>usp_INVO_DeleteInvoice.sql:121-125</c>); jene mit Ist-Zeilen gibt «order-report-links» frei.
/// </item>
/// <item>Wiederholbar: Ein späterer Lauf trägt nach, was inzwischen übernommen ist; ohne Ziel bleibt der Verweis leer.</item>
/// </list>
/// </remarks>
public static class OrderLinkImport
{
    public const string Command = "order-links";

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
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var directory = Path.GetFullPath(exportDirectory);
        if (!Directory.Exists(directory))
        {
            throw new InvalidDataException($"Der Ordner '{directory}' fehlt.");
        }

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblOrder/tblOrderDetail/tblOrderTaskResource/tblOrderCalculation (Verweise)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();
        var links = new OrderLinkWriter(run, context, directory);

        await links.OrdersAsync(
            await OrderImportLookups.DossiersAsync(services.GetRequiredService<ProjectDbContext>(), tenantId, cancellationToken),
            await OrderImportLookups.OffersAsync(services.GetRequiredService<QuotationDbContext>(), tenantId, cancellationToken),
            cancellationToken);
        await links.PositionsAsync(await OrderLinkTargets.InvoicesAsync(services, tenantId, cancellationToken), cancellationToken);
        await links.AssignmentsAsync(await OrderLinkTargets.AgencyOrdersAsync(services, tenantId, cancellationToken), cancellationToken);
        await links.CalculationLinesAsync(
            await OrderImportLookups.TemplateLinesAsync(services.GetRequiredService<QuotationDbContext>(), tenantId, cancellationToken),
            cancellationToken);

        run.Finish();
        return report;
    }
}

/// <summary>
/// Ziele, die noch kein Modul mit Schlüssel des Altsystems führt. Sobald das Modul Rechnung
/// (<c>tblInvoice.intInvoiceID</c>) bzw. die Maske «Agentur Bestellung»
/// (<c>tblOrderTaskResourceGroup.intOrderTaskResourceGroupID</c>) ihre Altdaten übernehmen, liefert die
/// jeweilige Methode die Zuordnung wie <see cref="OrderImportLookups.OffersAsync"/>; die übrige Übernahme
/// der Verweise steht schon.
/// </summary>
internal static class OrderLinkTargets
{
    /// <summary>Rechnungen nach <c>intInvoiceID</c>; <c>null</c>, solange keine übernommen werden.</summary>
    public static Task<IReadOnlyDictionary<int, Guid>?> InvoicesAsync(IServiceProvider services, Guid tenantId, CancellationToken cancellationToken)
        => InvoiceImport.TargetsAsync(services, tenantId, cancellationToken);

    /// <summary>Agentur-Bestellungen nach <c>intOrderTaskResourceGroupID</c>; <c>null</c>, solange keine übernommen werden.</summary>
    public static Task<IReadOnlyDictionary<int, Guid>?> AgencyOrdersAsync(IServiceProvider services, Guid tenantId, CancellationToken cancellationToken)
        => AgencyOrderImport.TargetsAsync(services, tenantId, cancellationToken);
}

/// <summary>Füllt leere Verweise in Blöcken; zählt gefüllte, bereits gesetzte und offene.</summary>
internal sealed class OrderLinkWriter(OrderImportRun run, OrderDbContext context, string directory)
{
    public async Task OrdersAsync(
        IReadOnlyDictionary<int, Guid> dossiers,
        IReadOnlyDictionary<int, Guid> offers,
        CancellationToken cancellationToken)
    {
        var path = FileOrNull(OrderImport.SourceFileName, "Dossier und Offerte");
        if (path is null)
        {
            return;
        }

        var dossiersLinked = 0;
        var offersLinked = 0;
        await foreach (var block in Read(path, LegacyOrderLinkRow.ParseOrder, cancellationToken))
        {
            var rows = block.Where(row => row.TargetId > 0 || row.SecondTargetId > 0).DistinctBy(row => row.Id).ToDictionary(row => row.Id);
            if (rows.Count == 0)
            {
                continue;
            }

            var ids = rows.Keys.ToList();
            var orders = await context.Set<OrderEntry>()
                .IgnoreQueryFilters()
                .AsTracking()
                .Where(order => order.TenantId == run.TenantId
                    && order.LegacyId != null
                    && ids.Contains(order.LegacyId!.Value)
                    && (order.DossierId == null || order.QuotationId == null))
                .ToListAsync(cancellationToken);

            foreach (var order in orders)
            {
                var row = rows[order.LegacyId!.Value];
                if (order.DossierId is null && row.TargetId > 0)
                {
                    if (dossiers.TryGetValue(row.TargetId, out var dossierId))
                    {
                        order.MoveToDossier(dossierId);
                        dossiersLinked++;
                    }
                    else
                    {
                        run.Findings.Missing("intProjectID", "Dossier", "noch ohne Dossier (ein späterer Lauf trägt es nach)", row.TargetId, "intOrderID", row.Id);
                    }
                }

                if (order.QuotationId is null && row.SecondTargetId > 0)
                {
                    if (offers.TryGetValue(row.SecondTargetId, out var offerId))
                    {
                        // Die Domäne bietet für die Offerte keinen Befehl nach der Anlage (Bericht A8, offener Punkt).
                        context.Entry(order).Property(entry => entry.QuotationId).CurrentValue = offerId;
                        offersLinked++;
                    }
                    else
                    {
                        run.Findings.Missing("intQuotationID", "Offerte", "noch ohne Offerte (ein späterer Lauf trägt sie nach)", row.SecondTargetId, "intOrderID", row.Id);
                    }
                }
            }

            await SaveAsync(cancellationToken);
        }

        run.Report.Count("Dossier nachgetragen (DossierId)", dossiersLinked);
        run.Report.Count("Offerte nachgetragen (QuotationId)", offersLinked);
        run.Report.Updated += dossiersLinked + offersLinked;
    }

    public async Task PositionsAsync(IReadOnlyDictionary<int, Guid>? invoices, CancellationToken cancellationToken)
    {
        if (invoices is null)
        {
            run.Report.Issues.Add(
                "Rechnung (InvoiceId der Positionen): Das Modul Rechnung übernimmt noch keine Rechnungen mit Schlüssel des Altsystems; " +
                "die Verweise bleiben offen, der Status der Positionen ist übernommen. Diesen Befehl nach der Übernahme der Rechnungen wiederholen.");
            return;
        }

        var path = FileOrNull(OrderPositionImport.SourceFileName, "Rechnung");
        if (path is null)
        {
            return;
        }

        // uebernahme/B1: Stand der Rechnungen im Altsystem, damit Positionen nicht übernommener Entwürfe frei werden.
        var states = await OrderInvoiceLinks.ReadStatesAsync(directory, run.Report, cancellationToken);

        var linked = 0;
        var reserved = 0;
        var released = 0;

        // Etappen mit einer Position eines nicht übernommenen Entwurfs (mit dessen altem Schlüssel) und
        // Etappen, die eine Position an einem übernommenen Entwurf halten (in diesem Lauf besetzt).
        var draftTasks = new Dictionary<OrderTaskId, int>();
        var heldTasks = new HashSet<OrderTaskId>();
        await foreach (var block in Read(path, LegacyOrderLinkRow.ParsePosition, cancellationToken))
        {
            var rows = block.Where(row => row.TargetId > 0).DistinctBy(row => row.Id).ToDictionary(row => row.Id);
            if (rows.Count == 0)
            {
                continue;
            }

            var ids = rows.Keys.ToList();
            var positions = await context.Set<OrderPosition>()
                .IgnoreQueryFilters()
                .AsTracking()
                .Where(position => position.TenantId == run.TenantId
                    && position.LegacyId != null
                    && ids.Contains(position.LegacyId!.Value)
                    && position.InvoiceId == null)
                .ToListAsync(cancellationToken);

            foreach (var position in positions)
            {
                var row = rows[position.LegacyId!.Value];
                var decision = OrderInvoiceLinks.Decide(position.Status, row.TargetId, invoices, states);
                if (OrderInvoiceLinks.IsUnimportedDraft(row.TargetId, invoices, states))
                {
                    draftTasks.TryAdd(position.TaskId, row.TargetId);
                }

                switch (decision.Action)
                {
                    case OrderInvoiceLinkAction.Link:
                        if (decision.Status != position.Status)
                        {
                            reserved++;
                        }

                        position.SetInvoice(decision.InvoiceId, decision.Status);
                        linked++;
                        if (decision.Status == OrderStatusRules.InvoiceCaptured)
                        {
                            heldTasks.Add(position.TaskId);
                        }

                        break;
                    case OrderInvoiceLinkAction.Release:
                        position.SetInvoice(null, decision.Status);
                        released++;
                        run.Findings.Add(OrderInvoiceLinks.PerInvoice(decision.Finding!, row.TargetId), "intOrderDID", row.Id);
                        break;
                    default:
                        run.Findings.Missing("intInvoiceID", "Rechnung", decision.Finding!, row.TargetId, "intOrderDID", row.Id);
                        break;
                }
            }

            await SaveAsync(cancellationToken);
        }

        var reportsReleased = await ReleaseReportsWithoutRowsAsync(draftTasks, heldTasks, cancellationToken);

        run.Report.Count("Rechnung nachgetragen (InvoiceId)", linked);
        run.Report.Count(OrderInvoiceLinks.ReservedAgainCount, reserved);
        run.Report.Count(OrderInvoiceLinks.ReleasedCount, released);
        run.Report.Count(OrderInvoiceLinks.ReportsWithoutRowsReleasedCount, reportsReleased);
        run.Report.Updated += linked + released + reportsReleased;
    }

    /// <summary>
    /// uebernahme/B1: Rückmeldungen ohne Ist-Zeilen im Status 35 der Etappen, deren Positionen an einem
    /// nicht übernommenen Entwurf hingen, auf 30 (<see cref="OrderInvoiceLinks.CanReleaseReportWithoutRows"/>).
    /// Eine Etappe, die noch eine Position im Status 35 an einer übernommenen Rechnung hat, behält ihre
    /// Rückmeldung. Über die Indizes der Positionen und Rückmeldungen nach Etappe.
    /// </summary>
    private async Task<int> ReleaseReportsWithoutRowsAsync(
        Dictionary<OrderTaskId, int> draftTasks,
        HashSet<OrderTaskId> heldTasks,
        CancellationToken cancellationToken)
    {
        var released = 0;
        foreach (var chunk in draftTasks.Keys.Where(task => !heldTasks.Contains(task)).Chunk(OrderLinkImport.BlockSize))
        {
            var ids = chunk.ToList();
            var held = await context.Set<OrderPosition>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(position => position.TenantId == run.TenantId
                    && !position.IsDeleted
                    && position.Status == OrderStatusRules.InvoiceCaptured
                    && position.InvoiceId != null
                    && ids.Contains(position.TaskId))
                .Select(position => position.TaskId)
                .Distinct()
                .ToListAsync(cancellationToken);
            var holding = new HashSet<OrderTaskId>(held);

            var reports = await context.Set<OrderTaskReport>()
                .IgnoreQueryFilters()
                .AsTracking()
                .Where(report => report.TenantId == run.TenantId
                    && !report.IsDeleted
                    && report.Status == OrderStatusRules.InvoiceCaptured
                    && ids.Contains(report.TaskId))
                .ToListAsync(cancellationToken);

            foreach (var report in reports.Where(entry => OrderInvoiceLinks.CanReleaseReportWithoutRows(entry, holding)))
            {
                report.ResetToReported();
                released++;
                run.Findings.Add(
                    OrderInvoiceLinks.PerInvoice(OrderInvoiceLinks.ReportReleased, draftTasks[report.TaskId]),
                    "intPostOrderTaskID",
                    report.LegacyId ?? 0);
            }

            await SaveAsync(cancellationToken);
        }

        return released;
    }

    public async Task AssignmentsAsync(IReadOnlyDictionary<int, Guid>? agencyOrders, CancellationToken cancellationToken)
    {
        if (agencyOrders is null)
        {
            run.Report.Issues.Add(
                "Agentur-Bestellung (AgencyOrderId der Zuteilungen): Die Maske «Agentur Bestellung» übernimmt noch keine Bestellungen mit " +
                "Schlüssel des Altsystems; die Verweise bleiben offen. Diesen Befehl nach deren Übernahme wiederholen.");
            return;
        }

        var path = FileOrNull(OrderTaskAssignmentImport.SourceFileName, "Agentur-Bestellung");
        if (path is null)
        {
            return;
        }

        var linked = 0;
        await foreach (var block in Read(path, LegacyOrderLinkRow.ParseAssignment, cancellationToken))
        {
            var rows = block.Where(row => row.TargetId > 0).DistinctBy(row => row.Id).ToDictionary(row => row.Id);
            if (rows.Count == 0)
            {
                continue;
            }

            var ids = rows.Keys.ToList();
            var assignments = await context.Set<OrderTaskAssignment>()
                .IgnoreQueryFilters()
                .AsTracking()
                .Where(assignment => assignment.TenantId == run.TenantId
                    && assignment.LegacyId != null
                    && ids.Contains(assignment.LegacyId!.Value)
                    && assignment.AgencyOrderId == null)
                .ToListAsync(cancellationToken);

            foreach (var assignment in assignments)
            {
                var row = rows[assignment.LegacyId!.Value];
                if (agencyOrders.TryGetValue(row.TargetId, out var agencyOrderId))
                {
                    assignment.LinkAgencyOrder(agencyOrderId);
                    linked++;
                }
                else
                {
                    run.Findings.Missing(
                        "intOrderTaskResourceGroupID", "Agentur-Bestellung", "noch ohne Agentur-Bestellung (ein späterer Lauf trägt sie nach)", row.TargetId, "intTaskResourceID", row.Id);
                }
            }

            await SaveAsync(cancellationToken);
        }

        run.Report.Count("Agentur-Bestellung nachgetragen (AgencyOrderId)", linked);
        run.Report.Updated += linked;
    }

    public async Task CalculationLinesAsync(IReadOnlyDictionary<int, Guid> templateLines, CancellationToken cancellationToken)
    {
        var path = FileOrNull(OrderCarrierImport.CalculationFileName, "Zeile des Kalkulationsschemas");
        if (path is null)
        {
            return;
        }

        var linked = 0;
        await foreach (var block in Read(path, LegacyOrderLinkRow.ParseCalculation, cancellationToken))
        {
            var rows = block.Where(row => row.TargetId > 0).DistinctBy(row => row.Id).ToDictionary(row => row.Id);
            if (rows.Count == 0)
            {
                continue;
            }

            var ids = rows.Keys.ToList();
            var lines = await context.Set<OrderCarrierCalculationLine>()
                .IgnoreQueryFilters()
                .AsTracking()
                .Where(line => line.TenantId == run.TenantId
                    && line.LegacyId != null
                    && ids.Contains(line.LegacyId!.Value)
                    && line.TemplateLineId == null)
                .ToListAsync(cancellationToken);

            foreach (var line in lines)
            {
                var row = rows[line.LegacyId!.Value];
                if (templateLines.TryGetValue(row.TargetId, out var templateLineId))
                {
                    // Die Kalkulationszeile ist eine nur lesbare Abschrift ohne Befehl (W-07); nur der Verweis wird gefüllt.
                    context.Entry(line).Property(entry => entry.TemplateLineId).CurrentValue = templateLineId;
                    linked++;
                }
                else
                {
                    run.Findings.Missing(
                        "intCalculationDID", "Zeile des Kalkulationsschemas", "noch ohne Verweis (ein späterer Lauf trägt ihn nach)", row.TargetId, "intOrderCalculationID", row.Id);
                }
            }

            await SaveAsync(cancellationToken);
        }

        run.Report.Count("Zeile des Kalkulationsschemas nachgetragen (TemplateLineId)", linked);
        run.Report.Updated += linked;
    }

    private string? FileOrNull(string fileName, string part)
    {
        var path = Path.Combine(directory, fileName);
        if (File.Exists(path))
        {
            return path;
        }

        run.Report.Issues.Add(string.Create(CultureInfo.InvariantCulture, $"Die Datei '{fileName}' fehlt; der Teil «{part}» entfällt in diesem Lauf."));
        return null;
    }

    /// <summary>Die Zeilen der Firma, nicht gelöscht, in Blöcken.</summary>
    private async IAsyncEnumerable<List<LegacyOrderLinkRow>> Read(
        string path,
        Func<JsonElement, LegacyOrderLinkRow> parse,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var block in OrderRowReader.ReadBlocksAsync(path, parse, OrderLinkImport.BlockSize, null, cancellationToken))
        {
            run.Report.SourceRows += block.Count;
            var rows = new List<LegacyOrderLinkRow>(block.Count);
            foreach (var row in block)
            {
                if (row.CompanyId > 0 && row.CompanyId != run.LegacyCompanyId)
                {
                    run.Report.OtherCompany++;
                }
                else if (!row.IsDeleted)
                {
                    rows.Add(row);
                }
            }

            yield return rows;
        }
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (!run.DryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        context.ChangeTracker.Clear();
        run.Report.Batches++;
    }
}

/// <summary>Was «order-links» über eine Rechnung des Altsystems wissen muss (aus <c>tblInvoice.json</c>).</summary>
/// <param name="IsDeleted">Im Altsystem gelöscht (<c>dbStatus = 'D'</c>).</param>
/// <param name="IsDraft">Entwurf: Status 35, bei unbekanntem Status ohne Rechnungsnummer (wie der Befehl «invoices»).</param>
internal readonly record struct LegacyInvoiceState(bool IsDeleted, bool IsDraft);

/// <summary>Was «order-links» mit dem leeren Rechnungsbezug einer Auftragsposition tut.</summary>
internal enum OrderInvoiceLinkAction
{
    /// <summary>Die Rechnung ist übernommen: Bezug setzen.</summary>
    Link = 1,

    /// <summary>Die Position ist an einem nicht übernommenen Entwurf besetzt: auf 30 ohne Rechnung freigeben.</summary>
    Release = 2,

    /// <summary>Nichts ändern; der Bericht nennt den Grund.</summary>
    Keep = 3,
}

/// <summary>Entscheid für eine Position.</summary>
/// <param name="Action">Was zu tun ist.</param>
/// <param name="InvoiceId">Die übernommene Rechnung (nur bei <see cref="OrderInvoiceLinkAction.Link"/>).</param>
/// <param name="Status">Status der Position danach.</param>
/// <param name="Finding">Befund für den Bericht; leer beim Setzen des Bezugs.</param>
internal readonly record struct OrderInvoiceLinkDecision(OrderInvoiceLinkAction Action, Guid? InvoiceId, int Status, string? Finding);

/// <summary>
/// Rechnungsbezug der Auftragspositionen (uebernahme/B1). Die Übernahme der Rechnungen lässt Entwürfe
/// vor dem Stichjahr (C-067), im Altsystem gelöschte und gescheiterte Rechnungen weg; ihre Positionen
/// kommen aus «order-positions» aber mit Status 35 herüber. Fakturierbar ist im Nachbau nur bis 34, und
/// freigegeben wird nur über eine Rechnungs-Id: Ohne Berichtigung bliebe ihre Leistung für immer gesperrt.
/// Im Original setzt das Löschen eines Entwurfs die Positionen auf 30 und den Rechnungsbezug auf 0
/// (<c>usp_INVO_DeleteInvoice.sql:110-118</c>); dasselbe tut «order-links» hier für jede Position im
/// Status 35, deren Rechnung nicht übernommen ist und im Altsystem ein Entwurf, gelöscht oder nicht im
/// Export ist. Wird ein solcher Entwurf später doch übernommen, besetzt der nächste Lauf die Position
/// beim Setzen des Bezugs wieder mit 35.
/// </summary>
internal static class OrderInvoiceLinks
{
    /// <summary>Befund: Position eines nicht übernommenen Entwurfs freigegeben.</summary>
    public const string ReleasedDraft =
        "Status 35 an einem Entwurf, der nicht übernommen ist (vor dem Stichjahr oder gescheitert); auf 30 ohne Rechnung zurückgesetzt wie beim Löschen des Entwurfs";

    /// <summary>Befund: Position einer im Altsystem gelöschten Rechnung freigegeben.</summary>
    public const string ReleasedDeleted = "Status 35 an einer im Altsystem gelöschten Rechnung; auf 30 ohne Rechnung zurückgesetzt";

    /// <summary>Befund: Position einer Rechnung, die im Export fehlt, freigegeben.</summary>
    public const string ReleasedMissing = "Status 35 an einer Rechnung, die im Export fehlt; auf 30 ohne Rechnung zurückgesetzt";

    /// <summary>Folge für eine definitive Rechnung, die nicht übernommen ist.</summary>
    public const string NotImported = "nicht übernommen (vor dem Stichjahr, bleibt im Altsystem, oder gescheitert, siehe Bericht «invoices»); der Verweis bleibt leer";

    /// <summary>Folge für eine im Altsystem gelöschte Rechnung.</summary>
    public const string Deleted = "im Altsystem gelöscht; der Verweis bleibt leer";

    /// <summary>Folge für eine Rechnung, die im Export fehlt.</summary>
    public const string Missing = "fehlt im Export der Rechnungen; der Verweis bleibt leer";

    /// <summary>Folge, wenn der Export der Rechnungen fehlt und der Stand unbekannt ist.</summary>
    public const string Unknown = "noch ohne Rechnung (Stand im Altsystem unbekannt, tblInvoice.json fehlt)";

    /// <summary>Zählung: freigegebene Positionen.</summary>
    public const string ReleasedCount = "Position nicht übernommener Rechnung von 35 auf 30 freigegeben";

    /// <summary>Zählung: Positionen, die beim Setzen des Bezugs wieder mit 35 besetzt werden.</summary>
    public const string ReservedAgainCount = "Position eines inzwischen übernommenen Entwurfs wieder mit 35 besetzt";

    /// <summary>Befund: Rückmeldung eines nicht übernommenen Entwurfs freigegeben.</summary>
    public const string ReportReleased =
        "Rückmeldung im Status 35 an einem Entwurf, der nicht übernommen, im Altsystem gelöscht oder nicht im Export ist; auf 30 zurückgesetzt wie beim Löschen des Entwurfs";

    /// <summary>Zählung «order-links»: freigegebene Rückmeldungen ohne Ist-Zeilen.</summary>
    public const string ReportsWithoutRowsReleasedCount = "Rückmeldung ohne Ist-Zeilen nicht übernommener Rechnung von 35 auf 30 freigegeben";

    /// <summary>Zählung «order-report-links»: freigegebene Rückmeldungen mit Ist-Zeilen.</summary>
    public const string ReportsReleasedCount = "Rückmeldung nicht übernommener Rechnung von 35 auf 30 freigegeben";

    private const int BlockSize = 5000;

    /// <summary>
    /// Die Rechnung des Altsystems ist nicht übernommen und war dort ein Entwurf, gelöscht oder fehlt im
    /// Export: Was an ihr im Status 35 hängt, wird frei. Ohne Export der Rechnungen (<paramref name="states"/>
    /// leer) nie.
    /// </summary>
    public static bool IsUnimportedDraft(
        int legacyInvoiceId,
        IReadOnlyDictionary<int, Guid> invoices,
        IReadOnlyDictionary<int, LegacyInvoiceState>? states)
    {
        ArgumentNullException.ThrowIfNull(invoices);
        if (legacyInvoiceId <= 0 || states is null || invoices.ContainsKey(legacyInvoiceId))
        {
            return false;
        }

        return !states.TryGetValue(legacyInvoiceId, out var state) || state.IsDeleted || state.IsDraft;
    }

    /// <summary>
    /// «order-report-links»: Die Rückmeldung steht auf 35, und keine ihrer Ist-Zeilen hängt an einer
    /// Rechnung. Aufzurufen für Rückmeldungen mit einer Ist-Zeile eines nicht übernommenen Entwurfs
    /// (<see cref="IsUnimportedDraft"/>); ihr Status stammt dann von diesem Entwurf. Hängt eine Ist-Zeile
    /// an einer übernommenen Rechnung, bleibt die Rückmeldung (diese Rechnung gibt sie im Nachbau frei).
    /// </summary>
    public static bool CanReleaseReport(OrderTaskReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return !report.IsDeleted
            && report.Status == OrderStatusRules.InvoiceCaptured
            && report.Resources.Where(row => !row.IsDeleted).All(row => row.InvoiceId is null);
    }

    /// <summary>
    /// «order-links»: Rückmeldung ohne Ist-Zeilen im Status 35 einer Etappe, deren Position an einem nicht
    /// übernommenen Entwurf hing, und die keine Position im Status 35 an einer übernommenen Rechnung hat
    /// (<paramref name="heldTasks"/>). Rückmeldungen mit Ist-Zeilen entscheidet «order-report-links» nach
    /// dem Rechnungsbezug ihrer Zeilen.
    /// </summary>
    public static bool CanReleaseReportWithoutRows(OrderTaskReport report, IReadOnlySet<OrderTaskId> heldTasks)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(heldTasks);
        return CanReleaseReport(report) && !report.HasReportedRows && !heldTasks.Contains(report.TaskId);
    }

    /// <summary>Befund je Rechnung des Altsystems, damit der Bericht die Zeilen jedes Entwurfs einzeln nennt.</summary>
    public static string PerInvoice(string finding, int legacyInvoiceId) =>
        string.Create(CultureInfo.InvariantCulture, $"{finding} (Rechnung intInvoiceID {legacyInvoiceId})");

    /// <summary>
    /// Folge für eine Zeile, deren Rechnung nicht übernommen ist und die nicht freigegeben wird (wie bei
    /// <see cref="Decide"/>). Ohne Export der Rechnungen <see cref="Unknown"/>.
    /// </summary>
    public static string Consequence(int legacyInvoiceId, IReadOnlyDictionary<int, LegacyInvoiceState>? states)
    {
        if (states is null)
        {
            return Unknown;
        }

        if (!states.TryGetValue(legacyInvoiceId, out var state))
        {
            return Missing;
        }

        return state.IsDeleted ? Deleted : NotImported;
    }

    /// <summary>Entscheidet für eine Position ohne Rechnungsbezug, deren Zeile im Altsystem auf eine Rechnung verweist.</summary>
    /// <param name="positionStatus">Status der Position im neuen System.</param>
    /// <param name="legacyInvoiceId">Verweis der Zeile (<c>tblOrderDetail.intInvoiceID</c>), grösser 0.</param>
    /// <param name="invoices">Übernommene, nicht gelöschte Rechnungen nach altem Schlüssel.</param>
    /// <param name="states">Stand der Rechnungen im Altsystem; <c>null</c>, wenn der Export fehlt (dann wird nichts freigegeben).</param>
    public static OrderInvoiceLinkDecision Decide(
        int positionStatus,
        int legacyInvoiceId,
        IReadOnlyDictionary<int, Guid> invoices,
        IReadOnlyDictionary<int, LegacyInvoiceState>? states)
    {
        ArgumentNullException.ThrowIfNull(invoices);
        LegacyInvoiceState state = default;
        var isKnown = states is not null && states.TryGetValue(legacyInvoiceId, out state);
        if (invoices.TryGetValue(legacyInvoiceId, out var invoiceId))
        {
            // Ein früher freigegebener Entwurf ist inzwischen übernommen: wieder besetzen wie beim Speichern im Original.
            var status = isKnown && state.IsDraft && !state.IsDeleted && positionStatus == OrderStatusRules.Reported
                ? OrderStatusRules.InvoiceCaptured
                : positionStatus;
            return new OrderInvoiceLinkDecision(OrderInvoiceLinkAction.Link, invoiceId, status, null);
        }

        if (states is null)
        {
            return new OrderInvoiceLinkDecision(OrderInvoiceLinkAction.Keep, null, positionStatus, Unknown);
        }

        if (positionStatus == OrderStatusRules.InvoiceCaptured && (!isKnown || state.IsDeleted || state.IsDraft))
        {
            var finding = !isKnown ? ReleasedMissing : state.IsDeleted ? ReleasedDeleted : ReleasedDraft;
            return new OrderInvoiceLinkDecision(OrderInvoiceLinkAction.Release, null, OrderStatusRules.Reported, finding);
        }

        return new OrderInvoiceLinkDecision(OrderInvoiceLinkAction.Keep, null, positionStatus, Consequence(legacyInvoiceId, states));
    }

    /// <summary>Ein Stand aus einer Zeile von <c>tblInvoice.json</c>.</summary>
    public static (int Id, LegacyInvoiceState State) ParseState(JsonElement row)
    {
        var number = InvoiceLegacyValues.Number(OrderJson.Int(row, "intInvoiceNo"));
        var (status, _) = InvoiceLegacyValues.Status(OrderJson.NullableInt(row, "intStatus"), number is not null);
        return (LegacyJson.ReadRequiredInt(row, "intInvoiceID"), new LegacyInvoiceState(OrderJson.IsDeleted(row), status == InvoiceStatus.Draft));
    }

    /// <summary>
    /// Liest den Stand aller Rechnungen aus <c>tblInvoice.json</c> im Ordner der Exporte (alle Firmen,
    /// auch gelöschte); <c>null</c> mit einem Hinweis im Bericht, wenn die Datei fehlt.
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, LegacyInvoiceState>?> ReadStatesAsync(string directory, OrderImportReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        var path = Path.Combine(directory, InvoiceImport.InvoiceFile);
        if (!File.Exists(path))
        {
            report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Die Datei '{InvoiceImport.InvoiceFile}' fehlt; Positionen und Rückmeldungen nicht übernommener Entwürfe bleiben im Status 35. Den Befehl mit dem Export der Rechnungen wiederholen."));
            return null;
        }

        var states = new Dictionary<int, LegacyInvoiceState>();
        await foreach (var block in OrderRowReader.ReadBlocksAsync(path, ParseState, BlockSize, null, cancellationToken))
        {
            foreach (var (id, state) in block)
            {
                states[id] = state;
            }
        }

        return states;
    }
}
