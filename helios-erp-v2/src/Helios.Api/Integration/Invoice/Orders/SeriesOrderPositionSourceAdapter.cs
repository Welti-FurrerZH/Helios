using FluentResults;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Order.Application.Integration.Invoicing;
using MediatR;

namespace Helios.Api.Integration.Invoice.Orders;

/// <summary>
/// Adapter des Ports <see cref="ISeriesOrderPositionSource"/> (Serienfakturierung → Auftrag; Befund
/// serie/B1, B2; Nachzug N2): fragt das Modul Aufträge über <see cref="ListSeriesOrderPositions"/> und
/// übersetzt die Datensätze. Eine Fachregel enthält er nicht: Welche Position je Etappe und Artikel zählt,
/// entscheidet die Serie nach <see cref="SeriesOrderPosition.Sequence"/>.
/// </summary>
/// <remarks>
/// Ein Aufruf mit allen Aufträgen, über 200 aufgeteilt (Vertrag K-2, K-6). Scheitert ein Paket, reicht der
/// Adapter den Fehler unverändert durch; die Serie macht dann die Rechnungen dieser Aufträge nicht
/// speicherbar, statt mit der Preisliste weiterzurechnen.
/// </remarks>
internal sealed class SeriesOrderPositionSourceAdapter(ISender sender) : ISeriesOrderPositionSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<SeriesOrderPositions>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        var tasks = new List<SeriesOrderTask>();
        var positions = new List<SeriesOrderPosition>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(orderIds))
        {
            var found = await sender.Send(new ListSeriesOrderPositions(chunk), cancellationToken);
            if (found.IsFailed)
            {
                return Result.Fail<SeriesOrderPositions>(found.Errors);
            }

            tasks.AddRange(found.Value.Tasks.Select(task => new SeriesOrderTask(task.TaskId, task.OrderId, task.TaskNumber)));
            positions.AddRange(found.Value.Positions.Select(ToPosition));
        }

        return tasks.Count == 0 && positions.Count == 0
            ? Result.Ok(SeriesOrderPositions.Empty)
            : Result.Ok(new SeriesOrderPositions(tasks, positions));
    }

    private static SeriesOrderPosition ToPosition(SeriesOrderPositionDto position) =>
        new(
            position.PositionId,
            position.OrderId,
            position.TaskId,
            position.ItemId,
            position.Kind,
            position.Quantity,
            position.UnitPrice,
            position.UnitPriceForeign,
            position.DiscountPercent,
            position.Sequence);
}
