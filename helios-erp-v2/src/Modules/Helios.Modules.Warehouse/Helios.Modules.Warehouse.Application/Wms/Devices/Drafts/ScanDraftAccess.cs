using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;

/// <summary>
/// Gemeinsame Prüfungen der Befehle auf Scanlisten: angemeldeter Benutzer, eigene Liste (WR-S20), Recht der Funktion
/// (WR-S06) und bei Aufträgen die Sperre der Etappe durch den Benutzer (WR-S36).
/// </summary>
internal static class ScanDraftAccess
{
    /// <summary>Text, wenn die Etappe nicht (in dieser Richtung) angenommen ist; gleich bei S3 (<c>ScannerOrderSupport.NotMine</c>).</summary>
    public const string NotAcceptedText = "Dieser Auftrag ist nicht angenommen. Bitte zuerst annehmen.";

    /// <summary>Id des angemeldeten Benutzers.</summary>
    public static Result<Guid> UserOf(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.IsAuthenticated && currentUser.Id is { } id && id.Value != Guid.Empty
            ? Result.Ok(id.Value)
            : Result.Fail<Guid>(new UnauthorizedError());
    }

    /// <summary>Benutzer mit Recht.</summary>
    public static Result<Guid> UserWith(ICurrentUser currentUser, string permission)
    {
        var user = UserOf(currentUser);
        if (user.IsFailed)
        {
            return user;
        }

        var allowed = WarehousePermissions.EnsurePermission(currentUser, permission);
        return allowed.IsFailed ? allowed.ToResult<Guid>() : user;
    }

    /// <summary>Die Liste des Benutzers; fremde Listen gibt es für ihn nicht (404).</summary>
    public static async Task<Result<ScanDraft>> OwnDraftAsync(
        IScanDraftRepository drafts,
        Guid draftId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var draft = await drafts.GetAsync(ScanDraftId.From(draftId), cancellationToken).ConfigureAwait(false);
        return draft is not null && draft.UserId == userId
            ? Result.Ok(draft)
            : Result.Fail<ScanDraft>(WmsErrors.NotFound("Scanliste", draftId));
    }

    /// <summary>Eigene Liste und Recht ihrer Funktion.</summary>
    public static async Task<Result<(Guid UserId, ScanDraft Draft)>> OwnDraftWithRightAsync(
        IScanDraftRepository drafts,
        ICurrentUser currentUser,
        Guid draftId,
        CancellationToken cancellationToken)
    {
        var user = UserOf(currentUser);
        if (user.IsFailed)
        {
            return user.ToResult<(Guid, ScanDraft)>();
        }

        var draft = await OwnDraftAsync(drafts, draftId, user.Value, cancellationToken).ConfigureAwait(false);
        if (draft.IsFailed)
        {
            return draft.ToResult<(Guid, ScanDraft)>();
        }

        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.ForFunction(draft.Value.Function));
        return allowed.IsFailed ? allowed.ToResult<(Guid, ScanDraft)>() : Result.Ok((user.Value, draft.Value));
    }

    /// <summary>
    /// WR-S36: Eine Auftragsliste ändert nur, wer die Etappe in dieser Richtung angenommen hat (heute prüft keine
    /// Prozedur die Sperre, VF-S18). Liefert die Etappe (für den Lagerkunden); freie Listen: <c>null</c>.
    /// </summary>
    public static async Task<Result<WmsTaskView?>> TaskOfAsync(
        IWmsTaskDirectory tasks,
        ScanDraft draft,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (draft.TaskId is not { } taskId || ScanFunctionTexts.DirectionOf(draft.Function) is not { } direction)
        {
            return Result.Ok<WmsTaskView?>(null);
        }

        var task = await tasks.GetTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (task is null || task.IsDeleted)
        {
            return Result.Fail<WmsTaskView?>(WmsErrors.Rule(WmsRuleNames.TaskNotFound, "Die Etappe gibt es nicht mehr."));
        }

        if (task.LockedByUserId != userId || task.LockedDirection != direction)
        {
            // Nicht (in dieser Richtung) angenommen: Regel wie S3 (TaskNotLocked); fremde Sperre: TaskLocked mit Namen.
            return task.LockedByUserId is null || task.LockedByUserId == userId
                ? Result.Fail<WmsTaskView?>(WmsErrors.Rule(WmsRuleNames.TaskNotLocked, NotAcceptedText))
                : Result.Fail<WmsTaskView?>(WmsErrors.Rule(WmsRuleNames.TaskLocked, WmsDeviceOrders.LockedText(task.LockedByName ?? string.Empty)));
        }

        return Result.Ok<WmsTaskView?>(task);
    }
}
