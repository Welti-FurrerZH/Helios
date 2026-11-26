using FluentResults;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Orders;

// ---------------------------------------------------------------------------
// Suche mit Blättern auf dem Server (Entwurf 8.3 SearchOrders; Abweichung N-02)
// ---------------------------------------------------------------------------

/// <summary>
/// Eine Seite der Auftragssuche, sortiert nach Auftragsnummer (Original
/// <c>P/usp_ORDE_GetOrderList.sql</c>: <c>ORDER BY intOrderNo</c>). Alle Angaben gelten gemeinsam;
/// leere schränken nicht ein. Verlangt das Leserecht.
/// </summary>
public sealed record SearchOrders : IQuery<PagedResult<OrderListItemDto>>
{
    /// <summary>Freie Suche: jedes Wort im Titel oder in der Referenz, oder die Auftragsnummer.</summary>
    public string? Text { get; init; }

    public Guid? DepartmentId { get; init; }

    public Guid? BranchId { get; init; }

    /// <summary>Nur Aufträge mit einem dieser Status; leer = alle.</summary>
    public IReadOnlyList<int>? StatusNumbers { get; init; }

    public Guid? CustomerId { get; init; }

    /// <summary>Kundenadresse.</summary>
    public Guid? AddressId { get; init; }

    public Guid? DossierId { get; init; }

    public Guid? QuotationId { get; init; }

    /// <summary>Sachbearbeiter.</summary>
    public Guid? ResponsibleUserId { get; init; }

    /// <summary>Berater/Vermittler.</summary>
    public Guid? ExternalUserId { get; init; }

    public DateOnly? OrderDateFrom { get; init; }

    public DateOnly? OrderDateTo { get; init; }

    /// <summary>Mindestens eine Etappe mit «Datum von» ab diesem Tag.</summary>
    public DateOnly? TaskDateFrom { get; init; }

    /// <summary>Mindestens eine Etappe mit «Datum von» bis zu diesem Tag.</summary>
    public DateOnly? TaskDateTo { get; init; }

    /// <summary>Seite ab 1.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Zeilen je Seite, 1 bis 200 (Vorgabe 25).</summary>
    public int PageSize { get; init; } = PagedQuery.DefaultPageSize;
}

public sealed class SearchOrdersHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTotalsRepository totals,
    IDossierDirectory dossiers,
    ICurrentUser currentUser)
    : IQueryHandler<SearchOrders, PagedResult<OrderListItemDto>>
{
    public async Task<Result<PagedResult<OrderListItemDto>>> Handle(SearchOrders query, CancellationToken cancellationToken)
    {
        var permission = OrderSupport.EnsurePermission(currentUser, OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var page = OrderSupport.Page(query.Page);
        var pageSize = OrderSupport.PageSize(query.PageSize);
        var criteria = new OrderSearch
        {
            Text = string.IsNullOrWhiteSpace(query.Text) ? null : query.Text.Trim(),
            DepartmentId = OrderSupport.NonEmpty(query.DepartmentId),
            BranchId = OrderSupport.NonEmpty(query.BranchId),
            StatusNumbers = query.StatusNumbers is { Count: > 0 } statuses ? statuses : null,
            CustomerId = OrderSupport.NonEmpty(query.CustomerId),
            AddressId = OrderSupport.NonEmpty(query.AddressId),
            DossierId = OrderSupport.NonEmpty(query.DossierId),
            QuotationId = OrderSupport.NonEmpty(query.QuotationId),
            ResponsibleUserId = OrderSupport.NonEmpty(query.ResponsibleUserId),
            ExternalUserId = OrderSupport.NonEmpty(query.ExternalUserId),
            OrderDateFrom = query.OrderDateFrom,
            OrderDateTo = query.OrderDateTo,
            TaskDateFrom = query.TaskDateFrom,
            TaskDateTo = query.TaskDateTo,
        };

        var found = await orders.SearchAsync(criteria, (page - 1) * pageSize, pageSize, cancellationToken);
        if (found.Items.Count == 0)
        {
            return Result.Ok(PagedResult<OrderListItemDto>.Create([], page, pageSize, found.TotalCount));
        }

        // Etappen, Summen und Dossiernummern in je einem Zugriff für die ganze Seite (Vertrag K-2).
        var ids = found.Items.Select(order => order.Id).ToList();
        var taskRows = await tasks.ListByOrdersAsync(ids, cancellationToken);
        var tasksByOrder = taskRows.GroupBy(task => task.OrderId).ToDictionary(group => group.Key, group => group.ToList());
        var totalsRows = await totals.ListByOrdersAsync(ids, cancellationToken);
        var totalsByOrder = totalsRows.GroupBy(row => row.OrderId).ToDictionary(group => group.Key, group => group.First());
        var dossierNumbers = await DossierNumbersAsync(found.Items, cancellationToken);

        IReadOnlyList<OrderListItemDto> items = found.Items
            .Select(order => ToListItem(order, tasksByOrder, totalsByOrder, dossierNumbers))
            .ToList();

        return Result.Ok(PagedResult<OrderListItemDto>.Create(items, page, pageSize, found.TotalCount));
    }

    private static OrderListItemDto ToListItem(
        OrderEntry order,
        Dictionary<OrderEntryId, List<OrderTask>> tasksByOrder,
        Dictionary<OrderEntryId, OrderTotals> totalsByOrder,
        IReadOnlyDictionary<Guid, long?> dossierNumbers)
    {
        IReadOnlyList<OrderTask> orderTasks = tasksByOrder.TryGetValue(order.Id, out var list) ? list : [];
        var orderTotals = totalsByOrder.GetValueOrDefault(order.Id);
        long? dossierNumber = order.DossierId is { } dossierId && dossierNumbers.TryGetValue(dossierId, out var number) ? number : null;

        return new OrderListItemDto(
            order.Id.Value,
            order.Number,
            order.Title,
            order.Status,
            order.OrderDate,
            order.DepartmentId,
            order.BranchId,
            order.CustomerId,
            order.CustomerAddressId,
            order.DossierId,
            dossierNumber,
            order.QuotationId,
            order.ParentOrderId?.Value,
            order.ResponsibleUserId,
            order.ExternalUserId,
            order.CustomerReference,
            order.CurrencyId,
            orderTasks.Count,
            orderTasks.Count == 0 ? (DateOnly?)null : orderTasks.Min(task => task.DateFrom),
            order.IsFlatRate ? order.FlatTotal : orderTotals?.TotalAmount,
            order.Version);
    }

    private async Task<IReadOnlyDictionary<Guid, long?>> DossierNumbersAsync(IReadOnlyList<OrderEntry> page, CancellationToken cancellationToken)
    {
        var dossierIds = page
            .Select(order => order.DossierId)
            .OfType<Guid>()
            .Distinct()
            .ToList();
        if (!dossiers.IsAvailable || dossierIds.Count == 0)
        {
            return new Dictionary<Guid, long?>();
        }

        var found = await dossiers.GetManyAsync(dossierIds, cancellationToken);
        return found.GroupBy(dossier => dossier.Id).ToDictionary(group => group.Key, group => group.First().Number);
    }
}

// ---------------------------------------------------------------------------
// Einzelabruf
// ---------------------------------------------------------------------------

/// <summary>
/// Ein Auftrag mit Kopf, Versionsmarke, Sperrgründen und Bearbeitbarkeit. Verlangt das Leserecht,
/// aber keinen Bereich: Dossier, Disposition und Dashboard öffnen Aufträge aller Bereiche.
/// </summary>
public sealed record GetOrder(Guid Id) : IQuery<OrderDto>;

public sealed class GetOrderHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IDossierDirectory dossiers,
    ICustomerDirectory customers,
    ICurrentUser currentUser)
    : IQueryHandler<GetOrder, OrderDto>
{
    public async Task<Result<OrderDto>> Handle(GetOrder query, CancellationToken cancellationToken)
    {
        var permission = OrderSupport.EnsurePermission(currentUser, OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var order = await orders.GetByIdAsync(OrderEntryId.From(query.Id), cancellationToken);
        if (order is null)
        {
            return Result.Fail<OrderDto>(OrderSupport.OrderNotFound(query.Id));
        }

        var locks = await OrderLocks.ReadAsync(order, dossiers, customers, cancellationToken);
        var orderTasks = await tasks.ListByOrdersAsync([order.Id], cancellationToken);
        var parentNumber = await NumberOfAsync(order.ParentOrderId, cancellationToken);
        var sourceNumber = await NumberOfAsync(order.SourceOrderId, cancellationToken);

        var canEdit = currentUser.HasPermission(OrderPermissions.Edit) && !locks.IsLocked;
        var canDelete = currentUser.HasPermission(OrderPermissions.Delete)
            && !locks.IsLocked
            && OrderStatusRules.IsOrderDeletable(orderTasks.Select(task => task.Status));

        return Result.Ok(new OrderDto(
            order.Id.Value,
            order.Number,
            order.LegacyId,
            order.DepartmentId,
            order.BranchId,
            order.DossierId,
            locks.Dossier?.Number,
            locks.Dossier?.ClosingDate,
            order.QuotationId,
            order.QuotationVersion,
            order.ParentOrderId?.Value,
            parentNumber,
            order.SourceOrderId?.Value,
            sourceNumber,
            order.Status,
            order.Language,
            order.ExchangeRate,
            order.ToData(),
            orderTasks.Count,
            locks.Locks,
            canEdit,
            canDelete,
            order.CreatedAt,
            order.CreatedBy,
            order.ModifiedAt,
            order.ModifiedBy,
            order.Version));
    }

    /// <summary>Nummer eines verwiesenen Auftrags, auch wenn er inzwischen gelöscht ist.</summary>
    private async Task<int?> NumberOfAsync(OrderEntryId? id, CancellationToken cancellationToken)
    {
        if (id is not { } wanted)
        {
            return null;
        }

        var other = await orders.FindIncludingDeletedAsync(wanted, cancellationToken);
        return other?.Number;
    }
}

// ---------------------------------------------------------------------------
// Auswahl für andere Masken (nur Anmeldung)
// ---------------------------------------------------------------------------

/// <summary>
/// Auswahlzeilen der Aufträge, nach Nummer; die freie Suche wie <see cref="SearchOrders"/>.
/// Verlangt nur eine Anmeldung und liefert nichts Heikles (Vertrag M-9).
/// </summary>
/// <param name="Search">Freie Suche über Nummer, Titel und Referenz.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite, 1 bis 200.</param>
public sealed record ListOrderOptions(string? Search = null, int Page = 1, int PageSize = PagedQuery.DefaultPageSize)
    : IQuery<PagedResult<OrderOptionDto>>;

public sealed class ListOrderOptionsHandler(IOrderEntryRepository orders, ICurrentUser currentUser)
    : IQueryHandler<ListOrderOptions, PagedResult<OrderOptionDto>>
{
    public async Task<Result<PagedResult<OrderOptionDto>>> Handle(ListOrderOptions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var page = OrderSupport.Page(query.Page);
        var pageSize = OrderSupport.PageSize(query.PageSize);
        var criteria = new OrderSearch { Text = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim() };
        var found = await orders.SearchAsync(criteria, (page - 1) * pageSize, pageSize, cancellationToken);

        IReadOnlyList<OrderOptionDto> items = found.Items.Select(order => order.ToOption()).ToList();
        return Result.Ok(PagedResult<OrderOptionDto>.Create(items, page, pageSize, found.TotalCount));
    }
}

/// <summary>Ein Auftrag als Auswahlzeile, auch wenn er gelöscht ist (bestehende Verweise bleiben lesbar).</summary>
public sealed record GetOrderOption(Guid Id) : IQuery<OrderOptionDto>;

public sealed class GetOrderOptionHandler(IOrderEntryRepository orders, ICurrentUser currentUser)
    : IQueryHandler<GetOrderOption, OrderOptionDto>
{
    public async Task<Result<OrderOptionDto>> Handle(GetOrderOption query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var order = await orders.FindIncludingDeletedAsync(OrderEntryId.From(query.Id), cancellationToken);
        return order is null
            ? Result.Fail<OrderOptionDto>(OrderSupport.OrderNotFound(query.Id))
            : Result.Ok(order.ToOption());
    }
}

// ---------------------------------------------------------------------------
// Fähigkeiten (Vertrag 1.1, M-7; 2.4)
// ---------------------------------------------------------------------------

/// <summary>Welche Verbindungen zu Dossier und Offerte bestehen; die Oberfläche blendet danach aus.</summary>
public sealed record GetOrderCapabilities : IQuery<OrderCapabilitiesDto>;

public sealed class GetOrderCapabilitiesHandler(
    IDossierDirectory dossiers,
    IQuotationHandoverSource quotations,
    ICurrentUser currentUser)
    : IQueryHandler<GetOrderCapabilities, OrderCapabilitiesDto>
{
    public Task<Result<OrderCapabilitiesDto>> Handle(GetOrderCapabilities query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        return Task.FromResult(signedIn.IsFailed
            ? Result.Fail<OrderCapabilitiesDto>(signedIn.Errors)
            : Result.Ok(new OrderCapabilitiesDto(dossiers.IsAvailable, quotations.IsAvailable)));
    }
}
