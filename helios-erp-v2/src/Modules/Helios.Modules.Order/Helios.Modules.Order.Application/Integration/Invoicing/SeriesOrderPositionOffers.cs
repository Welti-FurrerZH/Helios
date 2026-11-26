using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Integration.Invoicing;

// Angebot des Auftrags an die Serienfakturierung (Port ISeriesOrderPositionSource der Rechnung;
// Befund serie/B1, B2; Nachzug N2). Ohne Route, nur über ISender, nur Anmeldung (Vertrag M-9),
// wiederholbar (Vertrag S-3), höchstens 200 Aufträge je Aufruf (Vertrag K-6). Liest nur.

/// <summary>
/// Datenzugriff des Angebots <see cref="ListSeriesOrderPositions"/>: Etappen und Positionen von höchstens
/// 200 Aufträgen über die Indizes <c>order_tasks(order_id, number)</c> und <c>order_positions(order_id)</c>.
/// Nur Zeilen des aktuellen Mandanten, nur nicht gelöschte, nur von nicht gelöschten Aufträgen; ohne
/// Verfolgung.
/// </summary>
public interface IOrderSeriesPositionStore
{
    /// <summary>Die nicht gelöschten Etappen dieser Aufträge mit ihrer Nummer.</summary>
    Task<IReadOnlyList<SeriesOrderTaskDto>> ListTasksAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);

    /// <summary>Die nicht gelöschten Positionen dieser Aufträge in jedem Status (auch 35, 45 und 99).</summary>
    Task<IReadOnlyList<SeriesOrderPositionDto>> ListPositionsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);
}

/// <summary>Eine Etappe eines Auftrags: Nummer für Dokumentnr. und Gruppenkopf «M…» der Serienrechnung (R-90).</summary>
public sealed record SeriesOrderTaskDto(Guid TaskId, Guid OrderId, int TaskNumber);

/// <summary>
/// Eine nicht gelöschte Position, gleich welcher Status: Preis, Rabatt und Menge so, wie sie am Auftrag
/// stehen (Original <c>usp_INVOv3_InitNewInvoiceSeries.sql:758-761</c>, <c>:913-1027</c>).
/// </summary>
/// <param name="Sequence">Reihenfolge der Erfassung in der Etappe; danach wählt die Serie, welche Position je Artikel zählt.</param>
/// <param name="GroupTypeNumber">Art der Artikelgruppe (Momentaufnahme an der Position).</param>
/// <param name="IsWarehouseRent">Kennzeichen «Lagermiete» der Artikelgruppe.</param>
/// <param name="Quantity">Bestellte Menge.</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="UnitPriceForeign">Preis in der Währung des Auftrags.</param>
/// <param name="Status">Status der Position (zur Auskunft; die Serie filtert nicht danach).</param>
public sealed record SeriesOrderPositionDto(
    Guid PositionId,
    Guid OrderId,
    Guid TaskId,
    int Sequence,
    Guid ItemId,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    decimal Quantity,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent,
    int Status)
{
    /// <summary>Art der Preiszeile aus Artikelgruppe und «Lagermiete», wie an der Position (<c>OrderPosition.Kind</c>).</summary>
    public PriceLineKind Kind => PriceLineKinds.FromItemGroup(GroupTypeNumber, IsWarehouseRent);
}

/// <summary>Etappen und Positionen der angefragten Aufträge; unbekannte und gelöschte Aufträge fehlen.</summary>
public sealed record SeriesOrderPositionsDto(IReadOnlyList<SeriesOrderTaskDto> Tasks, IReadOnlyList<SeriesOrderPositionDto> Positions);

/// <summary>
/// Etappen (mit Nummer) und nicht gelöschte Positionen jedes Status dieser Aufträge, für Preis, Rabatt und
/// Dokumentnr. der Mietpositionen und für die Gebühren der Serienrechnung. Die fakturierbaren Positionen
/// (<see cref="ListBillablePositions"/>, R-11) taugen dafür nicht: Nach der ersten Einzelrechnung mit Miete
/// steht die Miet-Position auf 35 bzw. 45, nach «Aufträge schliessen» auf 99 (Befund serie/B1).
/// Höchstens 200 Aufträge je Aufruf; Etappen nach Auftrag und Nummer, Positionen nach Auftrag, Etappe und
/// Reihenfolge der Erfassung.
/// </summary>
public sealed record ListSeriesOrderPositions(IReadOnlyList<Guid> OrderIds) : IQuery<SeriesOrderPositionsDto>;

public sealed class ListSeriesOrderPositionsValidator : AbstractValidator<ListSeriesOrderPositions>
{
    public ListSeriesOrderPositionsValidator() =>
        RuleFor(query => query.OrderIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
}

public sealed class ListSeriesOrderPositionsHandler(IOrderSeriesPositionStore store, ICurrentUser currentUser)
    : IQueryHandler<ListSeriesOrderPositions, SeriesOrderPositionsDto>
{
    public async Task<Result<SeriesOrderPositionsDto>> Handle(ListSeriesOrderPositions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var orderIds = query.OrderIds.Distinct().ToList();
        var tasks = await store.ListTasksAsync(orderIds, cancellationToken);
        var positions = await store.ListPositionsAsync(orderIds, cancellationToken);

        // Feste Reihenfolge, gleich wie die Datenbank liefert: Sie entscheidet in der Serie, welche Position
        // je Etappe und Artikel zählt (das Original nimmt TOP 1 ohne Ordnung, :758-761).
        IReadOnlyList<SeriesOrderTaskDto> orderedTasks = tasks
            .OrderBy(task => task.OrderId)
            .ThenBy(task => task.TaskNumber)
            .ThenBy(task => task.TaskId)
            .ToList();
        IReadOnlyList<SeriesOrderPositionDto> orderedPositions = positions
            .OrderBy(position => position.OrderId)
            .ThenBy(position => position.TaskId)
            .ThenBy(position => position.Sequence)
            .ThenBy(position => position.PositionId)
            .ToList();
        return Result.Ok(new SeriesOrderPositionsDto(orderedTasks, orderedPositions));
    }
}
