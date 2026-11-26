using Helios.Modules.Order.Application.Feedback.Tasks;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Order.Api;

/// <summary>Die Ist-Zeilen einer Etappe mit der Versionsmarke der gelesenen Rückmeldung.</summary>
/// <param name="ExpectedVersion">Versionsmarke der Rückmeldung (<c>ReportVersion</c>); leer, solange die Etappe keine Rückmeldung hat.</param>
/// <param name="Description">«Beschreibung» der Rückmeldung.</param>
/// <param name="Rows">Alle Ist-Zeilen der Etappe, höchstens 200; fehlende gespeicherte Zeilen werden gelöscht.</param>
/// <param name="Version">Dieselbe Versionsmarke unter dem Namen der übrigen Befehle; gilt, wenn <paramref name="ExpectedVersion"/> fehlt.</param>
public sealed record SaveTaskReportRequest(
    uint? ExpectedVersion,
    string? Description,
    IReadOnlyList<TaskReportResourceInput>? Rows,
    uint? Version = null);

/// <summary>Die Id der gespeicherten Rückmeldung.</summary>
/// <param name="Id">Id der Rückmeldung; die leere Id, wenn es nichts zu speichern gab (keine Zeile mit Stunden oder Kilometern und noch keine Rückmeldung).</param>
public sealed record TaskReportSaved(Guid Id);

/// <summary>
/// Reiter «Arbeitszeiten» der Maske «Auftragsdetail rückmelden» (Entwurf Rückmeldung 8.3, Paket R3):
/// Etappen suchen, den Auftrag einer Etappe mit Vorschlag laden, die Ist-Zeilen einer Etappe
/// speichern (= rückmelden). Rechte prüft der Server (<c>order.feedback.view</c> bzw.
/// <c>order.feedback.edit</c>); die Rechte der Maske «Auftrag» sind nicht nötig (RF-48).
/// </summary>
[Route("api/v1/order/feedback/tasks")]
public sealed class OrderTaskReportsController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Suchdialog: Etappen nach Statusfenster (RF-20), Auftragsnummer, Dossier und Datum (RF-21),
    /// sortiert nach Auftrags- und Etappennummer, auf dem Server geblättert.
    /// </summary>
    [HttpGet(Name = "OrderTaskReports.Search")]
    [ProducesResponseType<PagedResult<FeedbackTaskListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] int? orderNumber,
        [FromQuery] Guid? dossierId,
        [FromQuery] DateOnly? dateFrom,
        [FromQuery] DateOnly? dateTo,
        [FromQuery] bool reported = false,
        [FromQuery] bool notScheduled = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new SearchFeedbackTasks(orderNumber, dossierId, dateFrom, dateTo, reported, notScheduled, page, pageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Ok» im Suchdialog: der Auftrag der gewählten Etappe mit Rückmeldungen und Vorschlägen (RF-24, RF-25).</summary>
    [HttpGet("{taskId:guid}", Name = "OrderTaskReports.Get")]
    [ProducesResponseType<OrderFeedbackDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrderFeedback(taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// «Speichern»: gleicht die Ist-Zeilen der Etappe ab und meldet sie damit zurück (Status 30).
    /// 409, wenn die Rückmeldung inzwischen geändert oder angelegt wurde.
    /// </summary>
    [HttpPut("{taskId:guid}", Name = "OrderTaskReports.Save")]
    [ProducesResponseType<TaskReportSaved>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Save(Guid taskId, [FromBody] SaveTaskReportRequest body, CancellationToken cancellationToken)
    {
        var saved = await Sender.Send(
            new SaveTaskReport(taskId, body.ExpectedVersion ?? body.Version, body.Description, body.Rows ?? []),
            cancellationToken);
        return saved.IsSuccess ? Ok(new TaskReportSaved(saved.Value)) : Failure(saved);
    }
}
