using Helios.Modules.SystemAdmin.Application.Memberships;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Angaben beim Zuordnen eines Benutzers zur Firma. Ohne <c>DepartmentId</c> hat die Zuordnung keinen Bereich.</summary>
public sealed record MembershipRequest(
    Guid UserId,
    Guid RoleId,
    bool IsAdministrator,
    string? Printer1,
    string? Printer2,
    string? Printer3,
    Guid? DepartmentId = null);

/// <summary>
/// Angaben beim Ändern einer Zuordnung, mit der Versionsmarke des gelesenen Stands. Gesendet
/// wird immer der ganze Stand: ohne <c>DepartmentId</c> hat die Zuordnung danach keinen Bereich.
/// </summary>
public sealed record UpdateMembershipRequest(
    uint Version,
    Guid RoleId,
    bool IsAdministrator,
    string? Printer1,
    string? Printer2,
    string? Printer3,
    Guid? DepartmentId = null);

/// <summary>
/// Maske «Firmenbenutzer»: Benutzer der eigenen Firma mit Rolle, Bereich, Kennzeichen
/// «Administrator» und Druckern. Schreibende Aufrufe liefern die Zuordnung im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/system/memberships")]
public sealed class MembershipsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routenname des Einzelabrufs. Routennamen gelten für die ganze Anwendung und müssen eindeutig sein.</summary>
    private const string GetByIdRoute = "Memberships.GetById";

    /// <summary>Alle Firmenbenutzer der eigenen Firma, sortiert nach Rolle und Anmeldename.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<MembershipDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListMemberships(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Auswahllisten des Formulars: zuordenbare Benutzer und die Rollen der Firma.</summary>
    [HttpGet("lookups")]
    [ProducesResponseType<MembershipLookupsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lookups(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetMembershipLookups(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<MembershipDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetMembership(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<MembershipDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] MembershipRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateMembership(
                body.UserId,
                body.RoleId,
                body.IsAdministrator,
                body.Printer1,
                body.Printer2,
                body.Printer3,
                body.DepartmentId),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetMembership(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<MembershipDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateMembershipRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateMembership(
                id,
                body.Version,
                body.RoleId,
                body.IsAdministrator,
                body.Printer1,
                body.Printer2,
                body.Printer3,
                body.DepartmentId),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetMembership(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Zuordnung. Die Zeile bleibt als Historie erhalten; der Benutzer selbst bleibt bestehen.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteMembership(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
