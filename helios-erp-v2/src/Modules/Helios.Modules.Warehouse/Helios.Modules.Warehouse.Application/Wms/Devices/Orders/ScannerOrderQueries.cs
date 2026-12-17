using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Orders;

/// <summary>
/// Auftragsliste (WR-S30, 5.3 Schritt 1): die Etappen von Teil 1 (Standort des Benutzers, Datum heute bis nächster
/// Arbeitstag, frei oder eigene Annahme), sortiert nach Datum und Auftrags-Nr. Berichtigt B-S10: Das Original sortierte
/// und verwarf das Ergebnis (<c>OrderViewModel.cs:170-171</c>).
/// </summary>
public sealed class ListScannerOrdersHandler(
    IWmsDeviceOrders deviceOrders,
    IWarehouseNames names,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<ListScannerOrders, IReadOnlyList<ScannerOrderDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ScannerOrderDto>>> Handle(ListScannerOrders request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.View);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var user = ScannerOrderSupport.UserOf(currentUser);
        if (user.IsFailed)
        {
            return user.ToResult<IReadOnlyList<ScannerOrderDto>>();
        }

        var rows = await deviceOrders.ListAsync(request.Direction, user.Value, clock.Today, cancellationToken).ConfigureAwait(false);
        var holders = rows.Select(row => row.LockedByUserId).OfType<Guid>().Distinct().ToList();
        var holderNames = new Dictionary<Guid, string>();
        if (holders.Count > 0 && names.IsAvailable)
        {
            foreach (var name in await names.GetUsersAsync(holders, cancellationToken).ConfigureAwait(false))
            {
                holderNames[name.Id] = name.DisplayName;
            }
        }

        IReadOnlyList<ScannerOrderDto> result = rows
            .OrderBy(row => row.Date)
            .ThenBy(row => row.OrderNumber)
            .ThenBy(row => row.TaskNumber)
            .Select(row => new ScannerOrderDto(
                row.TaskId,
                row.OrderId,
                BookingFormat.OrderTask(row.OrderNumber, row.TaskNumber),
                row.ClientName,
                row.Date,
                row.Remarks,
                row.InProgress,
                row.LockedByUserId == user.Value,
                row.LockedByUserId is { } holder ? holderNames.GetValueOrDefault(holder, string.Empty) : null))
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Positionen zur Ansicht (5.3 Schritt 3): Soll, Ist, Farbe und Fachhinweise wie die Liste (WR-S32). Hat der Bearbeiter
/// der Etappe schon eine Liste, zeigt die Ansicht deren Stand (wie heute die Zwischenstände,
/// <c>usp_WMS_SD_ORDE_GetOrderDetailList.sql:191-198</c>); sonst die Positionen ohne Scans.
/// </summary>
public sealed class GetScannerOrderLinesHandler(
    IWmsTaskDirectory tasks,
    IScanDraftRepository drafts,
    IScanDraftViews views,
    ICurrentUser currentUser)
    : IQueryHandler<GetScannerOrderLines, ScannerOrderLinesDto>
{
    /// <inheritdoc />
    public async Task<Result<ScannerOrderLinesDto>> Handle(GetScannerOrderLines request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.View);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var user = ScannerOrderSupport.UserOf(currentUser);
        if (user.IsFailed)
        {
            return user.ToResult<ScannerOrderLinesDto>();
        }

        var task = await tasks.GetTaskAsync(request.TaskId, cancellationToken).ConfigureAwait(false);
        if (task is null || task.IsDeleted)
        {
            return Result.Fail<ScannerOrderLinesDto>(ScannerOrderSupport.TaskNotFound(request.TaskId));
        }

        var function = ScanFunctionTexts.FunctionOf(request.Direction);
        var lockedHere = task.LockedByUserId is not null && task.LockedDirection == request.Direction;
        var draft = await drafts.FindForTaskAsync(request.TaskId, function, cancellationToken).ConfigureAwait(false);

        // Nur die Liste des Bearbeiters gilt; ohne Annahme eine leere Liste, die nie gespeichert wird.
        var shown = draft is not null && lockedHere && draft.UserId == task.LockedByUserId
            ? draft
            : ScanDraft.OpenForTask(ScanDraftId.New(), user.Value, function, task.OrderId, task.TaskId);
        var view = await views.BuildAsync(shown, null, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new ScannerOrderLinesDto(
            task.TaskId,
            view.Title,
            lockedHere && task.LockedByUserId == user.Value,
            view.Items));
    }
}
