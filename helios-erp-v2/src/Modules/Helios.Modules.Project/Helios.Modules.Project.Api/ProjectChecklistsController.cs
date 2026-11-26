using Helios.Modules.Project.Application.Checklists;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Project.Api;

/// <summary>Angaben einer Projektcheckliste beim Anlegen.</summary>
/// <param name="Name">Bezeichnung.</param>
/// <param name="DepartmentId">Id des Bereichs; leer = kein Bereich.</param>
/// <param name="BranchId">Id der Sparte des Bereichs; leer = keine Sparte.</param>
/// <param name="IsProject">Checkliste des Dossiers selbst; sonst eine für Offerte oder Auftrag.</param>
/// <param name="Steps">Die Punkte; ohne Angabe hat die Checkliste keine.</param>
public sealed record ProjectChecklistRequest(
    string Name,
    Guid? DepartmentId,
    Guid? BranchId,
    bool IsProject,
    bool IsSerialInvoice,
    bool IsPreliminaryPayment,
    IReadOnlyList<ProjectChecklistStepInput>? Steps);

/// <summary>Angaben einer Projektcheckliste beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Steps">
/// Alle Punkte, die die Checkliste danach hat: mit Id = ändern, ohne Id = neu; ein nicht
/// genannter Punkt wird gelöscht.
/// </param>
public sealed record UpdateProjectChecklistRequest(
    uint Version,
    string Name,
    Guid? DepartmentId,
    Guid? BranchId,
    bool IsProject,
    bool IsSerialInvoice,
    bool IsPreliminaryPayment,
    IReadOnlyList<ProjectChecklistStepInput>? Steps);

/// <summary>
/// Maske «Projektcheckliste». Schreibende Aufrufe liefern die Checkliste im Stand nach dem
/// Speichern zurück.
/// </summary>
[Route("api/v1/project/checklists")]
public sealed class ProjectChecklistsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string ChecklistByIdRoute = "ProjectChecklists.GetById";

    /// <summary>Alle Projektchecklisten mit ihren Punkten.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ProjectChecklistDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListProjectChecklists(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Checklisten mit ihren Punkten für andere Masken (Dossier, Offerte, Auftrag). Verlangt nur
    /// eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Nur Checklisten dieses Bereichs und solche ohne Bereich.</param>
    /// <param name="branchId">Nur Checklisten dieser Sparte und solche ohne Sparte.</param>
    /// <param name="isProject">true = nur Checklisten des Dossiers selbst, false = nur die übrigen; ohne Angabe alle.</param>
    /// <param name="includeDeleted">Auch gelöschte Checklisten und gelöschte Punkte liefern.</param>
    /// <param name="cancellationToken">Abbruch der Anfrage.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<ProjectChecklistTemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] Guid? departmentId = null,
        [FromQuery] Guid? branchId = null,
        [FromQuery] bool? isProject = null,
        [FromQuery] bool includeDeleted = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new ListProjectChecklistOptions(departmentId, branchId, isProject, includeDeleted),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Eine Checkliste als Vorlage für das Dossier: Kopf und alle Punkte, auch gelöschte
    /// (gekennzeichnet); liefert auch eine gelöschte Checkliste. Verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("options/{id:guid}")]
    [ProducesResponseType<ProjectChecklistTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Template(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetProjectChecklistTemplate(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = ChecklistByIdRoute)]
    [ProducesResponseType<ProjectChecklistDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetProjectChecklist(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<ProjectChecklistDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] ProjectChecklistRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateProjectChecklist(
                body.Name,
                body.DepartmentId,
                body.BranchId,
                body.IsProject,
                body.IsSerialInvoice,
                body.IsPreliminaryPayment,
                body.Steps ?? []),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetProjectChecklist(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(ChecklistByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ProjectChecklistDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateProjectChecklistRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateProjectChecklist(
                id,
                body.Version,
                body.Name,
                body.DepartmentId,
                body.BranchId,
                body.IsProject,
                body.IsSerialInvoice,
                body.IsPreliminaryPayment,
                body.Steps ?? []),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetProjectChecklist(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Checkliste. Die Zeile bleibt mit ihren Punkten als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteProjectChecklist(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
