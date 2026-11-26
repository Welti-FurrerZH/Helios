using FluentResults;
using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Tablet.Application.Inbound;
using MediatR;

namespace Helios.Api.Integration.Tablet.Orders;

/// <summary>
/// Adapter des Ports <see cref="ITabletReportRowSource"/> (Tablet → Auftrag, nur Vergleich V4; Entwurf XOR
/// 7.3): Werte der Ist-Zeilen einer Etappe aus <see cref="FindTabletTask"/>. Keine Fachregel; Fehler kommen
/// unverändert zurück, eine unbekannte Etappe ergibt eine leere Liste.
/// </summary>
internal sealed class TabletReportRowSourceAdapter(ISender sender) : ITabletReportRowSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TabletReportRowValues>>> ListAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken)
    {
        var found = await sender.Send(new FindTabletTask(orderNumber, taskNumber), cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TabletReportRowValues>>(found.Errors);
        }

        if (found.Value is not { } task)
        {
            return Result.Ok<IReadOnlyList<TabletReportRowValues>>([]);
        }

        return Result.Ok<IReadOnlyList<TabletReportRowValues>>(task.ReportRows
            .Select(row => new TabletReportRowValues(
                row.RowId,
                row.AssignmentId,
                row.ResourceKind,
                row.ResourceId,
                row.DateFrom,
                row.HoursWorked,
                row.Kilometres,
                row.BreakHours,
                row.Origin,
                row.IsLocked))
            .ToList());
    }
}
