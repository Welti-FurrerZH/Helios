using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Application.DossierOrders;

/// <summary>
/// Die Aufträge eines Dossiers als Baum (Altsystem: <c>usp_PROJ_GetProjectDetail.sql:77-104</c>,
/// <c>:169-263</c>; Vertrag 2.5, «Auftragsliste des Dossiers»).
/// </summary>
/// <param name="DossierId">Das Dossier.</param>
public sealed record ListDossierOrders(Guid DossierId) : IQuery<IReadOnlyList<DossierOrderRowDto>>;

public sealed class ListDossierOrdersValidator : AbstractValidator<ListDossierOrders>
{
    public ListDossierOrdersValidator()
    {
        RuleFor(query => query.DossierId).NotEmpty();
    }
}

/// <summary>
/// Die Aufträge kommen bei jeder Anzeige vom Auftrag (Wahrheit, Vertrag 1.4 und S-5); daneben
/// liegen die eigenen Verknüpfungen mit Checkliste. Ein Auftrag ohne Verknüpfung erscheint «ohne
/// Checkliste», eine Verknüpfung ohne lebenden Auftrag nicht; übernommene Verknüpfungen, deren
/// Auftrag noch fehlt, stehen am Ende mit <see cref="DossierOrderRowDto.IsOrderMissing"/>.
/// Kundennamen und Checklisten werden je Antwort mit einer Abfrage aufgelöst (K-2).
/// </summary>
public sealed class ListDossierOrdersHandler(
    IDossierRepository dossiers,
    IDossierOrderRepository links,
    IDossierOrderGateway gateway,
    IDossierCustomerReader customers,
    IDossierOrderChecklistReader checklists,
    ICurrentUser currentUser)
    : IQueryHandler<ListDossierOrders, IReadOnlyList<DossierOrderRowDto>>
{
    public async Task<Result<IReadOnlyList<DossierOrderRowDto>>> Handle(ListDossierOrders query, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var dossier = await dossiers.GetByIdAsync(DossierId.From(query.DossierId), cancellationToken);
        if (dossier is null)
        {
            return Result.Fail<IReadOnlyList<DossierOrderRowDto>>(DossierSupport.DossierNotFound(query.DossierId));
        }

        // Ohne Modul Aufträge liefert die Ersatz-Umsetzung eine leere Liste (Vertrag P-3).
        var orders = await DossierOrderSupport.ListLiveOrdersAsync(gateway, dossier.Id, cancellationToken);
        if (orders.IsFailed)
        {
            return Result.Fail<IReadOnlyList<DossierOrderRowDto>>(orders.Errors);
        }

        var ownLinks = await links.ListByDossierAsync(dossier.Id, cancellationToken);
        var linkByOrder = ownLinks
            .Where(link => link.OrderId is not null)
            .GroupBy(link => link.OrderId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(link => link.CreatedAt).ThenBy(link => link.Id.Value).First());
        var missing = ownLinks
            .Where(link => link.IsOrderMissing)
            .OrderBy(link => link.LegacyId ?? int.MaxValue)
            .ThenBy(link => link.Id.Value)
            .ToList();

        var orderById = orders.Value.ToDictionary(order => order.OrderId);
        var customerNames = await CustomerNamesAsync(orders.Value, cancellationToken);
        var shownLinks = orders.Value
            .Select(order => linkByOrder.GetValueOrDefault(order.OrderId))
            .OfType<DossierOrder>()
            .Concat(missing)
            .ToList();
        var checklistNames = await ChecklistNamesAsync(shownLinks, cancellationToken);

        var tree = DossierOrderTree.Arrange(orders.Value.Select(order => new DossierOrderTreeNode(order.OrderId, order.Number, order.ParentOrderId)));
        var rows = new List<DossierOrderRowDto>(tree.Count + missing.Count);
        foreach (var entry in tree)
        {
            var order = orderById[entry.OrderId];
            var link = linkByOrder.GetValueOrDefault(order.OrderId);
            rows.Add(new DossierOrderRowDto(
                link?.Id.Value,
                order.OrderId,
                order.Number,
                order.Title,
                order.CustomerId,
                order.CustomerId is { } customerId ? customerNames.GetValueOrDefault(customerId, string.Empty) : string.Empty,
                order.Status,
                order.ParentOrderId,
                entry.Level,
                link?.ChecklistId,
                NameOf(link?.ChecklistId, checklistNames),
                order.Version,
                IsOrderMissing: false));
        }

        rows.AddRange(missing.Select(link => new DossierOrderRowDto(
            link.Id.Value,
            OrderId: null,
            OrderNumber: null,
            Title: string.Empty,
            CustomerId: null,
            CustomerName: string.Empty,
            Status: 0,
            ParentOrderId: null,
            Level: 0,
            link.ChecklistId,
            NameOf(link.ChecklistId, checklistNames),
            OrderVersion: null,
            IsOrderMissing: true)));

        return Result.Ok<IReadOnlyList<DossierOrderRowDto>>(rows);
    }

    /// <summary>Die Namen der Debitoren mit einem Aufruf für alle Aufträge (K-2).</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> CustomerNamesAsync(
        IReadOnlyList<DossierOrderSummary> orders,
        CancellationToken cancellationToken)
    {
        var ids = orders
            .Select(order => order.CustomerId)
            .OfType<Guid>()
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        if (ids.Count == 0 || !customers.IsAvailable)
        {
            return new Dictionary<Guid, string>();
        }

        var found = await customers.FindManyAsync(ids, cancellationToken);
        return found
            .GroupBy(customer => customer.Id)
            .ToDictionary(group => group.Key, group => group.First().Name);
    }

    /// <summary>Die Bezeichnungen der gezeigten Checklisten mit einer Abfrage, auch gelöschter.</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> ChecklistNamesAsync(
        IReadOnlyList<DossierOrder> shown,
        CancellationToken cancellationToken)
    {
        var ids = shown
            .Select(link => link.ChecklistId)
            .OfType<Guid>()
            .Distinct()
            .ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var found = await checklists.FindAsync(ids, cancellationToken);
        return found
            .GroupBy(checklist => checklist.Id)
            .ToDictionary(group => group.Key, group => group.First().Name);
    }

    private static string NameOf(Guid? checklistId, IReadOnlyDictionary<Guid, string> names) =>
        checklistId is { } id ? names.GetValueOrDefault(id, string.Empty) : string.Empty;
}
