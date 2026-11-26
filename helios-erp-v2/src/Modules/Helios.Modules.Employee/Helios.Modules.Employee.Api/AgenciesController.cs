using Helios.Modules.Employee.Application.Agencies;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Employee.Api;

/// <summary>Angaben einer Agentur beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateAgencyRequest(uint Version, AgencyInput? Data);

/// <summary>
/// Maske «Agentur Kontakt» (Stammdaten › Ressource › Agentur). Schreibende Aufrufe liefern die
/// Agentur im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/employee/agencies")]
public sealed class AgenciesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string AgencyByIdRoute = "Agencies.GetById";

    /// <summary>
    /// Die Agenturen, auch die nicht aktiven, sortiert nach Name. Mit <paramref name="departmentId"/>
    /// nur die eines Bereichs. Verlangt das Leserecht der Maske.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AgencyDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAgencies(departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Auswahlliste für andere Masken (Agenturmitarbeiter, Agenturfahrzeug, Agentur Bestellung);
    /// verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Nur Agenturen dieses Bereichs.</param>
    /// <param name="includeInactive">Auch nicht aktive Agenturen liefern (zum Beschriften bestehender Zuordnungen).</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<AgencyOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] Guid? departmentId,
        [FromQuery] bool includeInactive,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAgencyOptions(departmentId, includeInactive), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = AgencyByIdRoute)]
    [ProducesResponseType<AgencyDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAgency(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Kontakt der Agentur für Bestellpapier und Bestell-Mail (Maske «Agentur Bestellung»);
    /// verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("{id:guid}/contact")]
    [ProducesResponseType<AgencyContactDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Contact(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAgencyContact(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<AgencyDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] AgencyInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateAgency(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetAgency(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(AgencyByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<AgencyDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAgencyRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateAgency(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetAgency(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Agentur. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteAgency(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
