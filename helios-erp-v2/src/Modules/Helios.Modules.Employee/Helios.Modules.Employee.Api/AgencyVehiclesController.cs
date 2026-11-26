using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Employee.Api;

/// <summary>Angaben eines Agenturfahrzeugs beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateAgencyVehicleRequest(uint Version, AgencyVehicleInput? Data);

/// <summary>Neuer Zeitraum eines Agenturfahrzeugs; beide Tage eingeschlossen.</summary>
public sealed record CreateAgencyVehiclePeriodRequest(DateOnly DateFrom, DateOnly DateTo);

/// <summary>Geänderter Zeitraum, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateAgencyVehiclePeriodRequest(uint Version, DateOnly DateFrom, DateOnly DateTo);

/// <summary>
/// Maske «Agenturfahrzeug» (Stammdaten › Ressource › Agentur). Schreibende Aufrufe liefern das
/// Agenturfahrzeug bzw. seine Zeiträume im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/employee/agency-vehicles")]
public sealed class AgencyVehiclesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string AgencyVehicleByIdRoute = "AgencyVehicles.GetById";

    /// <summary>
    /// Die Agenturfahrzeuge, auch die nicht aktiven, sortiert nach Name. Mit
    /// <paramref name="departmentId"/> nur die eines Bereichs. Verlangt das Leserecht der Maske.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AgencyVehicleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAgencyVehicles(departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Auswahlliste für andere Masken (Einsatzplanung, Auftrag, Agentur Bestellung); verlangt nur
    /// eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Nur Fahrzeuge dieses Bereichs.</param>
    /// <param name="agencyId">Nur Fahrzeuge dieser Agentur.</param>
    /// <param name="functionId">Nur Fahrzeuge dieses Fahrzeugtyps.</param>
    /// <param name="includeInactive">Auch nicht aktive Fahrzeuge liefern (zum Beschriften bestehender Einsätze).</param>
    /// <param name="availableOn">Nur Fahrzeuge, für die ein Zeitraum diesen Tag deckt.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<AgencyVehicleOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? agencyId,
        [FromQuery] Guid? functionId,
        [FromQuery] bool includeInactive,
        [FromQuery] DateOnly? availableOn,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListAgencyVehicleOptions(departmentId, agencyId, functionId, includeInactive, availableOn),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Zeiträume aller Agenturfahrzeuge, die den angegebenen Zeitraum berühren (beide Tage
    /// eingeschlossen), für die Einsatzplanung; verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("periods")]
    [ProducesResponseType<IReadOnlyList<AgencyVehiclePeriodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PeriodsInRange(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAgencyVehiclePeriodsInRange(from, to), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = AgencyVehicleByIdRoute)]
    [ProducesResponseType<AgencyVehicleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAgencyVehicle(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<AgencyVehicleDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] AgencyVehicleInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateAgencyVehicle(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetAgencyVehicle(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(AgencyVehicleByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<AgencyVehicleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAgencyVehicleRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateAgencyVehicle(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetAgencyVehicle(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht das Agenturfahrzeug. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteAgencyVehicle(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    // ---- Zeiträume (Liste «Detail») ------------------------------------------------

    /// <summary>Die Zeiträume des Agenturfahrzeugs, der jüngste Beginn zuerst.</summary>
    [HttpGet("{id:guid}/periods")]
    [ProducesResponseType<IReadOnlyList<AgencyVehiclePeriodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Periods(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAgencyVehiclePeriods(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Erfasst einen Zeitraum und liefert alle Zeiträume des Agenturfahrzeugs zurück.</summary>
    [HttpPost("{id:guid}/periods")]
    [ProducesResponseType<IReadOnlyList<AgencyVehiclePeriodDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePeriod(Guid id, [FromBody] CreateAgencyVehiclePeriodRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateAgencyVehiclePeriod(id, body.DateFrom, body.DateTo), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new ListAgencyVehiclePeriods(id), cancellationToken);
        return current.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert einen Zeitraum und liefert alle Zeiträume des Agenturfahrzeugs zurück.</summary>
    [HttpPut("{id:guid}/periods/{periodId:guid}")]
    [ProducesResponseType<IReadOnlyList<AgencyVehiclePeriodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePeriod(
        Guid id,
        Guid periodId,
        [FromBody] UpdateAgencyVehiclePeriodRequest body,
        CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateAgencyVehiclePeriod(id, periodId, body.Version, body.DateFrom, body.DateTo),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new ListAgencyVehiclePeriods(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht einen Zeitraum. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}/periods/{periodId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeletePeriod(Guid id, Guid periodId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteAgencyVehiclePeriod(id, periodId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
