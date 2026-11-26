using Helios.Modules.Employee.Application.AgencyEmployees;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Employee.Api;

/// <summary>Angaben eines Agenturmitarbeiters beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateAgencyEmployeeRequest(uint Version, AgencyEmployeeInput? Data);

/// <summary>Neuer Zeitraum eines Agenturmitarbeiters; beide Tage eingeschlossen.</summary>
public sealed record CreateAgencyEmployeePeriodRequest(DateOnly DateFrom, DateOnly DateTo);

/// <summary>Geänderter Zeitraum, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateAgencyEmployeePeriodRequest(uint Version, DateOnly DateFrom, DateOnly DateTo);

/// <summary>
/// Maske «Agenturmitarbeiter» (Stammdaten › Ressource › Agentur). Schreibende Aufrufe liefern den
/// Agenturmitarbeiter bzw. seine Zeiträume im Stand nach dem Speichern zurück. Die Zeiträume
/// werden wie beim Agenturfahrzeug einzeln gespeichert.
/// </summary>
[Route("api/v1/employee/agency-employees")]
public sealed class AgencyEmployeesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string AgencyEmployeeByIdRoute = "AgencyEmployees.GetById";

    /// <summary>
    /// Die Agenturmitarbeiter für die Liste der Maske, auch die nicht aktiven, sortiert nach Name
    /// und ohne Zeiträume. Mit <paramref name="departmentId"/> nur die eines Bereichs. Verlangt das
    /// Leserecht der Maske.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AgencyEmployeeListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAgencyEmployees(departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Auswahlliste für andere Masken (Einsatzplanung, Agentur Bestellung, Nachkalkulation);
    /// verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Nur Agenturmitarbeiter dieses Bereichs.</param>
    /// <param name="agencyId">Nur die Mitarbeiter dieser Agentur.</param>
    /// <param name="availableOn">Nur Mitarbeiter, die an diesem Tag (<c>yyyy-MM-dd</c>) zur Verfügung stehen.</param>
    /// <param name="includeInactive">Auch nicht aktive liefern (zum Beschriften bestehender Einsätze).</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<AgencyEmployeeOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? agencyId,
        [FromQuery] DateOnly? availableOn,
        [FromQuery] bool includeInactive,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListAgencyEmployeeOptions(departmentId, agencyId, availableOn, includeInactive), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Zeiträume aller Agenturmitarbeiter, die den angegebenen Zeitraum berühren (beide Tage
    /// eingeschlossen), für die Einsatzplanung; verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("periods")]
    [ProducesResponseType<IReadOnlyList<AgencyEmployeePeriodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PeriodsInRange(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAgencyEmployeePeriodsInRange(from, to), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Agenturmitarbeiter, ohne seine Zeiträume.</summary>
    [HttpGet("{id:guid}", Name = AgencyEmployeeByIdRoute)]
    [ProducesResponseType<AgencyEmployeeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAgencyEmployee(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<AgencyEmployeeDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] AgencyEmployeeInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateAgencyEmployee(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetAgencyEmployee(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(AgencyEmployeeByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>
    /// Ändert die Angaben des Agenturmitarbeiters. «Aktiv» ändert nur ein Administrator; von
    /// anderen wird ein abweichender Wert mit 403 abgelehnt.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<AgencyEmployeeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAgencyEmployeeRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateAgencyEmployee(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetAgencyEmployee(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht den Agenturmitarbeiter. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteAgencyEmployee(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    // ---- Zeiträume (Liste «Detail») ------------------------------------------------

    /// <summary>Die Zeiträume des Agenturmitarbeiters, der jüngste Beginn zuerst.</summary>
    [HttpGet("{id:guid}/periods")]
    [ProducesResponseType<IReadOnlyList<AgencyEmployeePeriodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Periods(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAgencyEmployeePeriods(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Erfasst einen Zeitraum und liefert alle Zeiträume des Agenturmitarbeiters zurück.</summary>
    [HttpPost("{id:guid}/periods")]
    [ProducesResponseType<IReadOnlyList<AgencyEmployeePeriodDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePeriod(Guid id, [FromBody] CreateAgencyEmployeePeriodRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateAgencyEmployeePeriod(id, body.DateFrom, body.DateTo), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new ListAgencyEmployeePeriods(id), cancellationToken);
        return current.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert einen Zeitraum und liefert alle Zeiträume des Agenturmitarbeiters zurück.</summary>
    [HttpPut("{id:guid}/periods/{periodId:guid}")]
    [ProducesResponseType<IReadOnlyList<AgencyEmployeePeriodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePeriod(
        Guid id,
        Guid periodId,
        [FromBody] UpdateAgencyEmployeePeriodRequest body,
        CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateAgencyEmployeePeriod(id, periodId, body.Version, body.DateFrom, body.DateTo),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new ListAgencyEmployeePeriods(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht einen Zeitraum. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}/periods/{periodId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeletePeriod(Guid id, Guid periodId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteAgencyEmployeePeriod(id, periodId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
