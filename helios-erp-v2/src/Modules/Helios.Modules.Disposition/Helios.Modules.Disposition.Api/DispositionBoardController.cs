using FluentResults;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Disposition.Api;

/// <summary>Stand einer Etappe aus dem Entwurf der Tafel, mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Version">Versionsmarke der Etappe.</param>
/// <param name="Change">Der Stand, der gelten soll.</param>
/// <param name="AcceptConflicts">«Trotzdem zuteilen»: Konflikte sind bestätigt.</param>
public sealed record SaveTaskSchedulingRequest(uint Version, BoardTaskChange? Change, bool AcceptConflicts);

/// <summary>«Auftrag disponieren» (Modus 2), «Tmp» (1) oder «Auftragsstatus zurücksetzen» (0) für mehrere Etappen.</summary>
/// <param name="Tasks">Die gewählten Etappen mit ihren Versionsmarken.</param>
/// <param name="Mode">0 freigeben, 1 vorläufig disponieren, 2 sperren.</param>
public sealed record SetTasksStateRequest(IReadOnlyList<BoardTaskRef>? Tasks, BoardTaskMode Mode);

/// <summary>Geplante Zuteilungen einer Etappe für die Konfliktprüfung.</summary>
public sealed record CheckBoardConflictsRequest(Guid TaskId, DateOnly DateFrom, DateOnly? DateTo, IReadOnlyList<BoardResourceChange>? Resources);

/// <summary>Ergebnis von «Transfer manuell»: der Text unter dem Knopf («300-00001-A1 erfolgreich übermittelt!»).</summary>
/// <param name="Message">Ergebnistext.</param>
public sealed record TabletTransferResponse(string Message);

/// <summary>
/// Maske «Disposition» (Menüschlüssel <c>Scheduling</c>; Entwurf Disposition 8.3): Lesemodell der
/// Tafel, Speichern je Etappe, Sammelbefehle und Konfliktprüfung. Rechte prüft der Server
/// (<c>disposition.board.view</c>, <c>disposition.board.edit</c>; fremder Bereich nur Administrator).
/// </summary>
/// <remarks>
/// Lehnt <c>POST tasks/{taskId}/scheduling</c> wegen Konflikten ab (Regel
/// <c>disposition.board.conflicts</c>, HTTP 422), trägt die Problem-Antwort zusätzlich
/// <c>conflicts</c> (Liste von <see cref="BoardConflictDto"/>) und <c>canAccept</c> (<c>true</c>, wenn
/// eine Bestätigung genügt).
/// </remarks>
[Route("api/v1/disposition/board")]
public sealed class DispositionBoardController(ISender sender) : ApiController(sender)
{
    /// <summary>Die Tafel eines Dispositionsbereichs für einen Tag (<c>days</c> = 1) oder eine Woche (7).</summary>
    [HttpGet("", Name = "DispositionBoard.Get")]
    [ProducesResponseType<BoardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(
        [FromQuery] DateOnly date,
        [FromQuery] Guid departmentId,
        [FromQuery] int days = 1,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetBoard(date, departmentId, days), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Was die angeschlossenen Module und der Benutzer können; was fehlt, blendet die Oberfläche aus.</summary>
    [HttpGet("capabilities", Name = "DispositionBoard.Capabilities")]
    [ProducesResponseType<BoardCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetBoardCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Speichert eine Etappe; liefert die bestätigten Konflikte zur Anzeige.</summary>
    [HttpPost("tasks/{taskId:guid}/scheduling", Name = "DispositionBoard.SaveTask")]
    [ProducesResponseType<TaskSchedulingSaved>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveTask(Guid taskId, [FromBody] SaveTaskSchedulingRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SaveTaskScheduling(taskId, body.Version, body.Change!, body.AcceptConflicts), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : SchedulingFailure(result);
    }

    /// <summary>Sperrt, disponiert vorläufig oder gibt mehrere Etappen frei; ein Ergebnis je Etappe.</summary>
    [HttpPost("tasks/state", Name = "DispositionBoard.SetTasksState")]
    [ProducesResponseType<IReadOnlyList<TaskStateResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetTasksState([FromBody] SetTasksStateRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SetTasksState(body.Tasks!, body.Mode), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Konflikte der geplanten Zuteilungen einer Etappe, ohne zu speichern.</summary>
    [HttpPost("conflicts", Name = "DispositionBoard.CheckConflicts")]
    [ProducesResponseType<IReadOnlyList<BoardConflictDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CheckConflicts([FromBody] CheckBoardConflictsRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CheckBoardConflicts(body.TaskId, body.DateFrom, body.DateTo, body.Resources ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Transfer manuell»: sendet die gespeicherte Etappe an das Tablet; liefert den Ergebnistext für die Tafel.</summary>
    [HttpPost("tasks/{taskId:guid}/tablet-transfer", Name = "DispositionBoard.TransferToTablet")]
    [ProducesResponseType<TabletTransferResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TransferToTablet(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new TransferTaskToTablet(taskId), cancellationToken);
        return result.IsSuccess ? Ok(new TabletTransferResponse(result.Value)) : Failure(result);
    }

    /// <summary>«Transferstatus»: das Protokoll der Übertragung einer Etappe, jüngste Zeile zuerst.</summary>
    [HttpGet("tasks/{taskId:guid}/tablet-log", Name = "DispositionBoard.TabletLog")]
    [ProducesResponseType<IReadOnlyList<MobileTransferLogRow>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TabletLog(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetTaskTransferLog(taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    // Die Problem-Antwort der Regel «Konflikte» trägt die Liste, damit die Oberfläche sie ohne zweiten Aufruf zeigen kann.
    private ObjectResult SchedulingFailure(IResultBase result)
    {
        var failure = Failure(result);
        var error = result.Errors.FirstOrDefault(entry => entry.Metadata.ContainsKey(BoardRules.ConflictsMetadataKey));
        if (error is not null && failure.Value is ProblemDetails problem)
        {
            problem.Extensions[BoardRules.ConflictsMetadataKey] = error.Metadata[BoardRules.ConflictsMetadataKey];
            problem.Extensions[BoardRules.CanAcceptMetadataKey] = error.Metadata.GetValueOrDefault(BoardRules.CanAcceptMetadataKey);
        }

        return failure;
    }
}
