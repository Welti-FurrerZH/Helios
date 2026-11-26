using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Employee.Api;

/// <summary>Angaben eines Mitarbeiters beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateEmployeeRequest(uint Version, StaffMemberData? Data);

/// <summary>Absenz beim Erfassen: ein Tag oder, mit <paramref name="DateTo"/>, ein Zeitraum (je Tag eine Zeile).</summary>
/// <param name="LeaveReason">Grund der Absenz (Nummer des Typs 1024); gilt nur von einem Administrator.</param>
public sealed record CreateEmployeeLeavesRequest(
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    int? LeaveReason = null);

/// <summary>Absenz beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="LeaveReason">
/// Grund der Absenz (Nummer des Typs 1024): ohne Angabe unverändert, 0 entfernt ihn; gilt nur von
/// einem Administrator.
/// </param>
public sealed record UpdateEmployeeLeaveRequest(
    uint Version,
    DateOnly Date,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    int? LeaveReason = null);

/// <summary>
/// Maske «Mitarbeiter» (Stammdaten › Ressource). Schreibende Aufrufe liefern den Stand nach dem
/// Speichern zurück.
/// </summary>
/// <remarks>
/// Heikle Angaben (Führungszeugnis, Lohnart, Feriensaldo im Feld <c>sensitive</c>; Grund einer
/// Absenz im Feld <c>leaveReason</c>) liefern die Antworten nur an Administratoren, sonst sind sie
/// <c>null</c>. Von anderen Benutzern gesendete heikle Angaben werden nicht übernommen. Das
/// entscheiden die Handler, nicht dieser Controller.
/// </remarks>
[Route("api/v1/employee/employees")]
public sealed class EmployeesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string EmployeeByIdRoute = "Employees.GetById";

    /// <summary>Alle Mitarbeiter, auch die nicht aktiven, nach Name.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<StaffMemberDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListStaffMembers(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Auswahlliste für andere Masken; verlangt nur eine Anmeldung. Ohne
    /// <paramref name="includeInactive"/> nur aktive Mitarbeiter.
    /// </summary>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<StaffMemberOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] bool includeInactive,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? functionId,
        [FromQuery] int? employeeType,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListStaffMemberOptions(includeInactive, departmentId, functionId, employeeType), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Absenzen aller Mitarbeiter im Zeitraum (beide Tage eingeschlossen) für Einsatzplanung und
    /// Dashboard; verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("leaves")]
    [ProducesResponseType<IReadOnlyList<StaffLeaveDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> LeavesInRange(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListStaffLeavesInRange(from, to), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = EmployeeByIdRoute)]
    [ProducesResponseType<StaffMemberDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetStaffMember(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<StaffMemberDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] StaffMemberData body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateStaffMember(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetStaffMember(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(EmployeeByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<StaffMemberDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEmployeeRequest body, CancellationToken cancellationToken)
    {
        // Fehlt «data», meldet der Validator des Befehls das Feld; hier wird nichts erfunden.
        var updated = await Sender.Send(new UpdateStaffMember(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetStaffMember(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht den Mitarbeiter. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteStaffMember(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    // ---- Absenzen (Registerkarte «Verfügbarkeit») ---------------------------------

    /// <summary>Absenzen des Mitarbeiters im Zeitraum, beide Tage eingeschlossen.</summary>
    [HttpGet("{id:guid}/leaves")]
    [ProducesResponseType<IReadOnlyList<StaffLeaveDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Leaves(
        Guid id,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListStaffLeaves(id, from, to), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Erfasst eine Absenz für einen Tag oder einen Zeitraum und liefert die Absenzen des
    /// Mitarbeiters in diesem Zeitraum zurück.
    /// </summary>
    [HttpPost("{id:guid}/leaves")]
    [ProducesResponseType<IReadOnlyList<StaffLeaveDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateLeaves(Guid id, [FromBody] CreateEmployeeLeavesRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateStaffLeaves(id, body.DateFrom, body.DateTo, body.TimeFrom, body.TimeTo, body.LeaveReason),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new ListStaffLeaves(id, body.DateFrom, body.DateTo ?? body.DateFrom), cancellationToken);
        return current.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert eine Absenz und liefert die Absenzen des Mitarbeiters am neuen Tag zurück.</summary>
    [HttpPut("{id:guid}/leaves/{leaveId:guid}")]
    [ProducesResponseType<IReadOnlyList<StaffLeaveDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateLeave(
        Guid id,
        Guid leaveId,
        [FromBody] UpdateEmployeeLeaveRequest body,
        CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateStaffLeave(id, leaveId, body.Version, body.Date, body.TimeFrom, body.TimeTo, body.LeaveReason),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new ListStaffLeaves(id, body.Date, body.Date), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht eine Absenz. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}/leaves/{leaveId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteLeave(Guid id, Guid leaveId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteStaffLeave(id, leaveId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
