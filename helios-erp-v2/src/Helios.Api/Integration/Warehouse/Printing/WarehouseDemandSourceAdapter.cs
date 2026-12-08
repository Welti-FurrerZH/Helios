using FluentResults;
using Helios.Modules.Order.Application.Integration.Warehouse;
using Helios.Modules.Warehouse.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Printing;

/// <summary>
/// <see cref="IWarehouseDemandSource"/> (P-L5, Entwurf «Lager» 6.1): <c>ListWarehouseDemand</c> des Auftrags
/// (R-L53). Die Fehler des Angebots (Zeitraum, zu viele Zeilen) gehen unverändert an die Liste; sie
/// tragen Regelnamen und Meldungen für den Benutzer.
/// </summary>
internal sealed class WarehouseDemandSourceAdapter(ISender sender) : IWarehouseDemandSource
{
    public bool IsAvailable => true;

    public async Task<Result<IReadOnlyList<WarehouseDemandRow>>> ListDemandAsync(
        DateOnly from,
        DateOnly to,
        Guid departmentId,
        int groupTypeNumber,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListWarehouseDemand(from, to, departmentId, groupTypeNumber), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<IReadOnlyList<WarehouseDemandRow>>(result.Errors);
        }

        IReadOnlyList<WarehouseDemandRow> rows = result.Value
            .Select(row => new WarehouseDemandRow(
                row.OrderId,
                row.OrderNumber,
                row.TaskId,
                row.TaskNumber,
                row.DateFrom,
                row.CustomerId,
                row.ItemId,
                row.Quantity))
            .ToList();
        return Result.Ok(rows);
    }
}
