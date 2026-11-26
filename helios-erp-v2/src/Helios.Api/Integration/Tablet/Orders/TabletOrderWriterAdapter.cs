using FluentResults;
using Helios.Modules.Order.Application.Feedback.Integration;
using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Tablet.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Tablet.Orders;

/// <summary>
/// Adapter des Ports <see cref="ITabletOrderWriter"/> (Tablet → Auftrag, Schreiben; Entwurf XOR 6.1):
/// Übertragungsstatus über <see cref="SetTaskTransferStatus"/> (je höchstens 200 Etappen), Rückdatei
/// über <see cref="ApplyTabletReturn"/> (eine Klammer im Auftrag). Fehler kommen unverändert zurück;
/// keine Fachregel.
/// </summary>
internal sealed class TabletOrderWriterAdapter(ISender sender) : ITabletOrderWriter
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    /// <remarks>Mehr als 200 Änderungen gehen in mehreren Befehlen (je eine Klammer); jeder Befehl ist wiederholbar.</remarks>
    public async Task<Result<int>> SetTransferStatusAsync(IReadOnlyList<TabletStatusChange> changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var changed = 0;
        foreach (var chunk in changes.DistinctBy(change => change.TaskId).Chunk(TabletIntegrationSupport.MaxIds))
        {
            var result = await sender.Send(
                new SetTaskTransferStatus(chunk
                    .Select(change => new TaskTransferStatusChange(change.TaskId, change.OnlyIfIn, change.NewStatus))
                    .ToList()),
                cancellationToken);
            if (result.IsFailed)
            {
                return Result.Fail<int>(result.Errors);
            }

            changed += result.Value;
        }

        return Result.Ok(changed);
    }

    /// <inheritdoc />
    public async Task<Result<TabletBookingResult>> ApplyReturnAsync(TabletBooking booking, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        var input = new TabletReturnInput(
            booking.TaskId,
            booking.Resources
                .Select(row => new TabletResourceRow(
                    row.AssignmentId,
                    row.ResourceKind,
                    row.ResourceId,
                    row.FunctionId,
                    row.DateFrom,
                    row.DateTo,
                    row.TimeFrom,
                    row.TimeTo,
                    row.Hours,
                    row.Kilometres,
                    row.BreakHours))
                .ToList(),
            booking.Materials.Select(material => new TabletMaterialRow(material.ItemId, material.Quantity)).ToList(),
            booking.RaiseStatus);

        var result = await sender.Send(new ApplyTabletReturn(input), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<TabletBookingResult>(result.Errors);
        }

        var booked = result.Value;
        return Result.Ok(new TabletBookingResult(
            booked.ReportId ?? Guid.Empty,
            booked.ChangedRows + booked.ChangedPositions + booked.AddedPositions,
            booked.Warnings));
    }
}
