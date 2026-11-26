using FluentResults;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Application.Checklists;

// ---------------------------------------------------------------------------
// Abfragen der Maske «Projektcheckliste» (brauchen das Leserecht der Maske)
// ---------------------------------------------------------------------------

/// <summary>
/// Alle Projektchecklisten des Mandanten mit ihren Punkten (Altsystem:
/// <c>usp_PROJ_InitGetProjectChecklist</c>).
/// </summary>
public sealed record ListProjectChecklists : IQuery<IReadOnlyList<ProjectChecklistDto>>;

public sealed class ListProjectChecklistsHandler(
    IProjectChecklistRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListProjectChecklists, IReadOnlyList<ProjectChecklistDto>>
{
    public async Task<Result<IReadOnlyList<ProjectChecklistDto>>> Handle(ListProjectChecklists query, CancellationToken cancellationToken)
    {
        var permission = ProjectChecklistSupport.EnsurePermission(currentUser, ProjectChecklistPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var checklists = await repository.ListAsync(false, cancellationToken);

        IReadOnlyList<ProjectChecklistDto> result = checklists.InListOrder().Select(checklist => checklist.ToDto()).ToList();
        return Result.Ok(result);
    }
}

/// <summary>Eine Projektcheckliste mit ihren Punkten.</summary>
public sealed record GetProjectChecklist(Guid Id) : IQuery<ProjectChecklistDto>;

public sealed class GetProjectChecklistHandler(
    IProjectChecklistRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetProjectChecklist, ProjectChecklistDto>
{
    public async Task<Result<ProjectChecklistDto>> Handle(GetProjectChecklist query, CancellationToken cancellationToken)
    {
        var permission = ProjectChecklistSupport.EnsurePermission(currentUser, ProjectChecklistPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var checklist = await repository.GetByIdAsync(ProjectChecklistId.From(query.Id), cancellationToken);
        return checklist is null
            ? Result.Fail<ProjectChecklistDto>(ProjectChecklistSupport.ChecklistNotFound(query.Id))
            : Result.Ok(checklist.ToDto());
    }
}

// ---------------------------------------------------------------------------
// Checklisten für andere Masken (Dossier, Offerte, Auftrag, Serienrechnung)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Checklisten mit ihren Punkten für andere Masken (Altsystem: <c>usp_PROJ_InitGetProjectChecklist</c>
/// im Context «Project»). Verlangt nur eine Anmeldung: Wer Dossiers bearbeitet, muss die
/// Checklisten sehen, ohne sie verwalten zu dürfen.
/// </summary>
/// <param name="DepartmentId">
/// Nur Checklisten dieses Bereichs und solche ohne Bereich (Altsystem: Filter
/// <c>[intCompDepID] = 0 OR [intCompDepID] = ?</c>); <c>null</c> = alle.
/// </param>
/// <param name="BranchId">Nur Checklisten dieser Sparte und solche ohne Sparte; <c>null</c> = alle.</param>
/// <param name="IsProject">
/// <c>true</c> = nur Checklisten des Dossiers selbst (Auswahl «Checkliste» im Dossier),
/// <c>false</c> = nur die übrigen, <c>null</c> = alle (Auswahl für Offerte und Auftrag).
/// </param>
/// <param name="IncludeDeleted">
/// Auch gelöschte Checklisten und gelöschte Punkte liefern, um einen alten Verweis zu beschriften.
/// </param>
public sealed record ListProjectChecklistOptions(
    Guid? DepartmentId = null,
    Guid? BranchId = null,
    bool? IsProject = null,
    bool IncludeDeleted = false) : IQuery<IReadOnlyList<ProjectChecklistTemplateDto>>;

public sealed class ListProjectChecklistOptionsHandler(
    IProjectChecklistRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListProjectChecklistOptions, IReadOnlyList<ProjectChecklistTemplateDto>>
{
    public async Task<Result<IReadOnlyList<ProjectChecklistTemplateDto>>> Handle(ListProjectChecklistOptions query, CancellationToken cancellationToken)
    {
        var signedIn = ProjectChecklistSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var checklists = await repository.ListAsync(query.IncludeDeleted, cancellationToken);

        IReadOnlyList<ProjectChecklistTemplateDto> result = checklists
            .Where(checklist => query.DepartmentId is null
                || checklist.DepartmentId is null
                || checklist.DepartmentId == query.DepartmentId)
            .Where(checklist => query.BranchId is null
                || checklist.BranchId is null
                || checklist.BranchId == query.BranchId)
            .Where(checklist => query.IsProject is null || checklist.IsProject == query.IsProject)
            .InListOrder()
            .Select(checklist => checklist.ToTemplate(query.IncludeDeleted))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Eine Checkliste als Vorlage für das Dossier: Kopf und alle Punkte, auch die gelöschten
/// (gekennzeichnet). Liefert auch eine gelöschte Checkliste, weil bestehende Dossiers weiterhin
/// darauf verweisen. Verlangt nur eine Anmeldung.
/// </summary>
/// <remarks>
/// So braucht sie das Dossier (Altsystem: <c>usp_PROJ_InitNewProjectDetailStep</c>): Beim Zuweisen
/// einer Checkliste entsteht je nicht gelöschtem Punkt ein Schritt, der auf den Punkt verweist;
/// Punkte, zu denen es schon einen Schritt gibt, werden ausgelassen. Die Punkte werden nicht
/// kopiert; Bezeichnung, Anwendung, Referenz und Dokument eines Schritts kommen bei jeder Anzeige
/// vom Punkt (<c>usp_PROJ_GetProjectDetailStep</c>, <c>usp_PROJ_GetStepInfo</c>).
/// </remarks>
public sealed record GetProjectChecklistTemplate(Guid Id) : IQuery<ProjectChecklistTemplateDto>;

public sealed class GetProjectChecklistTemplateHandler(
    IProjectChecklistRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetProjectChecklistTemplate, ProjectChecklistTemplateDto>
{
    public async Task<Result<ProjectChecklistTemplateDto>> Handle(GetProjectChecklistTemplate query, CancellationToken cancellationToken)
    {
        var signedIn = ProjectChecklistSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var checklist = await repository.FindIncludingDeletedAsync(ProjectChecklistId.From(query.Id), cancellationToken);
        return checklist is null
            ? Result.Fail<ProjectChecklistTemplateDto>(ProjectChecklistSupport.ChecklistNotFound(query.Id))
            : Result.Ok(checklist.ToTemplate(includeDeletedSteps: true));
    }
}
