using FluentResults;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Application.DossierSteps;

/// <summary>
/// Legt die Schritte einer Ebene an, hängt sie um oder entfernt sie (Entwurf 8.3). Aufrufer sind
/// «Checkliste zuweisen» (dieses Paket) und die Befehle der Aufträge im Dossier (Paket 3:
/// Hinzufügen, Kopieren, Checkliste nachtragen, Transfer, Löschen).
/// </summary>
/// <remarks>
/// Der Dienst prüft nur, was die Schritte selbst betrifft. Ob das Dossier oder die Verknüpfung
/// existiert, aktiv ist und ob die Checkliste zur Ebene passt (R-10, R-11), prüft der Aufrufer.
/// Gespeichert wird mit dem Befehl des Aufrufers (Unit of Work).
/// </remarks>
public interface IDossierStepService
{
    /// <summary>
    /// Bringt die Schritte einer Ebene auf die Checkliste (R-12, R-13): Schritte, deren Punkt nicht
    /// zu dieser Checkliste gehört, werden gelöscht; je nicht gelöschtem Punkt ohne Schritt entsteht
    /// einer. Bestehende Schritte derselben Checkliste bleiben samt Kennzeichen erhalten, es entstehen
    /// keine Doppel; derselbe Aufruf ein zweites Mal ändert nichts (<see cref="DossierStepPlanner"/>).
    /// </summary>
    /// <param name="dossierId">Das Dossier.</param>
    /// <param name="dossierOrderId">
    /// Verknüpfung des Auftrags; <c>null</c> = die Dossier-Checkliste. Die Schritte der anderen
    /// Ebenen bleiben unberührt (F-04: der Wechsel der Dossier-Checkliste berührt keine Aufträge).
    /// </param>
    /// <param name="checklistId">Die zugewiesene Checkliste; <c>null</c> = keine, dann werden alle Schritte der Ebene gelöscht.</param>
    /// <param name="cancellationToken">Abbruch der Anfrage.</param>
    /// <returns>
    /// Fehler, wenn es die Checkliste nicht gibt (<see cref="NotFoundError"/>) oder sie gelöscht ist;
    /// dann ist nichts geändert.
    /// </returns>
    Task<Result> ResetAsync(DossierId dossierId, DossierOrderId? dossierOrderId, Guid? checklistId, CancellationToken cancellationToken);

    /// <summary>Die Schritte dieser Auftrags-Verknüpfungen wechseln ins Zieldossier (Transfer, R-23).</summary>
    Task MoveAsync(IReadOnlyCollection<DossierOrderId> dossierOrderIds, DossierId targetDossierId, CancellationToken cancellationToken);

    /// <summary>Löscht die Schritte dieser Auftrags-Verknüpfungen (Soft Delete; Auftrag gelöscht, R-22).</summary>
    Task RemoveAsync(IReadOnlyCollection<DossierOrderId> dossierOrderIds, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IDossierStepService"/>
public sealed class DossierStepService(
    IDossierStepRepository steps,
    IProjectChecklistRepository checklists) : IDossierStepService
{
    /// <inheritdoc />
    public async Task<Result> ResetAsync(
        DossierId dossierId,
        DossierOrderId? dossierOrderId,
        Guid? checklistId,
        CancellationToken cancellationToken)
    {
        if (dossierId.IsEmpty || dossierOrderId is { IsEmpty: true })
        {
            return Result.Fail(new BusinessRuleError("Dossier oder Auftrag im Dossier ist ungültig."));
        }

        IReadOnlyList<PlannedChecklistPoint> points = [];
        if (checklistId is { } id)
        {
            if (id == Guid.Empty)
            {
                return Result.Fail(new BusinessRuleError(DossierStepSupport.ChecklistInvalidMessage));
            }

            // Die Punkte kommen mit der Checkliste, auch die gelöschten: Ihre bestehenden Schritte
            // bleiben (R-14), neue entstehen für sie nicht.
            var checklist = await checklists.FindIncludingDeletedAsync(ProjectChecklistId.From(id), cancellationToken);
            if (checklist is null)
            {
                return Result.Fail(DossierStepSupport.ChecklistNotFound(id));
            }

            if (checklist.IsDeleted)
            {
                return Result.Fail(DossierStepSupport.ChecklistDeleted());
            }

            points = checklist.AllStepsInOrder
                .Select(point => new PlannedChecklistPoint(point.Id, point.IsDeleted))
                .ToList();
        }

        var existing = await steps.ListAsync(dossierId, dossierOrderId, cancellationToken);
        var plan = DossierStepPlanner.Plan(
            existing.Select(step => new PlannedExistingStep(step.Id, step.ChecklistStepId, step.IsDone || step.IsNotNeeded)),
            points);

        try
        {
            // Zuerst alle neuen Schritte bilden: Scheitert einer, bleibt alles unverändert.
            var created = plan.PointsToAdd
                .Select(point => DossierStep.Create(DossierStepId.New(), dossierId, dossierOrderId, point))
                .ToList();

            var remove = plan.StepsToRemove.ToHashSet();
            foreach (var step in existing.Where(step => remove.Contains(step.Id)))
            {
                steps.Remove(step);
            }

            foreach (var step in created)
            {
                await steps.AddAsync(step, cancellationToken);
            }

            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }

    /// <inheritdoc />
    public async Task MoveAsync(
        IReadOnlyCollection<DossierOrderId> dossierOrderIds,
        DossierId targetDossierId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dossierOrderIds);
        if (dossierOrderIds.Count == 0)
        {
            return;
        }

        foreach (var step in await steps.ListByOrderLinksAsync(dossierOrderIds, cancellationToken))
        {
            if (step.DossierId != targetDossierId)
            {
                step.MoveTo(targetDossierId);
                steps.Update(step);
            }
        }
    }

    /// <inheritdoc />
    public async Task RemoveAsync(IReadOnlyCollection<DossierOrderId> dossierOrderIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dossierOrderIds);
        if (dossierOrderIds.Count == 0)
        {
            return;
        }

        foreach (var step in await steps.ListByOrderLinksAsync(dossierOrderIds, cancellationToken))
        {
            steps.Remove(step);
        }
    }
}
