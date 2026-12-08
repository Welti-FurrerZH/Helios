using FluentResults;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Goods;

/// <summary>
/// Liste je Kunde (R-KL-34): auf dem Server gesucht und geblättert (Original lädt alle Güter aller Kunden, A-KL-13);
/// auch Güter ohne Lagermiete-Zeile und ohne Lagerort erscheinen.
/// </summary>
public sealed class SearchCustomerGoodsHandler(IGoodsReadStore store, IStorageLocations locations, ICurrentUser currentUser)
    : IQueryHandler<SearchCustomerGoods, PagedResult<CustomerGoodDto>>
{
    public async Task<Result<PagedResult<CustomerGoodDto>>> Handle(SearchCustomerGoods query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.GoodsView);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<CustomerGoodDto>>(access.Errors);
        }

        var page = Math.Clamp(query.Page, 1, CustomerGoodsLimits.MaxPage);
        var pageSize = query.PageSize < 1 ? CustomerGoodsLimits.DefaultPageSize : Math.Min(query.PageSize, CustomerGoodsLimits.MaxPageSize);
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var found = await store.SearchAsync(query.CustomerId, search, page, pageSize, cancellationToken).ConfigureAwait(false);
        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        var items = found.Goods.Select(good => CustomerGoodMapping.ToDto(good, view)).ToList();
        return Result.Ok(PagedResult<CustomerGoodDto>.Create(items, page, pageSize, found.TotalCount));
    }
}

/// <summary>Ein Gut (z. B. nach «Neu» oder zum Neuladen einer Zeile).</summary>
public sealed class GetCustomerGoodHandler(IGoodsReadStore store, IStorageLocations locations, ICurrentUser currentUser)
    : IQueryHandler<GetCustomerGood, CustomerGoodDto>
{
    public async Task<Result<CustomerGoodDto>> Handle(GetCustomerGood query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.GoodsView);
        if (access.IsFailed)
        {
            return Result.Fail<CustomerGoodDto>(access.Errors);
        }

        var good = await store.FindAsync(new CustomerGoodId(query.Id), cancellationToken).ConfigureAwait(false);
        if (good is null || good.IsDeleted)
        {
            return Result.Fail<CustomerGoodDto>(CustomerStorageErrors.GoodNotFound(query.Id));
        }

        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        return Result.Ok(CustomerGoodMapping.ToDto(good, view));
    }
}

/// <summary>Mehrere Güter nach Id (z. B. die neuen Güter nach «Neu», KE 5.8), in der Reihenfolge der Ids.</summary>
public sealed class ListCustomerGoodsByIdsHandler(IGoodsReadStore store, IStorageLocations locations, ICurrentUser currentUser)
    : IQueryHandler<ListCustomerGoodsByIds, IReadOnlyList<CustomerGoodDto>>
{
    public async Task<Result<IReadOnlyList<CustomerGoodDto>>> Handle(ListCustomerGoodsByIds query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.GoodsView);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<CustomerGoodDto>>(access.Errors);
        }

        var ids = query.Ids.Distinct().Take(CustomerGoodsLimits.MaxByIds).Select(id => new CustomerGoodId(id)).ToList();
        if (ids.Count == 0)
        {
            return Result.Ok<IReadOnlyList<CustomerGoodDto>>([]);
        }

        var found = (await store.ListByIdsAsync(ids, cancellationToken).ConfigureAwait(false))
            .Where(good => !good.IsDeleted)
            .ToDictionary(good => good.Id);
        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<CustomerGoodDto> items =
        [
            .. ids.Where(found.ContainsKey).Select(id => CustomerGoodMapping.ToDto(found[id], view)),
        ];
        return Result.Ok(items);
    }
}
