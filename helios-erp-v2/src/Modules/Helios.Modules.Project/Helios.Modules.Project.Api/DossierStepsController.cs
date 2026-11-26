using Helios.Modules.Project.Application.DossierSteps;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Project.Api;

/// <summary>Zuweisen der Dossier-Checkliste, mit der Versionsmarke des gelesenen Dossiers.</summary>
/// <param name="Version">Versionsmarke des Dossiers.</param>
/// <param name="ChecklistId">Die neue Dossier-Checkliste; leer = keine Checkliste.</param>
public sealed record AssignDossierChecklistRequest(uint Version, Guid? ChecklistId);

/// <summary>Kennzeichen eines Schritts setzen oder zurücknehmen, mit der Versionsmarke des Schritts.</summary>
/// <param name="Version">Versionsmarke des angeklickten Schritts.</param>
/// <param name="Value"><c>true</c> = setzen, <c>false</c> = zurücknehmen.</param>
public sealed record DossierStepFlagRequest(uint Version, bool Value);

/// <summary>
/// Checklisten und Schritte der Maske «Dossier» (Entwurf 8.3, Paket 2). Die Befehle antworten mit
/// «204 No Content»; die Oberfläche lädt danach die Ebene neu (<c>GET {id}/steps</c>), weil sich beim
/// Zurücknehmen auch andere Schritte ändern, und bei «Checkliste» auch das Dossier (neue Versionsmarke).
/// </summary>
[Route("api/v1/project/dossiers")]
public sealed class DossierStepsController(ISender sender) : ApiController(sender)
{
    /// <summary>Die Checkliste einer Ebene mit ihren ausgewerteten Schritten.</summary>
    /// <param name="id">Das Dossier.</param>
    /// <param name="dossierOrderId">Verknüpfung des Auftrags; ohne Angabe die Dossier-Checkliste.</param>
    /// <param name="cancellationToken">Abbruch der Anfrage.</param>
    [HttpGet("{id:guid}/steps")]
    [ProducesResponseType<DossierChecklistDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid id, [FromQuery] Guid? dossierOrderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListDossierSteps(id, dossierOrderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Weist dem Dossier eine Checkliste zu, wechselt sie oder entfernt sie.</summary>
    [HttpPut("{id:guid}/checklist")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AssignChecklist(
        Guid id,
        [FromBody] AssignDossierChecklistRequest body,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new AssignDossierChecklist(id, body.Version, body.ChecklistId), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Setzt «erledigt» oder nimmt es zurück.</summary>
    [HttpPut("{id:guid}/steps/{stepId:guid}/done")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetDone(
        Guid id,
        Guid stepId,
        [FromBody] DossierStepFlagRequest body,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SetDossierStepDone(id, stepId, body.Version, body.Value), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Setzt «nicht benötigt» oder nimmt es zurück.</summary>
    [HttpPut("{id:guid}/steps/{stepId:guid}/not-needed")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetNotNeeded(
        Guid id,
        Guid stepId,
        [FromBody] DossierStepFlagRequest body,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SetDossierStepNotNeeded(id, stepId, body.Version, body.Value), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
