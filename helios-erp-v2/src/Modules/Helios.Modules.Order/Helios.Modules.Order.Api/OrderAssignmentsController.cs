using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Scheduling;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Order.Api;

/// <summary>Neue Fähigkeit einer Zuteilung mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Version">Versionsmarke der Zuteilung.</param>
/// <param name="FunctionId">Die Fähigkeit oder leer.</param>
public sealed record UpdateAssignmentFunctionRequest(uint Version, Guid? FunctionId);

/// <summary>«Disponieren» mit der Versionsmarke der Etappe, auf der die Maske beruht.</summary>
/// <param name="Version">Versionsmarke der Etappe.</param>
public sealed record ScheduleTaskRequest(uint Version);

/// <summary>Angaben des Dialogs «Bestellung kopieren» (Serie).</summary>
/// <param name="From">Beginn der Seriendauer.</param>
/// <param name="To">Ende der Seriendauer (eingeschlossen).</param>
/// <param name="Weekdays">Gewählte Wochentage als Nummern wie <see cref="DayOfWeek"/>: 0 Sonntag, 1 Montag … 6 Samstag.</param>
/// <param name="Interval">Wöchentlich: alle n Wochen; monatlich: der n-te Wochentag im Monat.</param>
/// <param name="Mode">0 wöchentlich, 1 monatlich (<see cref="SeriesMode"/>).</param>
/// <param name="ScheduleImmediately">«sofort disponieren».</param>
public sealed record CreateTaskSeriesRequest(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<int>? Weekdays,
    int Interval,
    int Mode,
    bool ScheduleImmediately);

/// <summary>
/// Reiter «Ressource» der Etappe, «Disponieren», «Serie» und die belegten Ressourcen (Entwurf Auftrag
/// 8.3, Paket 6). Schreibende Aufrufe geben nur Ids zurück; die Oberfläche liest danach neu. Rechte
/// prüft der Server (<c>order.orders.*</c>; «Disponieren» vorläufig wie Ändern, Reg. C-049).
/// </summary>
[Route("api/v1/order")]
public sealed class OrderAssignmentsController(ISender sender) : ApiController(sender)
{
    private const string AssignmentsRoute = "OrderAssignments.List";
    private const string TaskBase = "orders/{orderId:guid}/tasks/{taskId:guid}";

    /// <summary>Die Zuteilungen der Etappe (Mitarbeiter und Fahrzeuge, auch Agentur-Ressourcen).</summary>
    [HttpGet(TaskBase + "/assignments", Name = AssignmentsRoute)]
    [ProducesResponseType<IReadOnlyList<OrderTaskAssignmentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid orderId, Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTaskAssignments(orderId, taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Neue Wunsch-Zuteilung; liefert die Id und überschneidende Zuteilungen derselben Ressource (Warnung).</summary>
    [HttpPost(TaskBase + "/assignments", Name = "OrderAssignments.Add")]
    [ProducesResponseType<TaskAssignmentAdded>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Add(Guid orderId, Guid taskId, [FromBody] NewTaskAssignment? body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new AddTaskAssignment(orderId, taskId, body!), cancellationToken);
        return created.IsSuccess
            ? CreatedAtRoute(AssignmentsRoute, new { orderId, taskId }, created.Value)
            : Failure(created);
    }

    /// <summary>Ändert die Fähigkeit einer Zuteilung.</summary>
    [HttpPut(TaskBase + "/assignments/{assignmentId:guid}/function", Name = "OrderAssignments.UpdateFunction")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UpdateFunction(
        Guid orderId,
        Guid taskId,
        Guid assignmentId,
        [FromBody] UpdateAssignmentFunctionRequest body,
        CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateTaskAssignmentFunction(orderId, taskId, assignmentId, body.Version, body.FunctionId), cancellationToken);
        return updated.IsSuccess ? NoContent() : Failure(updated);
    }

    /// <summary>Löscht eine Zuteilung.</summary>
    [HttpDelete(TaskBase + "/assignments/{assignmentId:guid}", Name = "OrderAssignments.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid orderId, Guid taskId, Guid assignmentId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteTaskAssignment(orderId, taskId, assignmentId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>Belegte Ressourcen im Zeitraum und Zeitfenster (Zeiten «HH:mm»; ohne Zeiten der ganze Tag).</summary>
    [HttpGet("assignments/busy", Name = "OrderAssignments.Busy")]
    [ProducesResponseType<IReadOnlyList<BusyResourceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Busy(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] TimeOnly? timeFrom,
        [FromQuery] TimeOnly? timeTo,
        [FromQuery] int? kind,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListBusyResources(from, to, timeFrom, timeTo, kind), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Disponieren»: Status 25, gesperrt, Zuteilungen disponiert.</summary>
    [HttpPost(TaskBase + "/schedule", Name = "OrderAssignments.Schedule")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Schedule(Guid orderId, Guid taskId, [FromBody] ScheduleTaskRequest body, CancellationToken cancellationToken)
    {
        var scheduled = await Sender.Send(new ScheduleTask(orderId, taskId, body.Version), cancellationToken);
        return scheduled.IsSuccess ? NoContent() : Failure(scheduled);
    }

    /// <summary>«Serie»: je Termin eine Abschrift der Etappe; liefert die neuen Ids und Termine.</summary>
    [HttpPost(TaskBase + "/series", Name = "OrderAssignments.Series")]
    [ProducesResponseType<TaskSeriesCreated>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Series(Guid orderId, Guid taskId, [FromBody] CreateTaskSeriesRequest body, CancellationToken cancellationToken)
    {
        var weekdays = (body.Weekdays ?? []).Select(day => (DayOfWeek)day).ToList();
        var created = await Sender.Send(
            new CreateTaskSeries(orderId, taskId, body.From, body.To, weekdays, body.Interval, (SeriesMode)body.Mode, body.ScheduleImmediately),
            cancellationToken);
        return created.IsSuccess ? Ok(created.Value) : Failure(created);
    }
}
