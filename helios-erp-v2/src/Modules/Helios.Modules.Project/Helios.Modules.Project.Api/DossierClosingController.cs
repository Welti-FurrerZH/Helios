using Helios.Modules.Project.Application.DossierClosing;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Project.Api;

/// <summary>Abschlussdatum setzen, ändern oder mit <c>null</c> entfernen, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record SetDossierClosingDateRequest(uint Version, DateOnly? ClosingDate);

/// <summary>
/// Abschluss und Sperrzustand eines Dossiers (Paket «Abschluss und Angebot nach aussen»;
/// Entwurf 8.3). Gleiche Basisroute wie die Maske; <c>{id}</c> ist auf Guids beschränkt.
/// </summary>
[Route("api/v1/project/dossiers")]
public sealed class DossierClosingController(ISender sender) : ApiController(sender)
{
    /// <summary>Stand der Abschlussprüfung für den Dialog «Projekt schliessen».</summary>
    [HttpGet("{id:guid}/closing")]
    [ProducesResponseType<DossierClosingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetClosing(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetDossierClosing(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Abschlussdatum setzen, ändern oder entfernen (wieder öffnen). Liefert das Dossier im Stand
    /// nach dem Speichern, wie die übrigen schreibenden Aufrufe der Maske.
    /// </summary>
    [HttpPut("{id:guid}/closing")]
    [ProducesResponseType<DossierDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetClosing(Guid id, [FromBody] SetDossierClosingDateRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var changed = await Sender.Send(new SetDossierClosingDate(id, body.Version, body.ClosingDate), cancellationToken);
        if (changed.IsFailed)
        {
            return Failure(changed);
        }

        var current = await Sender.Send(new GetDossier(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Sperrzustand für die Oberflächen von Auftrag und Rechnung; verlangt nur eine Anmeldung.</summary>
    [HttpGet("{id:guid}/lock")]
    [ProducesResponseType<DossierLockStateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLockState(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetDossierLockState(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
