using Helios.Modules.SystemAdmin.Application.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Api;
using Helios.Shared.Domain.Primitives;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Angaben beim Anlegen einer Freigabegrenze.</summary>
/// <param name="Module">Nummer des Moduls (78 = Offerte).</param>
/// <param name="DepartmentId">Leer: die Grenze gilt für Belege ohne Bereich.</param>
public sealed record CreateApprovalLimitRequest(int Module, Guid UserId, Guid? DepartmentId, decimal Amount, string? Description);

/// <summary>Angaben beim Ändern einer Freigabegrenze, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateApprovalLimitRequest(uint Version, decimal Amount, string? Description);

/// <summary>
/// Maske «Benutzerautorisierung»: je Modul, Benutzer und Bereich der Betrag, bis zu dem der
/// Benutzer freigeben darf. Schreiben verlangt das Recht der Maske und das Kennzeichen
/// «Administrator»; die eigene Grenze ändert niemand.
/// </summary>
[Route("api/v1/system/approval-limits")]
public sealed class ApprovalLimitsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routenname des Einzelabrufs. Routennamen gelten für die ganze Anwendung und müssen eindeutig sein.</summary>
    private const string GetByIdRoute = "ApprovalLimits.GetById";

    /// <summary>Alle Freigabegrenzen der eigenen Firma.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ApprovalLimitDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListApprovalLimits(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die Benutzer der eigenen Firma, für die sich eine Grenze anlegen lässt.</summary>
    [HttpGet("users")]
    [ProducesResponseType<IReadOnlyList<ApprovalLimitUserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListUsers(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListApprovalLimitUsers(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die Module, für die sich eine Grenze erfassen lässt.</summary>
    [HttpGet("modules")]
    [ProducesResponseType<IReadOnlyList<ApprovalModuleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListModules(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListApprovalModules(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Die wirksame Grenze eines Benutzers für ein Modul und den Bereich eines Belegs. Verlangt
    /// für die eigene Grenze nur eine Anmeldung, für die anderer Benutzer das Leserecht der Maske.
    /// </summary>
    /// <param name="userId">Der Benutzer, der freigeben will.</param>
    /// <param name="module">Nummer des Moduls (78 = Offerte).</param>
    /// <param name="departmentId">Bereich des Belegs; weggelassen, wenn der Beleg keinen Bereich trägt.</param>
    [HttpGet("effective")]
    [ProducesResponseType<EffectiveApprovalLimit>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Effective(
        [FromQuery] Guid userId,
        [FromQuery] int module,
        [FromQuery] Guid? departmentId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new GetApprovalLimit(
                UserId.From(userId),
                (ApprovalModule)module,
                departmentId is { } department ? DepartmentId.From(department) : null),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<ApprovalLimitDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetApprovalLimitEntry(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<ApprovalLimitDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateApprovalLimitRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateApprovalLimit(body.Module, body.UserId, body.DepartmentId, body.Amount, body.Description),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetApprovalLimitEntry(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert Betrag und Beschreibung. Modul, Benutzer und Bereich stehen fest.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<ApprovalLimitDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateApprovalLimitRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateApprovalLimit(id, body.Version, body.Amount, body.Description), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetApprovalLimitEntry(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Grenze. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteApprovalLimit(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
