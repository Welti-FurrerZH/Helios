using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Trägt in die übernommenen Dossiers die Verweise auf Aufträge und Offerten nach, sobald diese
/// übernommen sind (Befehl <c>dossier-links</c>; Entwurf Dossier 7; Vertrag 6, Welle 4: nach «orders»
/// bis «order-number-counters», vor «order-links»).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Aufträge: Jede übernommene Verknüpfung ohne Auftrag erhält ihn über die alte Nummer
/// (<see cref="DossierOrder.LinkOrder"/>). Führen mehrere Verknüpfungen denselben Auftrag, erhält ihn
/// die im Dossier des Auftrags, sonst die mit dem kleinsten Schlüssel; die übrigen werden gelöscht
/// (je Auftrag eine Verknüpfung). Verknüpfungen, deren Auftrag im neuen System gelöscht ist oder laut
/// <c>tblOrder.json</c> (Export des Befehls «orders») im Altsystem gelöscht ist oder fehlt, werden samt
/// ihren Schritten als gelöscht markiert (F-04). Ein noch nicht übernommener Auftrag bleibt offen.
/// </item>
/// <item>
/// Offerten: Jedes Dossier mit alter Offertnummer und ohne Offerte erhält sie samt Nummer
/// (<see cref="Dossier.LinkQuotation"/>). <c>tblQuotation.json</c> (Export des Befehls «offers») sagt im
/// Bericht, ob eine fehlende Offerte im Altsystem gelöscht ist oder nur nicht übernommen.
/// </item>
/// <item>
/// Liest kein eigenes Export: <c>tblOrder.json</c> und <c>tblQuotation.json</c> liefern die Befehle
/// «orders» und «offers». Fehlen sie, wird nichts wegen eines fehlenden Ziels gelöscht.
/// </item>
/// <item>Füllt nur leere Verweise; wiederholbar. Der Bericht nennt nur alte Schlüssel.</item>
/// </list>
/// </remarks>
public static class DossierLinkImport
{
    public const string Command = "dossier-links";

    /// <summary>Verknüpfungen bzw. Dossiers je gespeichertem Block.</summary>
    public const int BlockSize = 2000;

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
        return DossierImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<DossierImportReport> ImportAsync(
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
        var (legacyCompanyId, linked) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new DossierImportReport { Command = Command, DryRun = dryRun, LegacyCompanyId = legacyCompanyId };
        if (!linked)
        {
            report.Issues.Add($"An der Firma des Mandanten steht keine Firma des Altsystems; übernommen wird Firma {legacyCompanyId}.");
        }

        var context = services.GetRequiredService<ProjectDbContext>();

        // Teil 1: Aufträge der Verknüpfungen.
        var orderRun = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report.AddPart("tblOrder (Schlüssel) → Aufträge im Dossier"));
        var orders = await DossierImportLookups.OrdersAsync(services.GetRequiredService<OrderDbContext>(), tenantId, cancellationToken);
        if (orders.Count == 0)
        {
            orderRun.Report.Issues.Add(
                "Im neuen System gibt es noch keine übernommenen Aufträge; der Teil «Aufträge» entfällt, nichts wurde gelöscht. Zuerst den Befehl «orders» ausführen.");
        }
        else
        {
            var orderPath = DossierImportRunner.OptionalFile(directory, OrderImport.SourceFileName);
            if (orderPath is null)
            {
                orderRun.Report.Issues.Add(
                    $"Die Datei '{OrderImport.SourceFileName}' (Export des Befehls «orders») fehlt: Fehlende Aufträge bleiben offen; gelöscht werden nur " +
                    "Verknüpfungen, deren Auftrag im neuen System gelöscht ist.");
            }

            var legacyOrders = await DossierImportRunner.ReadKeysAsync(orderPath, LegacyKeyRow.ParseOrder, cancellationToken);
            orderRun.Report.SourceRows += legacyOrders?.Count ?? 0;
            await new DossierOrderLinker(orderRun, context, orders, legacyOrders).RunAsync(cancellationToken);
        }

        orderRun.Finish();

        // Teil 2: Offerten der Dossiers.
        var quotationRun = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report.AddPart("tblQuotation (Schlüssel) → Offerte des Dossiers"));
        var offers = await DossierImportLookups.OffersAsync(services.GetRequiredService<QuotationDbContext>(), tenantId, cancellationToken);
        var quotationPath = DossierImportRunner.OptionalFile(directory, OfferImport.OfferFile);
        if (quotationPath is null)
        {
            quotationRun.Report.Issues.Add(
                $"Die Datei '{OfferImport.OfferFile}' (Export des Befehls «offers») fehlt: Der Bericht unterscheidet nicht, ob eine fehlende Offerte im Altsystem gelöscht ist.");
        }

        var legacyQuotations = await DossierImportRunner.ReadKeysAsync(quotationPath, LegacyKeyRow.ParseQuotation, cancellationToken);
        quotationRun.Report.SourceRows += legacyQuotations?.Count ?? 0;
        await new DossierQuotationLinker(quotationRun, context, offers, legacyQuotations).RunAsync(cancellationToken);
        quotationRun.Finish();

        return report;
    }

    /// <summary>Speichert einen Block (ausser im Probelauf) und leert die Verfolgung.</summary>
    internal static async Task SaveAsync(OrderImportRun run, ProjectDbContext context, CancellationToken cancellationToken)
    {
        if (!run.DryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        context.ChangeTracker.Clear();
        run.Report.Batches++;
    }
}

/// <summary>Trägt die Aufträge der Verknüpfungen nach und löscht Verknüpfungen ohne lebenden Auftrag (F-04).</summary>
internal sealed class DossierOrderLinker(
    OrderImportRun run,
    ProjectDbContext context,
    IReadOnlyDictionary<int, DossierOrderTarget> orders,
    IReadOnlyDictionary<int, LegacyKeyRow>? legacyOrders)
{
    private const string Column = "intProjectDID";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var links = await context.Set<DossierOrder>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(link => link.TenantId == run.TenantId && !link.IsDeleted)
            .Select(link => new { link.Id, link.LegacyId, link.DossierId, link.OrderId, link.OrderLegacyId })
            .ToListAsync(cancellationToken);

        var ordersById = new Dictionary<Guid, DossierOrderTarget>(orders.Count);
        foreach (var order in orders.Values)
        {
            ordersById.TryAdd(order.Id, order);
        }

        var linkedOrders = links.Where(link => link.OrderId is not null).Select(link => link.OrderId!.Value).ToHashSet();
        var changes = new List<DossierLinkChange>();

        // a) Übernommene Verknüpfungen, deren Auftrag inzwischen im neuen System gelöscht ist.
        foreach (var link in links.Where(link => link.LegacyId is not null && link.OrderId is not null))
        {
            if (ordersById.TryGetValue(link.OrderId!.Value, out var order) && order.IsDeleted)
            {
                changes.Add(new DossierLinkChange(link.Id.Value, link.LegacyId!.Value, null));
                run.Findings.Add("Auftrag im neuen System gelöscht; Verknüpfung und ihre Schritte als gelöscht markiert (F-04)", Column, link.LegacyId.Value);
            }
        }

        // b) Übernommene Verknüpfungen ohne Auftrag, je alter Auftragsnummer.
        var open = links
            .Where(link => link.OrderId is null && link.OrderLegacyId is not null)
            .GroupBy(link => link.OrderLegacyId!.Value)
            .OrderBy(group => group.Key);
        foreach (var group in open)
        {
            orders.TryGetValue(group.Key, out var order);
            var state = DossierLegacyMapping.StateOf(legacyOrders, group.Key, run.LegacyCompanyId);
            var action = DossierLegacyMapping.DecideOrderLink(order, state, order is not null && linkedOrders.Contains(order.Id));
            var candidates = group
                .Select(link => new DossierLinkCandidate(link.Id.Value, link.LegacyId ?? 0, link.DossierId.Value))
                .ToList();

            if (action == DossierOrderLinkAction.Link)
            {
                var chosen = DossierLegacyMapping.ChooseLink(candidates, order!.DossierId);
                foreach (var candidate in candidates)
                {
                    if (candidate.LinkId != chosen.LinkId)
                    {
                        changes.Add(new DossierLinkChange(candidate.LinkId, candidate.LegacyId, null));
                        run.Findings.Add("weitere Verknüpfung desselben Auftrags; samt Schritten als gelöscht markiert (je Auftrag eine Verknüpfung, Entwurf 3.7)", Column, candidate.LegacyId);
                        continue;
                    }

                    changes.Add(new DossierLinkChange(candidate.LinkId, candidate.LegacyId, order.Id));
                    if (order.DossierId is { } dossierId && dossierId != candidate.DossierId)
                    {
                        run.Findings.Add(
                            "Auftrag liegt in einem anderen Dossier als seine Verknüpfung (Dossier des Auftrags massgebend); Auftrag eingetragen, nicht verschoben",
                            Column,
                            candidate.LegacyId);
                    }
                }

                linkedOrders.Add(order.Id);
                continue;
            }

            foreach (var candidate in candidates)
            {
                switch (action)
                {
                    case DossierOrderLinkAction.KeepOpen:
                        run.Findings.Missing("intDataID", "Auftrag", OpenReason(state), group.Key, Column, candidate.LegacyId);
                        break;

                    case DossierOrderLinkAction.DeleteOrderDeleted:
                        changes.Add(new DossierLinkChange(candidate.LinkId, candidate.LegacyId, null));
                        run.Findings.Add("Auftrag im neuen System gelöscht; Verknüpfung und ihre Schritte als gelöscht markiert (F-04)", Column, candidate.LegacyId);
                        break;

                    case DossierOrderLinkAction.DeleteOrderMissing:
                        changes.Add(new DossierLinkChange(candidate.LinkId, candidate.LegacyId, null));
                        run.Findings.Add(
                            state == LegacyRecordState.Deleted
                                ? "Auftrag im Altsystem gelöscht; Verknüpfung und ihre Schritte als gelöscht markiert (F-04)"
                                : "Auftrag fehlt im Altsystem (nicht in tblOrder.json); Verknüpfung und ihre Schritte als gelöscht markiert (F-04)",
                            Column,
                            candidate.LegacyId);
                        break;

                    case DossierOrderLinkAction.DeleteDuplicate:
                        changes.Add(new DossierLinkChange(candidate.LinkId, candidate.LegacyId, null));
                        run.Findings.Add("Auftrag führt bereits eine andere Verknüpfung; samt Schritten als gelöscht markiert (je Auftrag eine Verknüpfung)", Column, candidate.LegacyId);
                        break;
                }
            }
        }

        await ApplyAsync(changes, cancellationToken);
    }

    private static string OpenReason(LegacyRecordState state) => state switch
    {
        LegacyRecordState.Active => "noch ohne Auftrag (Auftrag noch nicht übernommen; ein späterer Lauf trägt ihn nach)",
        LegacyRecordState.OtherCompany => "noch ohne Auftrag (Auftrag gehört im Altsystem einer anderen Firma)",
        _ => "noch ohne Auftrag (nicht übernommen; ohne tblOrder.json nicht prüfbar)",
    };

    private async Task ApplyAsync(IReadOnlyList<DossierLinkChange> changes, CancellationToken cancellationToken)
    {
        var linked = 0;
        var deleted = 0;
        var stepsDeleted = 0;
        foreach (var chunk in changes.Chunk(DossierLinkImport.BlockSize))
        {
            var ids = chunk.Select(change => DossierOrderId.From(change.LinkId)).ToList();
            var tracked = (await context.Set<DossierOrder>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(link => ids.Contains(link.Id))
                    .ToListAsync(cancellationToken))
                .ToDictionary(link => link.Id.Value);

            var removed = chunk
                .Where(change => change.OrderId is null)
                .Select(change => (DossierOrderId?)DossierOrderId.From(change.LinkId))
                .ToList();
            List<DossierStep> steps = removed.Count == 0
                ? []
                : await context.Set<DossierStep>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(step => !step.IsDeleted && removed.Contains(step.DossierOrderId))
                    .ToListAsync(cancellationToken);

            foreach (var change in chunk)
            {
                if (!tracked.TryGetValue(change.LinkId, out var link) || link.IsDeleted)
                {
                    continue;
                }

                if (change.OrderId is not { } orderId)
                {
                    link.MarkDeleted(run.Now, ImportUser.Name);
                    deleted++;
                    continue;
                }

                try
                {
                    link.LinkOrder(orderId);
                    linked++;
                }
                catch (DomainException exception)
                {
                    run.Report.Failed++;
                    run.Findings.Add($"Auftrag nicht nachgetragen: {exception.Message}", Column, change.LegacyId);
                }
            }

            foreach (var step in steps)
            {
                step.MarkDeleted(run.Now, ImportUser.Name);
                stepsDeleted++;
            }

            await DossierLinkImport.SaveAsync(run, context, cancellationToken);
        }

        run.Report.Count("Auftrag nachgetragen (OrderId)", linked);
        run.Report.Count("Verknüpfung als gelöscht markiert", deleted);
        run.Report.Count("Schritt einer gelöschten Verknüpfung als gelöscht markiert", stepsDeleted);
        run.Report.Updated += linked;
        run.Report.MarkedDeleted += deleted;
    }
}

/// <summary>Eine Änderung an einer Verknüpfung: Auftrag eintragen oder (ohne Auftrag) löschen.</summary>
/// <param name="LinkId">Id der Verknüpfung.</param>
/// <param name="LegacyId"><c>intProjectDID</c> für den Bericht (0 für eine im neuen System angelegte).</param>
/// <param name="OrderId">Der einzutragende Auftrag; <c>null</c> = Verknüpfung und Schritte löschen.</param>
internal sealed record DossierLinkChange(Guid LinkId, int LegacyId, Guid? OrderId);

/// <summary>Trägt die Offerten der übernommenen Dossiers nach.</summary>
internal sealed class DossierQuotationLinker(
    OrderImportRun run,
    ProjectDbContext context,
    IReadOnlyDictionary<int, DossierOfferTarget> offers,
    IReadOnlyDictionary<int, LegacyKeyRow>? legacyQuotations)
{
    private const string Column = "intProjectID";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var open = await context.Set<Dossier>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(dossier => dossier.TenantId == run.TenantId
                && !dossier.IsDeleted
                && dossier.QuotationId == null
                && dossier.QuotationLegacyId != null)
            .Select(dossier => new { dossier.Id, dossier.LegacyId, QuotationLegacyId = dossier.QuotationLegacyId!.Value })
            .ToListAsync(cancellationToken);

        var toLink = new List<(Guid DossierId, int LegacyId, DossierOfferTarget Offer)>();
        foreach (var dossier in open.OrderBy(dossier => dossier.LegacyId))
        {
            var legacyId = dossier.LegacyId ?? 0;
            offers.TryGetValue(dossier.QuotationLegacyId, out var offer);
            var state = DossierLegacyMapping.StateOf(legacyQuotations, dossier.QuotationLegacyId, run.LegacyCompanyId);
            switch (DossierLegacyMapping.DecideQuotationLink(offer is not null, state))
            {
                case DossierQuotationLinkAction.Link:
                    toLink.Add((dossier.Id.Value, legacyId, offer!));
                    break;

                case DossierQuotationLinkAction.KeepOpen:
                    run.Findings.Missing(
                        "intQuotationID",
                        "Offerte",
                        state == LegacyRecordState.Unknown
                            ? "noch ohne Offerte (nicht übernommen; ohne tblQuotation.json nicht prüfbar)"
                            : "noch ohne Offerte (nicht übernommen, z. B. älter als «offers --from-year»; ein späterer Lauf trägt sie nach)",
                        dossier.QuotationLegacyId,
                        Column,
                        legacyId);
                    break;

                case DossierQuotationLinkAction.LegacyDeleted:
                    run.Findings.Missing("intQuotationID", "Offerte", "bleibt ohne Offerte (im Altsystem gelöscht)", dossier.QuotationLegacyId, Column, legacyId);
                    break;

                case DossierQuotationLinkAction.LegacyMissing:
                    run.Findings.Missing(
                        "intQuotationID", "Offerte", "bleibt ohne Offerte (fehlt im Altsystem oder gehört einer anderen Firma)", dossier.QuotationLegacyId, Column, legacyId);
                    break;
            }
        }

        var linked = 0;
        foreach (var chunk in toLink.Chunk(DossierLinkImport.BlockSize))
        {
            var ids = chunk.Select(entry => DossierId.From(entry.DossierId)).ToList();
            var tracked = (await context.Set<Dossier>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(dossier => ids.Contains(dossier.Id))
                    .ToListAsync(cancellationToken))
                .ToDictionary(dossier => dossier.Id.Value);

            foreach (var (dossierId, legacyId, offer) in chunk)
            {
                if (!tracked.TryGetValue(dossierId, out var dossier) || dossier.QuotationId is not null)
                {
                    continue;
                }

                try
                {
                    dossier.LinkQuotation(offer.Id, offer.Number);
                    linked++;
                }
                catch (DomainException exception)
                {
                    run.Report.Failed++;
                    run.Findings.Add($"Offerte nicht nachgetragen: {exception.Message}", Column, legacyId);
                }
            }

            await DossierLinkImport.SaveAsync(run, context, cancellationToken);
        }

        run.Report.Count("Offerte nachgetragen (QuotationId, QuotationNumber)", linked);
        run.Report.Updated += linked;
    }
}
