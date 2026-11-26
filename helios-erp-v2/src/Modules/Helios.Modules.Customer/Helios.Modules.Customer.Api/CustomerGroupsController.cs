using Helios.Modules.Customer.Application.Groups;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Customer.Api;

/// <summary>Angaben einer Kundengruppe beim Anlegen.</summary>
/// <param name="Name">Name der Gruppe.</param>
/// <param name="TypeNumber">Typ als Nummer; 0 = kein Typ.</param>
/// <param name="Grade">Priorität; darf leer sein.</param>
/// <param name="DepartmentId">Id des Bereichs; leer = kein Bereich.</param>
public sealed record CustomerGroupRequest(string Name, int TypeNumber, string? Grade, Guid? DepartmentId);

/// <summary>Angaben einer Kundengruppe beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateCustomerGroupRequest(uint Version, string Name, int TypeNumber, string? Grade, Guid? DepartmentId);

/// <summary>
/// Maske «Kundengruppe». Schreibende Aufrufe liefern die Gruppe im Stand nach dem
/// Speichern zurück.
/// </summary>
[Route("api/v1/customer/groups")]
public sealed class CustomerGroupsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string GroupByIdRoute = "CustomerGroups.GetById";

    /// <summary>Alle Kundengruppen, sortiert nach Priorität und Name.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CustomerGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListCustomerGroups(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Kundengruppen für Auswahllisten anderer Masken (Kunde, Mitarbeiter-Team). Verlangt nur
    /// eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Nur Gruppen dieses Bereichs; ohne Angabe alle.</param>
    /// <param name="cancellationToken">Abbruch der Anfrage.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<CustomerGroupOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options([FromQuery] Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListCustomerGroupOptions(departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GroupByIdRoute)]
    [ProducesResponseType<CustomerGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCustomerGroup(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<CustomerGroupDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CustomerGroupRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateCustomerGroup(body.Name, body.TypeNumber, body.Grade, body.DepartmentId),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetCustomerGroup(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GroupByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<CustomerGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCustomerGroupRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateCustomerGroup(id, body.Version, body.Name, body.TypeNumber, body.Grade, body.DepartmentId),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetCustomerGroup(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Kundengruppe. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteCustomerGroup(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
