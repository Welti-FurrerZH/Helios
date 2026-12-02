using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Warehouse;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Integration.Warehouse;

// Angebote des Auftrags an das Lager (Entwurf Lager 6.4, VL-2; Paket LZ der Lager-Welle W2). Ohne
// Route, nur über ISender (Adapter WarehouseOrderGatewayAdapter und WarehouseDemandSourceAdapter im
// Host, Pakete LB und LD); sie verlangen deshalb nur eine Anmeldung (Vertrag M-9), sind wiederholbar
// (Vertrag S-3) und nehmen höchstens 200 Ids je Aufruf (Vertrag K-6). Die Felder der Datensätze
// entsprechen eins zu eins denen von Port P-L1 bzw. P-L5 des Lagers.

// ---------------------------------------------------------------------------
// Datensätze
// ---------------------------------------------------------------------------

/// <summary>Etappe mit auszulagernden Positionen («aus Auftrag übernehmen», R-L27).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderId">Ihr Auftrag.</param>
/// <param name="OrderNumber">Nummer des Auftrags.</param>
/// <param name="TaskNumber">Nummer der Etappe.</param>
/// <param name="DateFrom">«Datum von» der Etappe.</param>
/// <param name="DossierId">Dossier des Auftrags.</param>
/// <param name="CustomerId">Debitor des Auftrags.</param>
/// <param name="OpenPositionCount">Anzahl auszulagernder Positionen der Etappe.</param>
public sealed record WarehouseIssueTaskDto(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    DateOnly DateFrom,
    Guid? DossierId,
    Guid? CustomerId,
    int OpenPositionCount);

/// <summary>Etappe zu Auftrags- und Etappennummer (Dialog «Artikel einlagern», R-L31).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderId">Ihr Auftrag.</param>
/// <param name="OrderNumber">Nummer des Auftrags.</param>
/// <param name="TaskNumber">Nummer der Etappe.</param>
/// <param name="IsReturn">Rücknahme-Etappe.</param>
/// <param name="CustomerId">Debitor des Auftrags.</param>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="IsDeleted">Der Auftrag ist gelöscht (die Etappe nie).</param>
public sealed record WarehouseTaskDto(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    bool IsReturn,
    Guid? CustomerId,
    Guid DepartmentId,
    bool IsDeleted);

/// <summary>Auftragsposition, wie das Lager sie braucht.</summary>
/// <param name="PositionId">Die Position.</param>
/// <param name="OrderId">Ihr Auftrag.</param>
/// <param name="OrderNumber">Nummer des Auftrags.</param>
/// <param name="TaskId">Ihre Etappe.</param>
/// <param name="TaskNumber">Nummer der Etappe.</param>
/// <param name="TaskIsReturn">Die Etappe ist eine Rücknahme-Etappe.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="GroupTypeNumber">Gruppenart der Momentaufnahme.</param>
/// <param name="IsWarehouseRent">Lagermiete.</param>
/// <param name="Quantity">Bestellte Menge.</param>
/// <param name="DeliveredQuantity">Gelieferte Menge.</param>
/// <param name="Status">Status der Position.</param>
/// <param name="CustomerId">Debitor des Auftrags.</param>
/// <param name="IsDeleted">Position, Etappe oder Auftrag ist gelöscht.</param>
public sealed record WarehousePositionDto(
    Guid PositionId,
    Guid OrderId,
    int OrderNumber,
    Guid TaskId,
    int TaskNumber,
    bool TaskIsReturn,
    Guid ItemId,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    decimal Quantity,
    decimal DeliveredQuantity,
    int Status,
    Guid? CustomerId,
    bool IsDeleted);

/// <summary>Nachmeldung einer Bewegung an die Position (R-L28, R-L30, R-L33).</summary>
/// <param name="MovementId">Die Bewegung (wiederholbar über sie).</param>
/// <param name="PositionId">Die Position.</param>
/// <param name="QuantityDelta">Änderung der gelieferten Menge, nicht 0 (negativ bei der Rücknahme).</param>
/// <param name="SubstituteItemId">Ersatzartikel (R-L30); nur bei einer Lieferung (Menge über 0).</param>
public sealed record WarehouseDeliveryInput(Guid MovementId, Guid PositionId, decimal QuantityDelta, Guid? SubstituteItemId);

/// <summary>Ergebnis der Nachmeldung einer Bewegung.</summary>
/// <param name="MovementId">Die Bewegung.</param>
/// <param name="PositionId">Die Position, an der sie wirkte; bei Ersatz mit neuer Position diese.</param>
/// <param name="Applied">Jetzt angewendet; <c>false</c> bei Ablehnung oder schon früher angewendet.</param>
/// <param name="Rule">Regelname der Ablehnung; leer, wenn angewendet oder schon früher angewendet.</param>
public sealed record WarehouseDeliveryResultDto(Guid MovementId, Guid PositionId, bool Applied, string? Rule);

/// <summary>Eine bestellte Menge im Zeitraum (R-L53).</summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="OrderNumber">Seine Nummer.</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="TaskNumber">Ihre Nummer.</param>
/// <param name="DateFrom">«Datum von» der Etappe.</param>
/// <param name="CustomerId">Debitor des Auftrags.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Quantity">Bestellte Menge der Position.</param>
public sealed record WarehouseDemandRowDto(
    Guid OrderId,
    int OrderNumber,
    Guid TaskId,
    int TaskNumber,
    DateOnly DateFrom,
    Guid? CustomerId,
    Guid ItemId,
    decimal Quantity);

// ---------------------------------------------------------------------------
// R-L27: Etappen und Positionen zum Auslagern
// ---------------------------------------------------------------------------

/// <summary>
/// Etappen mit auszulagernden Positionen (R-L27): Etappe nicht gelöscht und keine Rücknahme-Etappe,
/// Auftrag nicht gelöscht, mindestens eine nicht gelöschte Position im Status 20 der Gruppenart 1 oder 3
/// ohne Lagermiete; nach Auftrags- und Etappennummer.
/// </summary>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe; leer = alle.</param>
/// <param name="Search">
/// Auftragsnummer mit oder ohne Strich («150-00123», «15000123»), optional mit Etappe «-M2»; leer = alle.
/// </param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite (1 bis 200).</param>
public sealed record ListWarehouseIssueTasks(
    Guid? SchedulingDepartmentId,
    string? Search,
    int Page = 1,
    int PageSize = OrderWarehouseRules.IssueTasksPageSize) : IQuery<PagedResult<WarehouseIssueTaskDto>>;

public sealed class ListWarehouseIssueTasksValidator : AbstractValidator<ListWarehouseIssueTasks>
{
    public ListWarehouseIssueTasksValidator()
    {
        RuleFor(query => query.Search)
            .Must(search => WarehouseOrderReference.TryParse(search, out _))
            .WithMessage(OrderWarehouseRules.SearchMessage);
    }
}

public sealed class ListWarehouseIssueTasksHandler(IOrderWarehouseStore store, ICurrentUser currentUser)
    : IQueryHandler<ListWarehouseIssueTasks, PagedResult<WarehouseIssueTaskDto>>
{
    public async Task<Result<PagedResult<WarehouseIssueTaskDto>>> Handle(ListWarehouseIssueTasks query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var page = OrderSupport.Page(query.Page);
        var pageSize = OrderSupport.PageSize(query.PageSize);
        if (!WarehouseOrderReference.TryParse(query.Search, out var reference))
        {
            return Result.Ok(PagedResult<WarehouseIssueTaskDto>.Empty(page, pageSize));
        }

        var filter = new WarehouseIssueTaskFilter(OrderSupport.NonEmpty(query.SchedulingDepartmentId), reference.OrderNumber, reference.TaskNumber);
        return Result.Ok(await store.ListIssueTasksAsync(filter, page, pageSize, cancellationToken));
    }
}

/// <summary>Die auszulagernden Positionen einer Etappe (R-L27): Status 20, Gruppenart 1 oder 3, ohne Lagermiete; nach Reihenfolge.</summary>
/// <param name="TaskId">Die Etappe.</param>
public sealed record ListWarehouseIssuePositions(Guid TaskId) : IQuery<IReadOnlyList<WarehousePositionDto>>;

public sealed class ListWarehouseIssuePositionsValidator : AbstractValidator<ListWarehouseIssuePositions>
{
    public ListWarehouseIssuePositionsValidator()
    {
        RuleFor(query => query.TaskId).NotEmpty();
    }
}

public sealed class ListWarehouseIssuePositionsHandler(IOrderWarehouseStore store, ICurrentUser currentUser)
    : IQueryHandler<ListWarehouseIssuePositions, IReadOnlyList<WarehousePositionDto>>
{
    public async Task<Result<IReadOnlyList<WarehousePositionDto>>> Handle(ListWarehouseIssuePositions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Result.Ok(await store.ListIssuePositionsAsync(query.TaskId, cancellationToken));
    }
}

// ---------------------------------------------------------------------------
// R-L31: Etappe suchen, Positionen für die Rücknahme
// ---------------------------------------------------------------------------

/// <summary>
/// Die nicht gelöschte Etappe zu Auftrags- und Etappennummer (Dialog «Artikel einlagern»); auch zu
/// einem gelöschten Auftrag (dann <c>IsDeleted</c>). <c>null</c>, wenn es sie nicht gibt.
/// </summary>
/// <param name="OrderNumber">Die Auftragsnummer.</param>
/// <param name="TaskNumber">Die Etappennummer.</param>
public sealed record FindWarehouseTask(int OrderNumber, int TaskNumber) : IQuery<WarehouseTaskDto?>;

public sealed class FindWarehouseTaskValidator : AbstractValidator<FindWarehouseTask>
{
    public FindWarehouseTaskValidator()
    {
        RuleFor(query => query.OrderNumber).GreaterThan(0);
        RuleFor(query => query.TaskNumber).GreaterThan(0);
    }
}

public sealed class FindWarehouseTaskHandler(IOrderWarehouseStore store, ICurrentUser currentUser)
    : IQueryHandler<FindWarehouseTask, WarehouseTaskDto?>
{
    public async Task<Result<WarehouseTaskDto?>> Handle(FindWarehouseTask query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Result.Ok(await store.FindTaskAsync(query.OrderNumber, query.TaskNumber, cancellationToken));
    }
}

/// <summary>
/// Positionen, die eine Rücknahme auf diese Etappe vorschlägt (R-L31): Etappe ohne Rücknahme → ihre
/// Positionen mit Status über 15, gelieferter Menge über 0, Gruppenart 1 oder 3 ohne Lagermiete;
/// Rücknahme-Etappe → alle solchen Positionen des ganzen Auftrags. Positionen gelöschter Etappen und
/// Aufträge gehören nicht dazu. Mietartikel mit Seriennummern blendet das Lager aus (es kennt den Artikel).
/// </summary>
/// <param name="TaskId">Die Etappe.</param>
public sealed record ListWarehouseReturnPositions(Guid TaskId) : IQuery<IReadOnlyList<WarehousePositionDto>>;

public sealed class ListWarehouseReturnPositionsValidator : AbstractValidator<ListWarehouseReturnPositions>
{
    public ListWarehouseReturnPositionsValidator()
    {
        RuleFor(query => query.TaskId).NotEmpty();
    }
}

public sealed class ListWarehouseReturnPositionsHandler(IOrderWarehouseStore store, ICurrentUser currentUser)
    : IQueryHandler<ListWarehouseReturnPositions, IReadOnlyList<WarehousePositionDto>>
{
    public async Task<Result<IReadOnlyList<WarehousePositionDto>>> Handle(ListWarehouseReturnPositions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var task = await store.GetTaskAsync(query.TaskId, cancellationToken);
        if (task is null)
        {
            return Result.Fail<IReadOnlyList<WarehousePositionDto>>(new NotFoundError("Etappe", query.TaskId));
        }

        if (task.IsDeleted)
        {
            return Result.Ok<IReadOnlyList<WarehousePositionDto>>([]);
        }

        var positions = await store.ListReturnPositionsAsync(task.OrderId, task.IsReturn ? null : task.TaskId, cancellationToken);
        return Result.Ok(positions);
    }
}

// ---------------------------------------------------------------------------
// Positionen lesen (auch gelöschte)
// ---------------------------------------------------------------------------

/// <summary>Positionen, auch gelöschte (mit <c>IsDeleted</c>); unbekannte Ids fehlen.</summary>
/// <param name="PositionIds">1 bis 200 Positionen.</param>
public sealed record GetWarehousePositions(IReadOnlyList<Guid> PositionIds) : IQuery<IReadOnlyList<WarehousePositionDto>>;

public sealed class GetWarehousePositionsValidator : AbstractValidator<GetWarehousePositions>
{
    public GetWarehousePositionsValidator()
    {
        RuleFor(query => query.PositionIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class GetWarehousePositionsHandler(IOrderWarehouseStore store, ICurrentUser currentUser)
    : IQueryHandler<GetWarehousePositions, IReadOnlyList<WarehousePositionDto>>
{
    public async Task<Result<IReadOnlyList<WarehousePositionDto>>> Handle(GetWarehousePositions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Result.Ok(await store.GetPositionsAsync(query.PositionIds.Distinct().ToList(), cancellationToken));
    }
}

// ---------------------------------------------------------------------------
// R-L28, R-L30, R-L33: Lieferungen und Rücknahmen nachmelden
// ---------------------------------------------------------------------------

/// <summary>
/// Meldet Bewegungen des Lagers an die Positionen (R-L28, R-L30, R-L33), je Bewegung:
/// schon erfasste Bewegung → ohne Wirkung (<c>Applied = false</c>, ohne Regel, mit der Position von
/// damals); Position unbekannt → <see cref="OrderWarehouseRules.PositionUnknown"/>; Position, Etappe oder
/// Auftrag gelöscht oder Position verrechnet (Rechnung oder Status ab 35) →
/// <see cref="OrderWarehouseRules.PositionClosed"/>; Menge über 0 → gelieferte Menge + Menge, Position und
/// Etappe auf 21 angehoben (nie gesenkt); Menge unter 0 → gelieferte Menge − Betrag, nicht unter 0,
/// Status unverändert. Jede angewendete Bewegung wird als Zeile in <c>order_warehouse_deliveries</c>
/// festgehalten (wirksame Menge).
/// </summary>
/// <remarks>
/// Ersatzartikel (R-L30, nur bei einer Lieferung): Der Ersatz muss derselben Art angehören
/// (<see cref="OrderWarehouseRules.SubstituteKindMismatch"/>) und im Artikelkatalog bekannt sein
/// (<see cref="OrderWarehouseRules.SubstituteUnknown"/>). Ohne bisherige Lieferung ersetzt die Position
/// ihren Artikel (<see cref="OrderPosition.ReplaceItem"/>, Preis bleibt); sonst entsteht in derselben
/// Etappe eine neue Position als Kopie mit dem Ersatzartikel, der Menge der Bewegung als bestellte und
/// gelieferte Menge, dem Faktor (und den übrigen Eingaben) der Quelle, dem Preis nach AE R-27
/// (Preisliste des Auftrags, sonst des Kunden, sonst Standardpreisliste; Stichtag Auftragsdatum) und
/// Status 21; das Ergebnis nennt dann die neue Position. Danach rechnet der Auftrag neu. Ist der
/// Artikelkatalog nicht angeschlossen, wird ein Aufruf mit Ersatz ganz abgelehnt.
/// Gleichzeitige Aufrufe mit derselben Bewegung scheitern am eindeutigen Index
/// (<c>tenant_id</c>, <c>movement_id</c>); die Wiederholung meldet sie dann als schon erfasst.
/// </remarks>
/// <param name="Deliveries">1 bis 200 Bewegungen.</param>
public sealed record RecordWarehouseDeliveries(IReadOnlyList<WarehouseDeliveryInput> Deliveries)
    : ICommand<IReadOnlyList<WarehouseDeliveryResultDto>>;

public sealed class RecordWarehouseDeliveriesValidator : AbstractValidator<RecordWarehouseDeliveries>
{
    public RecordWarehouseDeliveriesValidator()
    {
        RuleFor(command => command.Deliveries)
            .NotNull()
            .Must(deliveries => deliveries is { Count: > 0 and <= OrderFollowUpSupport.MaxIds })
            .WithMessage("Es braucht 1 bis 200 Bewegungen.");
        RuleForEach(command => command.Deliveries).ChildRules(delivery =>
        {
            delivery.RuleFor(row => row.MovementId).NotEmpty();
            delivery.RuleFor(row => row.PositionId).NotEmpty();
            delivery.RuleFor(row => row.QuantityDelta)
                .NotEqual(0m)
                .Must(OrderTaskRules.IsQuantity)
                .WithMessage(OrderTaskRules.NumberMessage);
            delivery.RuleFor(row => row.SubstituteItemId)
                .Must(id => id != Guid.Empty)
                .When(row => row.SubstituteItemId is not null)
                .WithMessage("Der Ersatzartikel darf nicht leer sein; ohne Ersatz ist die Angabe wegzulassen.");
            delivery.RuleFor(row => row.SubstituteItemId)
                .Null()
                .When(row => row.QuantityDelta < 0m)
                .WithMessage("Ein Ersatzartikel gilt nur bei einer Lieferung, nicht bei einer Rücknahme.");
        });
    }
}

public sealed class RecordWarehouseDeliveriesHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderWarehouseStore store,
    IItemCatalog catalog,
    IOrderPriceSource prices,
    ICustomerDirectory customers,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<RecordWarehouseDeliveries, IReadOnlyList<WarehouseDeliveryResultDto>>
{
    private readonly Dictionary<OrderPositionId, OrderPosition> _positions = [];
    private readonly Dictionary<OrderTaskId, OrderTask> _tasks = [];
    private readonly Dictionary<OrderEntryId, OrderEntry> _orders = [];
    private readonly Dictionary<OrderTaskId, int> _nextSequence = [];
    private readonly Dictionary<OrderEntryId, List<OrderPosition>> _recalculate = [];
    private readonly List<OrderTaskId> _changedTasks = [];

    public async Task<Result<IReadOnlyList<WarehouseDeliveryResultDto>>> Handle(RecordWarehouseDeliveries command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        Reset();

        // (a) Lesen: schon erfasste Bewegungen und der Stand der Positionen (auch gelöschte).
        var movementIds = command.Deliveries.Select(delivery => delivery.MovementId).Distinct().ToList();
        var recorded = new Dictionary<Guid, Guid>(await store.ListRecordedDeliveriesAsync(movementIds, cancellationToken));
        var positionIds = command.Deliveries.Select(delivery => delivery.PositionId).Distinct().ToList();
        var stored = (await store.GetPositionsAsync(positionIds, cancellationToken)).ToDictionary(row => row.PositionId);

        var needsCatalog = command.Deliveries.Any(delivery =>
            !recorded.ContainsKey(delivery.MovementId)
            && delivery.SubstituteItemId is { } substitute
            && stored.TryGetValue(delivery.PositionId, out var row)
            && row.ItemId != substitute);
        if (needsCatalog && !catalog.IsAvailable)
        {
            return Result.Fail<IReadOnlyList<WarehouseDeliveryResultDto>>(IntegrationErrors.Unavailable(OrderWarehouseRules.ItemCatalogPort));
        }

        // (c) Eigene Änderungen, je Bewegung.
        try
        {
            var results = new List<WarehouseDeliveryResultDto>(command.Deliveries.Count);
            foreach (var delivery in command.Deliveries)
            {
                if (recorded.TryGetValue(delivery.MovementId, out var earlier))
                {
                    results.Add(new WarehouseDeliveryResultDto(delivery.MovementId, earlier, false, null));
                    continue;
                }

                var outcome = await ApplyAsync(delivery, stored, cancellationToken);
                if (outcome.IsFailed)
                {
                    return Result.Fail<IReadOnlyList<WarehouseDeliveryResultDto>>(outcome.Errors);
                }

                if (outcome.Value.Applied)
                {
                    recorded[delivery.MovementId] = outcome.Value.PositionId;
                }

                results.Add(outcome.Value);
            }

            foreach (var (orderId, added) in _recalculate)
            {
                await recalculator.RecalculateAsync(_orders[orderId], OrderRecalculationChanges.WithPositions(added), cancellationToken);
            }

            foreach (var taskId in _changedTasks)
            {
                await referenceSync.SyncTaskAsync(taskId, cancellationToken);
            }

            return Result.Ok<IReadOnlyList<WarehouseDeliveryResultDto>>(results);
        }
        catch (DomainException exception)
        {
            return Result.Fail<IReadOnlyList<WarehouseDeliveryResultDto>>(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>Jeder Aufruf beginnt mit leeren Zwischenspeichern (die Klasse ist ohnehin je Anfrage neu).</summary>
    private void Reset()
    {
        _positions.Clear();
        _tasks.Clear();
        _orders.Clear();
        _nextSequence.Clear();
        _recalculate.Clear();
        _changedTasks.Clear();
    }

    /// <summary>Wendet eine Bewegung an oder nennt den Grund der Ablehnung.</summary>
    private async Task<Result<WarehouseDeliveryResultDto>> ApplyAsync(
        WarehouseDeliveryInput delivery,
        IReadOnlyDictionary<Guid, WarehousePositionDto> stored,
        CancellationToken cancellationToken)
    {
        if (!stored.TryGetValue(delivery.PositionId, out var row))
        {
            return Rejected(delivery, OrderWarehouseRules.PositionUnknown);
        }

        if (row.IsDeleted || row.Status >= OrderStatusRules.InvoiceCaptured)
        {
            return Rejected(delivery, OrderWarehouseRules.PositionClosed);
        }

        var position = await PositionAsync(OrderPositionId.From(delivery.PositionId), cancellationToken);
        var task = position is null ? null : await TaskAsync(position.TaskId, cancellationToken);
        var order = position is null ? null : await OrderAsync(position.OrderId, cancellationToken);
        if (position is null || task is null || order is null || OrderRecalculation.IsInvoiced(position))
        {
            return Rejected(delivery, OrderWarehouseRules.PositionClosed);
        }

        var target = position;
        var sourceChanged = true;
        decimal effective;
        if (delivery.QuantityDelta > 0m)
        {
            if (delivery.SubstituteItemId is { } substituteId && substituteId != position.ItemId)
            {
                var substituted = await SubstituteAsync(delivery, substituteId, position, task, order, cancellationToken);
                if (substituted.IsFailed)
                {
                    return Result.Fail<WarehouseDeliveryResultDto>(substituted.Errors);
                }

                if (substituted.Value.Rule is { } rule)
                {
                    return Rejected(delivery, rule);
                }

                target = substituted.Value.Target!;
                sourceChanged = ReferenceEquals(target, position);
            }
            else
            {
                Deliver(position, delivery.QuantityDelta);
            }

            task.RaiseStatus(OrderStatusRules.WarehouseIssued);
            tasks.Update(task);
            effective = delivery.QuantityDelta;
        }
        else
        {
            var before = position.DeliveredQuantity;
            var after = ReturnedQuantity(before, delivery.QuantityDelta);
            position.SetDeliveredQuantity(after);
            effective = after - before;
        }

        if (sourceChanged)
        {
            positions.Update(position);
        }

        if (!_changedTasks.Contains(task.Id))
        {
            _changedTasks.Add(task.Id);
        }

        await store.AddDeliveryAsync(
            OrderWarehouseDelivery.Record(OrderWarehouseDeliveryId.New(), delivery.MovementId, target.Id, effective, clock.UtcNow),
            cancellationToken);
        return Result.Ok(new WarehouseDeliveryResultDto(delivery.MovementId, target.Id.Value, true, null));
    }

    /// <summary>
    /// R-L33: Die gelieferte Menge sinkt um den Betrag der Rücknahme, nicht unter 0; eine schon negative
    /// Menge (Altdaten) bleibt.
    /// </summary>
    /// <param name="delivered">Gelieferte Menge vorher.</param>
    /// <param name="delta">Die negative Menge der Rücknahme.</param>
    internal static decimal ReturnedQuantity(decimal delivered, decimal delta) =>
        Math.Max(Math.Min(delivered, 0m), delivered + delta);

    /// <summary>R-L28: gelieferte Menge + Menge, Status auf 21 angehoben (berichtigt F-L04: nie gesenkt).</summary>
    private static void Deliver(OrderPosition position, decimal quantity)
    {
        position.SetDeliveredQuantity(position.DeliveredQuantity + quantity);
        position.RaiseStatus(OrderStatusRules.WarehouseIssued);
    }

    /// <summary>R-L30: Ersatzartikel; liefert die Position, an der die Lieferung wirkte, oder den Grund der Ablehnung.</summary>
    private async Task<Result<SubstituteOutcome>> SubstituteAsync(
        WarehouseDeliveryInput delivery,
        Guid substituteId,
        OrderPosition position,
        OrderTask task,
        OrderEntry order,
        CancellationToken cancellationToken)
    {
        var snapshot = await catalog.GetAsync(substituteId, order.Language, cancellationToken);
        if (snapshot is null)
        {
            return Result.Ok(new SubstituteOutcome(null, OrderWarehouseRules.SubstituteUnknown));
        }

        var item = snapshot.ToPositionItem();
        if (PriceLineKinds.FromItemGroup(item.GroupTypeNumber, item.IsWarehouseRent) != position.Kind)
        {
            return Result.Ok(new SubstituteOutcome(null, OrderWarehouseRules.SubstituteKindMismatch));
        }

        if (position.DeliveredQuantity == 0m)
        {
            position.ReplaceItem(item);
            Deliver(position, delivery.QuantityDelta);
            MarkForRecalculation(order, added: null);
            return Result.Ok(new SubstituteOutcome(position, null));
        }

        var price = await UnitPriceAsync(item.ItemId, order, cancellationToken);
        if (price.IsFailed)
        {
            return Result.Fail<SubstituteOutcome>(price.Errors);
        }

        var unitPrice = price.Value;
        var copy = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            await NextSequenceAsync(task.Id, cancellationToken),
            item,
            position.ToData() with
            {
                Quantity = delivery.QuantityDelta,
                UnitPrice = unitPrice,
                UnitPriceForeign = OrderPricingMapping.ForeignUnitPrice(unitPrice, OrderPricingTerms.Of(order)),
            });
        Deliver(copy, delivery.QuantityDelta);
        await positions.AddAsync(copy, cancellationToken);
        _positions[copy.Id] = copy;
        MarkForRecalculation(order, copy);
        return Result.Ok(new SubstituteOutcome(copy, null));
    }

    /// <summary>
    /// AE R-27: Preisliste des Auftrags, sonst des Kunden; ohne beide die Standardpreisliste von Bereich
    /// bzw. Firma (über die Preisfindung); Stichtag = Auftragsdatum; ohne Preis 0.
    /// </summary>
    private async Task<Result<decimal>> UnitPriceAsync(Guid itemId, OrderEntry order, CancellationToken cancellationToken)
    {
        var priceListId = order.PriceListId;
        if (priceListId is null && order.CustomerId is { } customerId && customers.IsAvailable)
        {
            priceListId = (await customers.GetAsync(customerId, cancellationToken))?.PriceListId;
        }

        var quote = await prices.FindPriceAsync(new OrderPriceRequest(itemId, order.OrderDate, priceListId, order.DepartmentId), cancellationToken);
        if (quote.IsFailed)
        {
            return Result.Fail<decimal>(quote.Errors);
        }

        return Result.Ok(quote.Value.HasPrice ? MoneyRounding.Round2(quote.Value.UnitPrice) : 0m);
    }

    private void MarkForRecalculation(OrderEntry order, OrderPosition? added)
    {
        if (!_recalculate.TryGetValue(order.Id, out var list))
        {
            list = [];
            _recalculate[order.Id] = list;
        }

        if (added is not null)
        {
            list.Add(added);
        }
    }

    /// <summary>Nächste Reihenfolge der Etappe; zählt im Befehl weiter, weil neue Positionen erst am Ende gespeichert werden.</summary>
    private async Task<int> NextSequenceAsync(OrderTaskId taskId, CancellationToken cancellationToken)
    {
        if (!_nextSequence.TryGetValue(taskId, out var next))
        {
            next = await positions.NextSequenceAsync(taskId, cancellationToken);
        }

        _nextSequence[taskId] = next + 1;
        return next;
    }

    private async Task<OrderPosition?> PositionAsync(OrderPositionId id, CancellationToken cancellationToken)
    {
        if (_positions.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var position = await positions.GetByIdAsync(id, cancellationToken);
        if (position is not null)
        {
            _positions[id] = position;
        }

        return position;
    }

    private async Task<OrderTask?> TaskAsync(OrderTaskId id, CancellationToken cancellationToken)
    {
        if (_tasks.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var task = await tasks.GetByIdAsync(id, cancellationToken);
        if (task is not null)
        {
            _tasks[id] = task;
        }

        return task;
    }

    private async Task<OrderEntry?> OrderAsync(OrderEntryId id, CancellationToken cancellationToken)
    {
        if (_orders.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var order = await orders.GetByIdAsync(id, cancellationToken);
        if (order is not null)
        {
            _orders[id] = order;
        }

        return order;
    }

    private static Result<WarehouseDeliveryResultDto> Rejected(WarehouseDeliveryInput delivery, string rule) =>
        Result.Ok(new WarehouseDeliveryResultDto(delivery.MovementId, delivery.PositionId, false, rule));

    /// <summary>Ergebnis eines Ersatzes: die Position, an der die Lieferung wirkte, oder der Grund der Ablehnung.</summary>
    private sealed record SubstituteOutcome(OrderPosition? Target, string? Rule);
}

// ---------------------------------------------------------------------------
// R-L53: Bestellte Mengen im Zeitraum
// ---------------------------------------------------------------------------

/// <summary>
/// Bestellte Mengen im Zeitraum je Bereich des Auftrags (R-L53; Listen «Mietartikelbestellungen» und
/// «Verkaufsartikelbestellungen»): nicht gelöschte Positionen der Gruppenart (1 oder 3) ohne Lagermiete in
/// nicht gelöschten Etappen mit «Datum von» im Zeitraum und nicht gelöschten Aufträgen des Bereichs; je
/// Position eine Zeile, nach Auftrags-, Etappen- und Artikelnummer. Höchstens 366 Tage und
/// <see cref="OrderWarehouseRules.MaxDemandRows"/> Zeilen (sonst <see cref="OrderWarehouseRules.DemandTooManyRows"/>).
/// </summary>
/// <param name="From">Erster Tag.</param>
/// <param name="To">Letzter Tag.</param>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="GroupTypeNumber">1 (Verkauf) oder 3 (Miete).</param>
public sealed record ListWarehouseDemand(DateOnly From, DateOnly To, Guid DepartmentId, int GroupTypeNumber)
    : IQuery<IReadOnlyList<WarehouseDemandRowDto>>;

public sealed class ListWarehouseDemandValidator : AbstractValidator<ListWarehouseDemand>
{
    public ListWarehouseDemandValidator()
    {
        RuleFor(query => query.DepartmentId).NotEmpty();
        RuleFor(query => query.From).NotEqual(default(DateOnly));
        RuleFor(query => query.To)
            .GreaterThanOrEqualTo(query => query.From)
            .WithMessage("Das Ende des Zeitraums darf nicht vor seinem Anfang liegen.");
        RuleFor(query => query)
            .Must(query => query.To.DayNumber - query.From.DayNumber < OrderWarehouseRules.MaxDemandDays)
            .WithName(nameof(ListWarehouseDemand.To))
            .WithMessage($"Der Zeitraum umfasst höchstens {OrderWarehouseRules.MaxDemandDays} Tage.");
        RuleFor(query => query.GroupTypeNumber)
            .Must(group => group is OrderWarehousePositionRules.SalesGroupType or OrderWarehousePositionRules.RentGroupType)
            .WithMessage("Die Gruppenart ist 1 (Verkauf) oder 3 (Miete).");
    }
}

public sealed class ListWarehouseDemandHandler(IOrderWarehouseStore store, ICurrentUser currentUser)
    : IQueryHandler<ListWarehouseDemand, IReadOnlyList<WarehouseDemandRowDto>>
{
    public async Task<Result<IReadOnlyList<WarehouseDemandRowDto>>> Handle(ListWarehouseDemand query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var filter = new WarehouseDemandFilter(query.From, query.To, query.DepartmentId, query.GroupTypeNumber);
        var rows = await store.ListDemandAsync(filter, OrderWarehouseRules.MaxDemandRows + 1, cancellationToken);
        if (rows.Count > OrderWarehouseRules.MaxDemandRows)
        {
            return Result.Fail<IReadOnlyList<WarehouseDemandRowDto>>(OrderSupport.Rule(
                OrderWarehouseRules.DemandTooManyRows,
                $"Die Liste ergäbe mehr als {OrderWarehouseRules.MaxDemandRows} Zeilen. Bitte den Zeitraum einschränken."));
        }

        return Result.Ok(rows);
    }
}

// ---------------------------------------------------------------------------
// Regeln
// ---------------------------------------------------------------------------

/// <summary>Regelnamen, Grenzen und Portnamen der Angebote an das Lager.</summary>
public static class OrderWarehouseRules
{
    /// <summary>Vorgabe der Seitengrösse der Liste R-L27.</summary>
    public const int IssueTasksPageSize = 50;

    /// <summary>Längster Zeitraum des Bedarfs (R-L53) in Tagen.</summary>
    public const int MaxDemandDays = 366;

    /// <summary>Höchstzahl Zeilen des Bedarfs (Grenze einer Drucktabelle, Entwurf Lager <c>MaxListRows</c>).</summary>
    public const int MaxDemandRows = 5000;

    /// <summary>Kurzname des Artikelkatalogs in <c>IntegrationErrors.Unavailable</c>.</summary>
    public const string ItemCatalogPort = "item_catalog";

    /// <summary>Position, Etappe oder Auftrag gelöscht oder Position verrechnet (Rechnung oder Status ab 35).</summary>
    public const string PositionClosed = "order.warehouse.position_closed";

    /// <summary>Die Position gibt es nicht.</summary>
    public const string PositionUnknown = "order.warehouse.position_unknown";

    /// <summary>Den Ersatzartikel kennt der Artikelkatalog nicht.</summary>
    public const string SubstituteUnknown = "order.warehouse.substitute_unknown";

    /// <summary>Der Ersatzartikel gehört einer anderen Art an als die Position (R-L30).</summary>
    public const string SubstituteKindMismatch = "order.warehouse.substitute_kind_mismatch";

    /// <summary>Der Bedarf ergäbe mehr als <see cref="MaxDemandRows"/> Zeilen.</summary>
    public const string DemandTooManyRows = "order.warehouse.demand_too_many_rows";

    /// <summary>Meldung einer ungültigen Suche der Liste R-L27.</summary>
    public const string SearchMessage = "Bitte eine Auftragsnummer eingeben, z. B. 150-00123 oder 150-00123-M2.";
}

/// <summary>
/// Suche der Liste R-L27: Auftragsnummer mit oder ohne Strich, optional mit Etappe «-M‹Nummer›»
/// (Schreibweise der Bestellung im Lager, «150-00123-M2»).
/// </summary>
/// <param name="OrderNumber">Die Auftragsnummer; leer = alle.</param>
/// <param name="TaskNumber">Die Etappennummer; leer = alle.</param>
public readonly record struct WarehouseOrderReference(int? OrderNumber, int? TaskNumber)
{
    /// <summary>Liest die Suche; leer ergibt «alle».</summary>
    /// <param name="text">Die Eingabe.</param>
    /// <param name="reference">Die gelesenen Nummern.</param>
    /// <returns><c>false</c>, wenn die Eingabe keine Auftragsnummer ist.</returns>
    public static bool TryParse(string? text, out WarehouseOrderReference reference)
    {
        reference = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var value = text.Trim();
        int? taskNumber = null;
        var marker = value.LastIndexOf("-M", StringComparison.OrdinalIgnoreCase);
        if (marker > 0)
        {
            if (!int.TryParse(value[(marker + 2)..], NumberStyles.None, CultureInfo.InvariantCulture, out var task) || task <= 0)
            {
                return false;
            }

            taskNumber = task;
            value = value[..marker];
        }

        if (!OrderNumbering.TryParse(value, out var orderNumber))
        {
            return false;
        }

        reference = new WarehouseOrderReference(orderNumber, taskNumber);
        return true;
    }
}
