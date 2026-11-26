using Helios.Modules.Employee.Application.Vehicles;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Employee.Api;

/// <summary>Angaben eines Fahrzeugs beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateVehicleRequest(uint Version, VehicleData? Data);

/// <summary>Ausfall beim Erfassen: ein Tag oder, mit <paramref name="DateTo"/>, ein Zeitraum (je Tag eine Zeile).</summary>
public sealed record CreateVehicleLeavesRequest(
    int LeaveType,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo);

/// <summary>Ausfall beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateVehicleLeaveRequest(
    uint Version,
    int LeaveType,
    DateOnly Date,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo);

/// <summary>
/// Maske «Fahrzeug» (Stammdaten › Ressource). Schreibende Aufrufe liefern den Stand nach dem
/// Speichern zurück.
/// </summary>
[Route("api/v1/employee/vehicles")]
public sealed class VehiclesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string VehicleByIdRoute = "Vehicles.GetById";

    /// <summary>Alle Fahrzeuge, auch die nicht aktiven, nach Fahrzeugnummer.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<VehicleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListVehicles(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Auswahlliste für andere Masken; verlangt nur eine Anmeldung. Ohne
    /// <paramref name="includeInactive"/> nur aktive Fahrzeuge.
    /// </summary>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<VehicleOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] bool includeInactive,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? functionId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListVehicleOptions(includeInactive, departmentId, functionId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Ausfälle aller Fahrzeuge im Zeitraum (beide Tage eingeschlossen) für Einsatzplanung und
    /// Dashboard; verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("leaves")]
    [ProducesResponseType<IReadOnlyList<VehicleLeaveDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> LeavesInRange(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListVehicleLeavesInRange(from, to), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = VehicleByIdRoute)]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetVehicle(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] VehicleData body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateVehicle(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetVehicle(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(VehicleByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateVehicleRequest body, CancellationToken cancellationToken)
    {
        // Fehlt «data», meldet der Validator des Befehls das Feld; hier wird nichts erfunden.
        var updated = await Sender.Send(new UpdateVehicle(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetVehicle(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht das Fahrzeug. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteVehicle(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    // ---- Ausfälle (Registerkarte «Verfügbarkeit») ---------------------------------

    /// <summary>Ausfälle des Fahrzeugs im Zeitraum, beide Tage eingeschlossen.</summary>
    [HttpGet("{id:guid}/leaves")]
    [ProducesResponseType<IReadOnlyList<VehicleLeaveDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Leaves(
        Guid id,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListVehicleLeaves(id, from, to), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Erfasst einen Ausfall für einen Tag oder einen Zeitraum und liefert die Ausfälle des
    /// Fahrzeugs in diesem Zeitraum zurück.
    /// </summary>
    [HttpPost("{id:guid}/leaves")]
    [ProducesResponseType<IReadOnlyList<VehicleLeaveDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateLeaves(Guid id, [FromBody] CreateVehicleLeavesRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateVehicleLeaves(id, body.LeaveType, body.DateFrom, body.DateTo, body.TimeFrom, body.TimeTo),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new ListVehicleLeaves(id, body.DateFrom, body.DateTo ?? body.DateFrom), cancellationToken);
        return current.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert einen Ausfall und liefert die Ausfälle des Fahrzeugs am neuen Tag zurück.</summary>
    [HttpPut("{id:guid}/leaves/{leaveId:guid}")]
    [ProducesResponseType<IReadOnlyList<VehicleLeaveDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateLeave(
        Guid id,
        Guid leaveId,
        [FromBody] UpdateVehicleLeaveRequest body,
        CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateVehicleLeave(id, leaveId, body.Version, body.LeaveType, body.Date, body.TimeFrom, body.TimeTo),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new ListVehicleLeaves(id, body.Date, body.Date), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht einen Ausfall. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}/leaves/{leaveId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteLeave(Guid id, Guid leaveId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteVehicleLeave(id, leaveId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
