using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Orders;

/// <summary>
/// «Annehmen» (WR-S31, 5.3 Schritt 2): Teil 1 setzt Sperre und Bearbeitungsstand, S3 legt die Scanliste an; gespeichert
/// wird einmal im Befehl. Bei gleichzeitigem Annehmen gewinnt der erste («Dieser Auftrag ist in Bearbeitung von
/// ‹Name›»). Eine eigene Annahme derselben Richtung öffnet die bestehende Liste (Fortsetzen, auch auf einem anderen
/// Gerät, 5.3 Schritt 4). Gilt auch für «Auftrag Einlagern» (B-S08: heute dort ohne Annehmen scanbar, VF-S07).
/// </summary>
public sealed class AcceptScannerOrderHandler(
    IWmsDeviceOrders deviceOrders,
    IWmsTaskDirectory tasks,
    IScanDraftRepository drafts,
    IScanDraftViews views,
    IStockBookingSession session,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<AcceptScannerOrder, ScanDraftDto>
{
    /// <inheritdoc />
    public async Task<Result<ScanDraftDto>> Handle(AcceptScannerOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.Edit);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var user = ScannerOrderSupport.UserOf(currentUser);
        if (user.IsFailed)
        {
            return user.ToResult<ScanDraftDto>();
        }

        var userId = user.Value;
        var task = await tasks.GetTaskAsync(request.TaskId, cancellationToken).ConfigureAwait(false);
        if (task is null || task.IsDeleted)
        {
            return Result.Fail<ScanDraftDto>(ScannerOrderSupport.TaskNotFound(request.TaskId));
        }

        // Eine Richtung zur Zeit (Teil 1 WR-51): Die eigene Annahme der anderen Richtung würde Teil 1 stillschweigend
        // umstellen und ihre Liste liegen lassen; eine fremde wird wie in 5.3 gemeldet.
        if (task.LockedByUserId is { } holder && task.LockedDirection is { } lockedDirection && lockedDirection != request.Direction)
        {
            return Result.Fail<ScanDraftDto>(WmsErrors.Rule(
                WmsRuleNames.TaskLocked,
                holder == userId
                    ? $"Sie bearbeiten diesen Auftrag schon im {ScannerOrderSupport.DirectionText(lockedDirection)}; bitte zuerst abschliessen oder abbrechen."
                    : ScannerOrderSupport.LockedBy(task.LockedByName)));
        }

        var held = await deviceOrders.GetLockAsync(request.TaskId, request.Direction, cancellationToken).ConfigureAwait(false);
        if (held is not null && held.UserId != userId)
        {
            return Result.Fail<ScanDraftDto>(WmsErrors.Rule(WmsRuleNames.TaskLocked, ScannerOrderSupport.LockedBy(held.UserName)));
        }

        if (held is null)
        {
            var accepted = await deviceOrders.AcceptAsync(request.TaskId, request.Direction, userId, cancellationToken).ConfigureAwait(false);
            if (accepted.IsFailed)
            {
                session.DiscardUnsavedChanges();
                var other = await deviceOrders.GetLockAsync(request.TaskId, request.Direction, cancellationToken).ConfigureAwait(false);
                return ScannerOrderSupport.DeviceText(accepted, other?.UserName ?? task.LockedByName).ToResult<ScanDraftDto>();
            }
        }

        var function = ScanFunctionTexts.FunctionOf(request.Direction);
        var draft = await drafts.FindForTaskAsync(request.TaskId, function, cancellationToken).ConfigureAwait(false);
        if (draft is not null && draft.UserId != userId)
        {
            // Liste eines früheren Bearbeiters, dessen Sperre ohne Verwerfen endete: Sie gilt nicht mehr.
            drafts.Remove(draft);
            draft = null;
        }

        if (draft is null)
        {
            try
            {
                draft = ScanDraft.OpenForTask(ScanDraftId.New(), userId, function, task.OrderId, task.TaskId);
            }
            catch (DomainException exception)
            {
                session.DiscardUnsavedChanges();
                return Result.Fail<ScanDraftDto>(WmsErrors.FromException(exception));
            }

            drafts.Add(draft);
        }

        return Result.Ok(await views.BuildAsync(draft, clock.UtcNow, cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>
/// «Löschen» (Abbrechen, WR-S38; 5.4 Schritt 4): Teil 1 setzt Sperre und Bearbeitungsstand zurück und ruft dabei
/// <see cref="ScanDraftReleaseHook"/>, der die Liste verwirft. Nur der Bearbeiter (WR-S36); ein anderer erhält «Dieser
/// Auftrag ist in Bearbeitung von ‹Name›» statt einer Ausnahme (VF-S12). Ohne Sperre wird nur die eigene Liste
/// verworfen (wiederholbar).
/// </summary>
public sealed class ReleaseScannerOrderHandler(
    IWmsDeviceOrders deviceOrders,
    IScanDraftRepository drafts,
    IStockBookingSession session,
    ICurrentUser currentUser)
    : ICommandHandler<ReleaseScannerOrder>
{
    /// <inheritdoc />
    public async Task<Result> Handle(ReleaseScannerOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.Edit);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var user = ScannerOrderSupport.UserOf(currentUser);
        if (user.IsFailed)
        {
            return user.ToResult();
        }

        var userId = user.Value;
        var held = await deviceOrders.GetLockAsync(request.TaskId, request.Direction, cancellationToken).ConfigureAwait(false);
        if (held is not null && held.UserId != userId)
        {
            return Result.Fail(WmsErrors.Rule(WmsRuleNames.TaskLocked, ScannerOrderSupport.LockedBy(held.UserName)));
        }

        var released = await deviceOrders
            .ReleaseAsync(request.TaskId, request.Direction, userId, isAdministrator: false, cancellationToken)
            .ConfigureAwait(false);
        if (released.IsFailed)
        {
            session.DiscardUnsavedChanges();
            return released;
        }

        if (held is null)
        {
            // Ohne Sperre ruft Teil 1 den Haken nicht: eine liegengebliebene eigene Liste trotzdem verwerfen.
            var draft = await drafts.FindForTaskAsync(request.TaskId, ScanFunctionTexts.FunctionOf(request.Direction), cancellationToken)
                .ConfigureAwait(false);
            if (draft is not null && draft.UserId == userId)
            {
                drafts.Remove(draft);
            }
        }

        return Result.Ok();
    }
}

/// <summary>
/// «Zwischenspeichern» bei «Auftrag Einlagern» (WR-S37; <c>OrderMoveInViewModel.cs:99-132</c>): Die offenen Zeilen
/// erhalten das gescannte Fach und die nächste Nummer. Verlangt die eigene Annahme (WR-S36), ein Fach und mindestens
/// eine offene Zeile.
/// </summary>
public sealed class CommitReceiptBatchHandler(
    IWmsDeviceOrders deviceOrders,
    IScanDraftRepository drafts,
    IScanDraftViews views,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<CommitReceiptBatch, ScanDraftDto>
{
    /// <inheritdoc />
    public async Task<Result<ScanDraftDto>> Handle(CommitReceiptBatch request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.Edit);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var user = ScannerOrderSupport.UserOf(currentUser);
        if (user.IsFailed)
        {
            return user.ToResult<ScanDraftDto>();
        }

        var draft = await drafts.GetAsync(ScanDraftId.From(request.DraftId), cancellationToken).ConfigureAwait(false);
        if (draft is null || draft.UserId != user.Value)
        {
            var missing = WmsErrors.NotFound("Scanliste", request.DraftId);
            missing.WithMetadata(Shared.Application.Errors.BusinessRuleError.RuleMetadataKey, ScanRuleNames.DraftNotFound);
            return Result.Fail<ScanDraftDto>(missing);
        }

        if (draft.Function != ScanFunction.OrderReceipt || draft.TaskId is not { } taskId)
        {
            return Result.Fail<ScanDraftDto>(WmsErrors.Rule(
                ScanRuleNames.FunctionInvalid,
                "Zwischenspeichern gibt es nur bei «Auftrag Einlagern»."));
        }

        var mine = await ScannerOrderSupport
            .EnsureOwnLockAsync(deviceOrders, taskId, WmsDirection.Receipt, user.Value, cancellationToken)
            .ConfigureAwait(false);
        if (mine.IsFailed)
        {
            return mine;
        }

        try
        {
            draft.CommitBatch();
        }
        catch (DomainException exception)
        {
            return Result.Fail<ScanDraftDto>(WmsErrors.FromException(exception));
        }

        return Result.Ok(await views.BuildAsync(draft, clock.UtcNow, cancellationToken).ConfigureAwait(false));
    }
}
