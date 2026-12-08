using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Structure;

// Abfragen der Maske «Lager» (Entwurf «Lager» 8.4 «L2»): Baum, Inhaltsliste, Eigenschaften und die
// Listen Container/Liftvan. Recht `warehouse.stock.view`; Sichtbereich R-L05 über WarehouseAccess.

// ---------------------------------------------------------------------------
// Baum
// ---------------------------------------------------------------------------

/// <summary>Orte 1–6 im Sichtbereich in der Reihenfolge des Baums (R-L05, R-L09).</summary>
public sealed record GetLocationTree : IQuery<IReadOnlyList<LocationNodeDto>>;

/// <summary>Lädt den Baum mit einer Abfrage, dazu Bestand und Belegung je Ort in Teilen zu 500.</summary>
public sealed class GetLocationTreeHandler(
    IWarehouseTreeReader trees,
    IStockRepository stock,
    ILocationOccupancyRepository occupancies,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<GetLocationTree, IReadOnlyList<LocationNodeDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<LocationNodeDto>>> Handle(GetLocationTree request, CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var visible = StructureTree.Ordered(tree).Where(node => scope.CanSee(tree, node.Id)).ToList();
        var ids = visible.Select(node => node.Id).ToList();

        var stocked = new HashSet<StorageLocationId>();
        foreach (var chunk in ids.Chunk(StructureSupport.ChunkSize))
        {
            stocked.UnionWith(await stock.LocationsWithStockAsync(chunk, cancellationToken).ConfigureAwait(false));
        }

        var occupied = await StructureSupport.OccupiedAsync(occupancies, ids, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<LocationNodeDto> nodes = visible
            .Select(node => new LocationNodeDto(
                node.Id.Value,
                node.ParentId?.Value,
                node.Kind,
                node.Label,
                node.IsCheckedIn,
                stocked.Contains(node.Id) || occupied.Contains(node.Id),
                node.Version))
            .ToList();
        return Result.Ok(nodes);
    }
}

// ---------------------------------------------------------------------------
// Inhaltsliste
// ---------------------------------------------------------------------------

/// <summary>Kinder des Orts: Orte, Bestände, Belegungen (R-L11).</summary>
/// <param name="Id">Der gewählte Ort.</param>
public sealed record ListLocationContent(Guid Id) : IQuery<IReadOnlyList<ContentRowDto>>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class ListLocationContentValidator : AbstractValidator<ListLocationContent>
{
    /// <summary>Regeln.</summary>
    public ListLocationContentValidator()
    {
        RuleFor(query => query.Id).NotEmpty();
    }
}

/// <summary>Liest die Inhaltsliste; Artikel und Kunden über die Ports.</summary>
public sealed class ListLocationContentHandler(
    IWarehouseTreeReader trees,
    IStockRepository stock,
    ILocationOccupancyRepository occupancies,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ListLocationContent, IReadOnlyList<ContentRowDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ContentRowDto>>> Handle(ListLocationContent request, CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var locationId = StorageLocationId.From(request.Id);
        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (tree.Find(locationId) is null)
        {
            return Result.Fail(WarehouseErrors.LocationNotFound(request.Id));
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        if (!scope.CanSee(tree, locationId))
        {
            return Result.Fail(WarehouseErrors.NotVisible());
        }

        var children = tree.ChildrenOf(locationId);
        var balances = await StructureSupport.StockAtAsync(stock, [locationId], cancellationToken).ConfigureAwait(false);
        var goods = await StructureSupport.OccupanciesAtAsync(
                occupancies,
                [locationId, .. children.Select(child => child.Id)],
                cancellationToken)
            .ConfigureAwait(false);

        var itemIds = balances.Select(balance => balance.ItemId).Distinct().ToList();
        var itemsById = new Dictionary<Guid, WarehouseItem>();
        foreach (var chunk in itemIds.Chunk(StructureSupport.ChunkSize))
        {
            foreach (var item in await items.GetManyAsync(chunk, StructureSupport.Language, cancellationToken).ConfigureAwait(false))
            {
                itemsById.TryAdd(item.Id, item);
            }
        }

        var customerIds = goods.Where(occupancy => occupancy.CustomerId is not null)
            .Select(occupancy => occupancy.CustomerId!.Value)
            .Distinct()
            .ToList();
        var customerNames = new Dictionary<Guid, string>();
        if (customerIds.Count > 0 && names.IsAvailable)
        {
            foreach (var chunk in customerIds.Chunk(StructureSupport.ChunkSize))
            {
                foreach (var customer in await names.GetCustomersAsync(chunk, cancellationToken).ConfigureAwait(false))
                {
                    customerNames.TryAdd(customer.Id, customer.Name);
                }
            }
        }

        return Result.Ok(LocationContentBuilder.Build(locationId, children, balances, goods, itemsById, customerNames));
    }
}

// ---------------------------------------------------------------------------
// Eigenschaften
// ---------------------------------------------------------------------------

/// <summary>Eigenschaften eines Orts mit Freigaben, Summen (R-L08) und den Änderungsrechten (R-L05).</summary>
/// <param name="Id">Der Ort.</param>
public sealed record GetLocation(Guid Id) : IQuery<LocationDetailDto>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class GetLocationValidator : AbstractValidator<GetLocation>
{
    /// <summary>Regeln.</summary>
    public GetLocationValidator()
    {
        RuleFor(query => query.Id).NotEmpty();
    }
}

/// <summary>Liest einen Ort.</summary>
public sealed class GetLocationHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IStockRepository stock,
    ILocationOccupancyRepository occupancies,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<GetLocation, LocationDetailDto>
{
    /// <inheritdoc />
    public async Task<Result<LocationDetailDto>> Handle(GetLocation request, CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var location = await locations.GetAsync(StorageLocationId.From(request.Id), cancellationToken).ConfigureAwait(false);
        if (location is null)
        {
            return Result.Fail(WarehouseErrors.LocationNotFound(request.Id));
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        if (!scope.CanSee(tree, location.Id))
        {
            return Result.Fail(WarehouseErrors.NotVisible());
        }

        var departmentNames = new Dictionary<Guid, string>();
        var needsDepartments = location.DepartmentId is not null || location.Shares.Count > 0;
        if (needsDepartments && names.IsAvailable)
        {
            foreach (var department in await names.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false))
            {
                departmentNames.TryAdd(department.Id, department.Name);
            }
        }

        var customerName = string.Empty;
        if (location.CustomerId is { } customerId && names.IsAvailable)
        {
            var customers = await names.GetCustomersAsync([customerId], cancellationToken).ConfigureAwait(false);
            customerName = customers.FirstOrDefault(customer => customer.Id == customerId)?.Name ?? string.Empty;
        }

        LocationTotalsDto? totals = null;
        if (location.Kind == StorageLocationKind.Warehouse)
        {
            var structure = await locations.ListStructureAsync(cancellationToken).ConfigureAwait(false);
            var (racks, bins, volume) = LocationTotals.Of(location, structure);
            totals = new LocationTotalsDto(racks, bins, volume);
        }

        var blocking = await StructureSupport.BlockingRuleAsync(location.Id, tree, stock, occupancies, cancellationToken).ConfigureAwait(false);
        var canEdit = currentUser.HasPermission(WarehousePermissions.StockEdit);
        var isAdministrator = scope.IsAdministrator;

        return Result.Ok(new LocationDetailDto(
            location.Id.Value,
            location.Kind,
            location.ParentId?.Value,
            location.IsCheckedIn,
            location.Name,
            location.Number,
            location.VolumeM3,
            location.DepartmentId,
            location.DepartmentId is { } departmentId ? departmentNames.GetValueOrDefault(departmentId, string.Empty) : string.Empty,
            location.CustomerId,
            customerName,
            location.Street1,
            location.Street2,
            location.PostalCode,
            location.City,
            location.CountryId,
            location.Phone,
            location.Fax,
            location.IsRepair,
            location.IsBonded,
            location.IsFreeZone,
            location.IsReserved,
            location.LengthM,
            location.BreadthM,
            location.HeightM,
            location.IsRented,
            location.Shares
                .Select(share => new LocationShareDto(share.DepartmentId, departmentNames.GetValueOrDefault(share.DepartmentId, string.Empty)))
                .OrderBy(share => share.DepartmentName, LocationRules.LabelOrder)
                .ThenBy(share => share.DepartmentId)
                .ToList(),
            totals,
            tree.PathOf(location.Id),
            location.Label,
            canEdit,
            canEdit && isAdministrator && location.Kind == StorageLocationKind.Warehouse,
            canEdit && location.Kind == StorageLocationKind.Bin && (isAdministrator || blocking is null),
            isAdministrator && location.IsStockLocation,
            currentUser.HasPermission(WarehousePermissions.StockDelete) && blocking is null,
            location.Version));
    }
}

// ---------------------------------------------------------------------------
// Listen Container und Liftvan
// ---------------------------------------------------------------------------

/// <summary>
/// Reiter «Container» bzw. «Palettenplatz/Liftvan»: alle Container bzw. Liftvans für alle (wie das
/// Original); Pfad, Auswahl und Eigenschaften nur, wenn der Ort im Sichtbereich liegt (R-L05).
/// </summary>
/// <param name="Kind">5 Container oder 6 Liftvan.</param>
/// <param name="Search">Teiltext in Nummer oder Name.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite (1 bis 200).</param>
public sealed record ListContainers(StorageLocationKind Kind, string? Search, int Page, int PageSize)
    : IQuery<PagedResult<ContainerRowDto>>
{
    /// <summary>Vorgabe der Seitengrösse.</summary>
    public const int DefaultPageSize = 50;
}

/// <summary>Prüft die Anfrage.</summary>
public sealed class ListContainersValidator : AbstractValidator<ListContainers>
{
    /// <summary>Regeln.</summary>
    public ListContainersValidator()
    {
        RuleFor(query => query.Kind)
            .Must(LocationRules.IsMovable)
            .WithMessage("Nur Container (5) und Liftvans (6) werden so gelistet.");
        RuleFor(query => query.Page).InclusiveBetween(1, StructureSupport.MaxPage);
        RuleFor(query => query.PageSize).InclusiveBetween(1, StructureSupport.MaxPageSize);
        RuleFor(query => query.Search).MaximumLength(StructureSupport.SearchMaxLength);
    }
}

/// <summary>Liest eine Seite über den Index (<c>tenant_id</c>, <c>kind</c>).</summary>
public sealed class ListContainersHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ListContainers, PagedResult<ContainerRowDto>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<ContainerRowDto>>> Handle(ListContainers request, CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim();
        var (items, total) = await locations
            .ListContainersAsync(request.Kind, search, (request.Page - 1) * request.PageSize, request.PageSize, cancellationToken)
            .ConfigureAwait(false);

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var canEdit = currentUser.HasPermission(WarehousePermissions.StockEdit);

        var rows = items
            .Select(item =>
            {
                var visible = scope.CanSee(tree, item.Id);
                return new ContainerRowDto(
                    item.Id.Value,
                    item.Kind,
                    item.Number,
                    item.Name,
                    item.IsCheckedIn,
                    item.IsRented,
                    item.LengthM,
                    item.BreadthM,
                    item.HeightM,
                    visible ? tree.PathOf(item.Id) : string.Empty,
                    visible,
                    canEdit && visible,
                    item.Version);
            })
            .ToList();
        return Result.Ok(PagedResult<ContainerRowDto>.Create(rows, request.Page, request.PageSize, total));
    }
}
