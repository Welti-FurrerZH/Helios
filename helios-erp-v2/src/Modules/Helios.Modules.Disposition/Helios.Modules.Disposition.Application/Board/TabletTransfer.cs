using System.Globalization;
using FluentResults;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.Board;

// Knöpfe «Transfer manuell» und «Transferstatus» der Tafel (Original: Scheduling.resolved.xml:611-613,
// xsSchedulingManager.cs:605-683; Entwurf XOR 5.6, 8.4). Die Tafel überträgt nicht selbst: Sie ruft
// den Port IMobilePaperTransfer (Adapter des Hosts auf «TransferTaskNow» des Moduls Tablet) bzw.
// IMobileTransferLog (auf «ListTaskTransferEvents»). Ob eine Etappe gesendet werden darf (markiert,
// Teamleiter, nicht abgeschlossen), entscheidet das Modul Tablet; der Adapter meldet eine Ablehnung
// als Fehler einer Geschäftsregel mit dem Grund als Text.

/// <summary>
/// «Transfer manuell»: sendet die gespeicherte Etappe sofort an das Tablet. Ergebnis ist der Text unter
/// dem Knopf wie im Original («300-00001-A1 erfolgreich übermittelt!»); eine Ablehnung kommt als Fehler
/// mit dem Grund.
/// </summary>
/// <param name="TaskId">Die Etappe.</param>
public sealed record TransferTaskToTablet(Guid TaskId) : ICommand<string>;

/// <summary>«Transferstatus»: das Protokoll der Übertragung einer Etappe, jüngste Zeile zuerst.</summary>
/// <param name="TaskId">Die Etappe.</param>
public sealed record GetTaskTransferLog(Guid TaskId) : IQuery<IReadOnlyList<MobileTransferLogRow>>;

/// <summary>Texte und Schreibweisen der Übertragung an das Tablet.</summary>
public static class TabletTransferText
{
    /// <summary>Kennung der Etappe auf dem Tablet wie im Original (<c>udf_ORDE_FormatOrderNo</c> + «-A» + Etappe): «300-00001-A1».</summary>
    public static string ExternalOrderId(int orderNumber, int taskNumber) =>
        string.Create(CultureInfo.InvariantCulture, $"{BoardText.OrderNumber(orderNumber)}-A{taskNumber}");

    /// <summary>Ergebnistext nach dem Senden (Original: «… erfolgreich übermittelt!»).</summary>
    public static string Sent(int orderNumber, int taskNumber) => $"{ExternalOrderId(orderNumber, taskNumber)} erfolgreich übermittelt!";

    public const string TaskMissingMessage = "Die Etappe gibt es nicht (mehr).";
}

public sealed class TransferTaskToTabletHandler(
    IMobilePaperTransfer transfer,
    IBoardTaskLookup lookup,
    IDispositionNames names,
    ICurrentUser currentUser)
    : ICommandHandler<TransferTaskToTablet, string>
{
    public async Task<Result<string>> Handle(TransferTaskToTablet command, CancellationToken cancellationToken)
    {
        // Wie im Original speichert «Transfer manuell» die Tafel: dafür braucht es das Recht zum Ändern.
        // Das Recht «tablet.transfer.send» prüft das Modul Tablet.
        var permission = DispositionPermissions.EnsurePermission(currentUser, DispositionPermissions.BoardEdit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (command.TaskId == Guid.Empty)
        {
            return Result.Fail(new ValidationError(nameof(command.TaskId), "Bitte eine Bestellung wählen."));
        }

        if (!transfer.IsAvailable)
        {
            return Result.Fail(IntegrationErrors.Unavailable(UnavailableMobilePaperTransfer.PortName));
        }

        var read = await lookup.GetTasksAsync([command.TaskId], cancellationToken);
        if (read.IsFailed)
        {
            return Result.Fail(read.Errors);
        }

        var task = read.Value.FirstOrDefault(entry => entry.TaskId == command.TaskId);
        if (task is null)
        {
            return Result.Fail(new NotFoundError(TabletTransferText.TaskMissingMessage));
        }

        var userDepartment = await BoardAccess.UserDepartmentAsync(names, currentUser, cancellationToken);
        var allowed = BoardAccess.EnsureDepartment(names, currentUser, task.SchedulingDepartmentId, userDepartment);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var sent = await transfer.SendAsync(task.TaskId, null, cancellationToken);
        return sent.IsSuccess
            ? Result.Ok(TabletTransferText.Sent(task.OrderNumber, task.TaskNumber))
            : Result.Fail(sent.Errors);
    }
}

public sealed class GetTaskTransferLogHandler(IMobileTransferLog log, ICurrentUser currentUser)
    : IQueryHandler<GetTaskTransferLog, IReadOnlyList<MobileTransferLogRow>>
{
    public async Task<Result<IReadOnlyList<MobileTransferLogRow>>> Handle(GetTaskTransferLog query, CancellationToken cancellationToken)
    {
        // Das Protokoll trägt keine Inhalte der Etappe; wer die Tafel sieht, sieht es (das Modul Tablet
        // verlangt zusätzlich «tablet.transfer.view»).
        var permission = DispositionPermissions.EnsurePermission(currentUser, DispositionPermissions.BoardView);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (query.TaskId == Guid.Empty)
        {
            return Result.Fail(new ValidationError(nameof(query.TaskId), "Bitte eine Bestellung wählen."));
        }

        var rows = await log.ListAsync(query.TaskId, cancellationToken);
        if (rows.IsFailed)
        {
            return Result.Fail(rows.Errors);
        }

        return Result.Ok<IReadOnlyList<MobileTransferLogRow>>(rows.Value.OrderByDescending(row => row.OccurredAt).ToList());
    }
}
