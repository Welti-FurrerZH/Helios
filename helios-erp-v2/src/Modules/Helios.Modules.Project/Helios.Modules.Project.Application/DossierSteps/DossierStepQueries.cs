using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Application.DossierSteps;

/// <summary>
/// Die Checkliste einer Ebene mit ihren ausgewerteten Schritten (Altsystem:
/// <c>usp_PROJ_InitGetProjectDossier</c> bzw. <c>usp_PROJ_InitGetProjectOrder</c> mit
/// <c>RefreshChecklistRows</c>, <c>xsProjectManager.cs:790-926</c>).
/// </summary>
/// <param name="DossierId">Das Dossier.</param>
/// <param name="DossierOrderId">Verknüpfung des Auftrags; <c>null</c> = die Dossier-Checkliste.</param>
public sealed record ListDossierSteps(Guid DossierId, Guid? DossierOrderId) : IQuery<DossierChecklistDto>;

public sealed class ListDossierStepsValidator : AbstractValidator<ListDossierSteps>
{
    public ListDossierStepsValidator()
    {
        RuleFor(query => query.DossierId).NotEmpty();
        RuleFor(query => query.DossierOrderId).Must(id => id != Guid.Empty);
    }
}

/// <summary>
/// Bezeichnung und Verhalten der Schritte kommen vom Punkt, auch von gelöschten Punkten und
/// gelöschten Checklisten (R-14). Aktion und Bezug nach R-17 und R-18; Papiere (1000 bis 1002)
/// sind noch nicht ausführbar (C-045).
/// </summary>
public sealed class ListDossierStepsHandler(
    IDossierRepository dossiers,
    IDossierStepRepository steps,
    IDossierChecklistPointReader points,
    IProjectChecklistRepository checklists,
    IDossierOrderLinkLookup orderLinks,
    ICurrentUser currentUser)
    : IQueryHandler<ListDossierSteps, DossierChecklistDto>
{
    public async Task<Result<DossierChecklistDto>> Handle(ListDossierSteps query, CancellationToken cancellationToken)
    {
        var permission = DossierStepSupport.EnsurePermission(currentUser, DossierPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var dossier = await dossiers.GetByIdAsync(DossierId.From(query.DossierId), cancellationToken);
        if (dossier is null)
        {
            return Result.Fail<DossierChecklistDto>(DossierStepSupport.DossierNotFound(query.DossierId));
        }

        DossierOrderId? linkId = null;
        DossierOrderLinkInfo? link = null;
        if (query.DossierOrderId is { } dossierOrderId)
        {
            linkId = DossierOrderId.From(dossierOrderId);
            link = await orderLinks.FindAsync(linkId.Value, cancellationToken);
            if (link is null || link.DossierId != dossier.Id)
            {
                return Result.Fail<DossierChecklistDto>(DossierStepSupport.OrderLinkNotFound(dossierOrderId));
            }
        }

        var checklistId = link is null ? dossier.ChecklistId : link.ChecklistId;
        var (checklistName, isChecklistDeleted) = await DescribeChecklistAsync(checklistId, cancellationToken);

        var level = await steps.ListAsync(dossier.Id, linkId, cancellationToken);
        var evaluated = DossierStepSupport.Evaluate(
            level,
            await points.FindAsync(level.Select(step => step.ChecklistStepId).Distinct().ToList(), cancellationToken));

        var isOrderStep = link is not null;
        var rows = evaluated
            .Select(entry => ToDto(entry, isOrderStep, dossier, link))
            .ToList();

        var isReadOnly = !currentUser.HasPermission(DossierPermissions.Edit) || !dossier.IsActive;
        return Result.Ok(new DossierChecklistDto(
            dossier.Id.Value,
            query.DossierOrderId,
            checklistId,
            checklistName,
            isChecklistDeleted,
            isReadOnly,
            rows));
    }

    private async Task<(string Name, bool IsDeleted)> DescribeChecklistAsync(Guid? checklistId, CancellationToken cancellationToken)
    {
        if (checklistId is not { } id)
        {
            return (string.Empty, false);
        }

        // Auch eine gelöschte Checkliste wird beschriftet: Dossiers verweisen weiterhin darauf.
        var checklist = await checklists.FindIncludingDeletedAsync(ProjectChecklistId.From(id), cancellationToken);
        return checklist is null ? (string.Empty, true) : (checklist.Name, checklist.IsDeleted);
    }

    private static DossierStepDto ToDto(EvaluatedStep entry, bool isOrderStep, Dossier dossier, DossierOrderLinkInfo? link)
    {
        var (step, point, _, state) = entry;
        var action = ChecklistStepActions.FromContextType(point.ContextType);
        var referenceId = ChecklistStepActions.ResolveReference(
            point.ReferenceContextType,
            isOrderStep,
            dossier.QuotationId,
            link?.OrderId);

        // Spalte «Nr.» der Dossier-Checkliste: die Nummer der Offerte (usp_PROJ_GetProjectDetail.sql:77-81).
        var referenceNumber = !isOrderStep
            && referenceId is not null
            && point.ReferenceContextType == ChecklistStepContexts.Quotation
            && !string.IsNullOrEmpty(dossier.QuotationNumber)
                ? dossier.QuotationNumber
                : null;

        // Benutzer und Zeit zeigt die Maske nur, solange der Schritt gekennzeichnet ist (PM:910-922).
        var isMarked = step.IsDone || step.IsNotNeeded;
        return new DossierStepDto(
            step.Id.Value,
            point.Id.Value,
            point.SortOrder,
            point.Name,
            point.IsRequired,
            point.IsUserInput,
            step.IsDone,
            step.IsNotNeeded,
            state.CanSetDone,
            state.IsActionEnabled && ChecklistStepActions.IsRunnable(action, point.ReferenceContextType, referenceId),
            point.ContextType,
            point.ReferenceContextType,
            action,
            referenceId,
            referenceNumber,
            point.TextDocumentId,
            isMarked ? step.MarkedBy : null,
            isMarked ? step.MarkedAt : null,
            point.IsDeleted,
            step.Version);
    }
}
