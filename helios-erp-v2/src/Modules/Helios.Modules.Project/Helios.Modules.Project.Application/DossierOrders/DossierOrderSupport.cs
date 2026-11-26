using System.Globalization;
using FluentResults;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Application.DossierOrders;

/// <summary>Gemeinsame Prüfungen, Meldungen und Schritte der Befehle «Aufträge im Dossier».</summary>
internal static class DossierOrderSupport
{
    public const string DossierLockedRule = "project.dossier_order.dossier_locked";
    public const string TargetLockedRule = "project.dossier_order.target_locked";
    public const string CustomerBlockedRule = "project.dossier_order.customer_blocked";
    public const string ChecklistDeletedRule = "project.dossier_order.checklist_deleted";
    public const string ChecklistNotForOrderRule = "project.dossier_order.checklist_not_for_order";
    public const string ChecklistBranchMismatchRule = "project.dossier_order.checklist_branch_mismatch";
    public const string ChecklistNotLinkedRule = "project.dossier_order.checklist_not_linked";
    public const string TransferSameDossierRule = "project.dossier_order.transfer_same_dossier";

    /// <summary>Höchstzahl der Aufträge je Transfer oder Umhängen (wie die gebündelten Abfragen, Vertrag K-6).</summary>
    public const int MaxOrderIds = 200;

    public static BusinessRuleError GatewayUnavailable() => IntegrationErrors.Unavailable(UnavailableDossierOrderGateway.PortName);

    public static NotFoundError OrderNotInDossier(Guid orderId) => new("Auftrag im Dossier", orderId);

    public static NotFoundError ChecklistNotFound(Guid checklistId) => new("Projektcheckliste", checklistId);

    /// <summary>
    /// R-24: Die Auftragsleiste ist gesperrt, wenn das Dossier inaktiv oder abgeschlossen ist
    /// (Abschlussdatum vor heute; eine Regel für alle Masken, A-Dos-09).
    /// </summary>
    /// <returns>Der Fehler; <c>null</c>, wenn das Dossier offen ist.</returns>
    public static IError? CheckLock(Dossier dossier, DateOnly today)
    {
        if (!dossier.IsLockedOn(today))
        {
            return null;
        }

        return dossier.IsActive
            ? DossierSupport.Rule(
                DossierLockedRule,
                $"Das Dossier ist abgeschlossen (Abschlussdatum {Format(dossier.ClosingDate)}); darin lassen sich keine Aufträge mehr hinzufügen, kopieren, löschen oder verschieben.")
            : DossierSupport.Rule(
                DossierLockedRule,
                "Das Dossier ist inaktiv; darin lassen sich keine Aufträge hinzufügen, kopieren, löschen oder verschieben.");
    }

    /// <summary>R-24: Ein gesperrter Kunde sperrt die Auftragsleiste (<c>xsProjectManager.cs:534-559</c>).</summary>
    /// <returns>Der Fehler; <c>null</c>, wenn der Kunde nicht gesperrt ist oder das Dossier (Altdaten) keinen trägt.</returns>
    public static async Task<IError?> CheckCustomerAsync(
        IDossierCustomerReader customers,
        Dossier dossier,
        CancellationToken cancellationToken)
    {
        if (dossier.CustomerId is not { } customerId)
        {
            return null;
        }

        if (!customers.IsAvailable)
        {
            return IntegrationErrors.Unavailable(DossierSupport.CustomerReaderPort);
        }

        var customer = await customers.FindAsync(customerId, cancellationToken);
        return customer is { IsBlocked: true }
            ? DossierSupport.Rule(
                CustomerBlockedRule,
                "Der Kunde des Dossiers ist gesperrt; Aufträge lassen sich erst wieder bearbeiten, wenn die Sperre aufgehoben ist.")
            : null;
    }

    /// <summary>
    /// Lädt das Dossier und prüft die Sperre der Auftragsleiste (R-24): Dossier offen und, wenn
    /// verlangt, Kunde nicht gesperrt.
    /// </summary>
    public static async Task<Result<Dossier>> LoadOpenDossierAsync(
        IDossierRepository dossiers,
        IDossierCustomerReader? customers,
        Guid dossierId,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        var dossier = await dossiers.GetByIdAsync(DossierId.From(dossierId), cancellationToken);
        if (dossier is null)
        {
            return Result.Fail<Dossier>(DossierSupport.DossierNotFound(dossierId));
        }

        if (CheckLock(dossier, today) is { } locked)
        {
            return Result.Fail<Dossier>(locked);
        }

        if (customers is not null && await CheckCustomerAsync(customers, dossier, cancellationToken) is { } blocked)
        {
            return Result.Fail<Dossier>(blocked);
        }

        return Result.Ok(dossier);
    }

    /// <summary>R-11 für Aufträge: Checkliste nicht gelöscht, ohne «Projekt», Sparte des Dossiers (<c>xsProjectManager.cs:2090-2103</c>).</summary>
    /// <returns>Der Fehler; <c>null</c>, wenn die Checkliste passt.</returns>
    public static async Task<IError?> CheckOrderChecklistAsync(
        IProjectChecklistRepository checklists,
        Dossier dossier,
        Guid checklistId,
        CancellationToken cancellationToken)
    {
        var checklist = await checklists.FindIncludingDeletedAsync(ProjectChecklistId.From(checklistId), cancellationToken);
        if (checklist is null)
        {
            return ChecklistNotFound(checklistId);
        }

        if (checklist.IsDeleted)
        {
            return DossierSupport.Rule(ChecklistDeletedRule, "Die gewählte Checkliste ist gelöscht und lässt sich nicht mehr zuweisen.");
        }

        if (checklist.IsProject)
        {
            return DossierSupport.Rule(
                ChecklistNotForOrderRule,
                "Als Auftrags-Checkliste lässt sich nur eine Checkliste ohne «Projekt» wählen.");
        }

        return checklist.BranchId != dossier.BranchId
            ? DossierSupport.Rule(ChecklistBranchMismatchRule, "Die Checkliste gehört nicht zur Sparte des Dossiers.")
            : null;
    }

    /// <summary>Die nicht gelöschten Aufträge des Dossiers laut Auftrag (Wahrheit, Vertrag 1.4), jeder einmal.</summary>
    public static async Task<Result<IReadOnlyList<DossierOrderSummary>>> ListLiveOrdersAsync(
        IDossierOrderGateway gateway,
        DossierId dossierId,
        CancellationToken cancellationToken)
    {
        var listed = await gateway.ListAsync(dossierId.Value, cancellationToken);
        if (listed.IsFailed)
        {
            return Result.Fail<IReadOnlyList<DossierOrderSummary>>(listed.Errors);
        }

        IReadOnlyList<DossierOrderSummary> live = listed.Value
            .Where(order => !order.IsDeleted)
            .GroupBy(order => order.OrderId)
            .Select(group => group.First())
            .ToList();
        return Result.Ok(live);
    }

    /// <summary>
    /// Verknüpft einen soeben entstandenen Auftrag mit dem Dossier und legt die Schritte seiner
    /// Checkliste an (Vertrag 1.5, Schritt 7). Gespeichert wird mit dem Befehl.
    /// </summary>
    public static async Task<Result<DossierOrder>> LinkNewOrderAsync(
        IDossierOrderRepository links,
        IDossierStepService steps,
        Dossier dossier,
        Guid orderId,
        Guid checklistId,
        CancellationToken cancellationToken)
    {
        DossierOrder link;
        try
        {
            link = DossierOrder.Create(DossierOrderId.New(), dossier.Id, orderId, checklistId);
        }
        catch (DomainException exception)
        {
            return Result.Fail<DossierOrder>(BusinessRuleError.FromException(exception));
        }

        await links.AddAsync(link, cancellationToken);
        var reset = await steps.ResetAsync(dossier.Id, link.Id, checklistId, cancellationToken);
        return reset.IsFailed ? Result.Fail<DossierOrder>(reset.Errors) : Result.Ok(link);
    }

    /// <summary>
    /// Meldung, wenn der Auftrag beim Anbieter entstanden ist, die eigene Verknüpfung aber nicht
    /// (Vertrag 1.2 S-6): Der Auftrag erscheint «ohne Checkliste».
    /// </summary>
    public static Result<Guid> OrderCreatedWithoutLink(IEnumerable<IError> causes) =>
        Result.Fail<Guid>(DossierSupport.Rule(
                ChecklistNotLinkedRule,
                "Der Auftrag ist angelegt, seine Checkliste aber nicht. Er erscheint «ohne Checkliste»; die Checkliste lässt sich nachtragen."))
            .WithErrors(causes);

    /// <summary>
    /// Hängt die Verknüpfungen dieser Aufträge samt Schritten ins Zieldossier um (R-23). Aufträge
    /// ohne Verknüpfung bleiben ohne; eine Verknüpfung, die schon dort liegt, bleibt unverändert.
    /// </summary>
    public static async Task<Result> MoveLinksAsync(
        IDossierOrderRepository links,
        IDossierStepService steps,
        IReadOnlyCollection<Guid> orderIds,
        DossierId targetDossierId,
        CancellationToken cancellationToken)
    {
        var found = await links.ListByOrdersAsync(orderIds, cancellationToken);
        if (found.Count == 0)
        {
            return Result.Ok();
        }

        try
        {
            foreach (var link in found.Where(link => link.DossierId != targetDossierId))
            {
                link.MoveTo(targetDossierId);
                links.Update(link);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        await steps.MoveAsync(found.Select(link => link.Id).ToList(), targetDossierId, cancellationToken);
        return Result.Ok();
    }

    /// <summary>Löscht die Verknüpfung eines Auftrags samt Schritten (Soft Delete, R-22); ohne Verknüpfung geschieht nichts.</summary>
    public static async Task RemoveLinkAsync(
        IDossierOrderRepository links,
        IDossierStepService steps,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var link = await links.FindByOrderAsync(orderId, cancellationToken);
        if (link is null)
        {
            return;
        }

        await steps.RemoveAsync([link.Id], cancellationToken);
        links.Remove(link);
    }

    private static string Format(DateOnly? date) =>
        date?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? string.Empty;
}
