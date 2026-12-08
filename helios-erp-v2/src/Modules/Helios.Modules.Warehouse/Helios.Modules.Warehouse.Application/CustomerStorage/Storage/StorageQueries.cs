using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Storage;

public sealed class SearchStorageOrdersValidator : AbstractValidator<SearchStorageOrders>
{
    public SearchStorageOrdersValidator()
    {
        RuleFor(query => query.Criteria).NotNull().WithMessage("Die Kriterien fehlen.");
        When(query => query.Criteria is not null, () =>
        {
            RuleFor(query => query.Criteria.OrderNumberFrom).GreaterThan(0).When(query => query.Criteria.OrderNumberFrom is not null)
                .WithMessage("Die Auftr.-Nr. ist grösser als 0.");
            RuleFor(query => query.Criteria.OrderNumberTo).GreaterThan(0).When(query => query.Criteria.OrderNumberTo is not null)
                .WithMessage("Die Auftr.-Nr. ist grösser als 0.");
            RuleFor(query => query.Criteria.InvoiceNumberFrom).GreaterThan(0).When(query => query.Criteria.InvoiceNumberFrom is not null)
                .WithMessage("Die Re.-Nr. ist grösser als 0.");
            RuleFor(query => query.Criteria.InvoiceNumberTo).GreaterThan(0).When(query => query.Criteria.InvoiceNumberTo is not null)
                .WithMessage("Die Re.-Nr. ist grösser als 0.");
            RuleFor(query => query.Criteria.GoodNumber).GreaterThan(0).When(query => query.Criteria.GoodNumber is not null)
                .WithMessage("Die Objekt-Nr. ist grösser als 0.");
            RuleFor(query => query.Criteria.Title).MaximumLength(StorageLimits.MaxSearchLength)
                .WithMessage($"Der Auftragstitel darf höchstens {StorageLimits.MaxSearchLength} Zeichen lang sein.");
            RuleFor(query => query.Criteria.Owner).MaximumLength(StorageLimits.MaxSearchLength)
                .WithMessage($"Der Eigentümer darf höchstens {StorageLimits.MaxSearchLength} Zeichen lang sein.");
            RuleFor(query => query.Criteria.CustomerIds)
                .Must(ids => ids is null || (ids.Count <= StorageLimits.MaxIdsPerCall && ids.All(id => id != Guid.Empty)))
                .WithMessage($"Höchstens {StorageLimits.MaxIdsPerCall} Kunden, keiner leer.");
        });
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage("Die Seite beginnt bei 1.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, StorageLimits.MaxPageSize)
            .WithMessage($"Die Seitengrösse liegt zwischen 1 und {StorageLimits.MaxPageSize}.");
    }
}

/// <summary>
/// Suche (Entwurf Kundenlager 5.1): (a) Re.-Nr. → Dossiers über P-W4 (höchstens 200, sonst «Zu viele Treffer»);
/// (b) Eigentümer und Objekt-Nr. → Aufträge aus den eigenen Gütern über ihre Zeilen (höchstens 500); (c) P-W1 mit
/// allem Übrigen, Nicht-Administratoren im eigenen Bereich (A-KL-12); (d) Kundennamen, Dossier-Nr. und «Dossier
/// inaktiv» (A-KL-23) über P-W2. Dossiers, die das Kundenlager kennt (Auswahl, Re.-Nr.), übergibt es nur, wenn sie
/// nicht gelöscht sind (R-KL-10); die Seite filtert es nicht nachträglich (sonst stimmten Seiten und Gesamtzahl nicht).
/// Ohne Dossier-Filter erscheinen darum auch Aufträge gelöschter Dossiers, gekennzeichnet wie inaktive: ihre Güter bleiben
/// erreichbar und lassen sich aus- und umlagern, eingelagert wird auf ihnen nicht mehr (Befehle, R-KL-10).
/// Recht <c>.view</c>.
/// </summary>
public sealed class SearchStorageOrdersHandler(
    ICustomerStorageOrderDirectory orders,
    ICustomerStorageInvoiceLookup invoices,
    ICustomerStorageReadStore store,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<SearchStorageOrders, PagedResult<StorageOrderRowDto>>
{
    public async Task<Result<PagedResult<StorageOrderRowDto>>> Handle(SearchStorageOrders query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageView);
        if (access.IsFailed)
        {
            return access;
        }

        if (!orders.IsAvailable)
        {
            return Result.Fail(StorageErrors.OrdersUnavailable());
        }

        var criteria = query.Criteria;
        if (criteria is null)
        {
            return Result.Fail(new ValidationError(nameof(query.Criteria), "Die Kriterien fehlen."));
        }

        var page = StorageAccess.Page(query.Page);
        var pageSize = StorageAccess.PageSize(query.PageSize);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);

        var dossiers = await DossierFilterAsync(criteria, cancellationToken).ConfigureAwait(false);
        if (dossiers.IsFailed)
        {
            return dossiers.ToResult();
        }

        var orderIds = await OrderFilterAsync(criteria, cancellationToken).ConfigureAwait(false);
        if (orderIds.IsFailed)
        {
            return orderIds.ToResult();
        }

        if (dossiers.Value is { Count: 0 } || orderIds.Value is { Count: 0 })
        {
            return Result.Ok(PagedResult<StorageOrderRowDto>.Empty(page, pageSize));
        }

        var customerIds = criteria.CustomerIds is { Count: > 0 } ids ? ids.Distinct().ToList() : null;
        var found = await orders.SearchRentOrdersAsync(
            new StorageRentOrderCriteria(
                scope.SeesAll ? criteria.DepartmentId : scope.DepartmentId,
                criteria.BranchId,
                criteria.OrderNumberFrom,
                criteria.OrderNumberTo,
                criteria.TaskDateFrom,
                criteria.TaskDateTo,
                string.IsNullOrWhiteSpace(criteria.Title) ? null : criteria.Title.Trim(),
                dossiers.Value,
                customerIds,
                criteria.ResponsibleUserId,
                criteria.ExternalUserId,
                orderIds.Value),
            page,
            pageSize,
            cancellationToken).ConfigureAwait(false);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var result = found.Value;
        var customers = await StorageNames.CustomersAsync(names, result.Items.Select(order => order.CustomerId), cancellationToken).ConfigureAwait(false);
        var dossierNames = await StorageNames.DossiersAsync(names, result.Items.Select(order => order.DossierId), cancellationToken).ConfigureAwait(false);
        var rows = result.Items
            .Select(order =>
            {
                var customer = order.CustomerId is { } customerId ? customers.GetValueOrDefault(customerId) : null;
                var dossier = order.DossierId is { } dossierId ? dossierNames.GetValueOrDefault(dossierId) : null;
                return new StorageOrderRowDto(
                    order.Id,
                    order.Number,
                    order.OrderDate,
                    order.CustomerId,
                    customer?.Name ?? string.Empty,
                    dossier?.Number,
                    dossier is not null && (!dossier.IsActive || dossier.IsDeleted));
            })
            .ToList();
        return Result.Ok(PagedResult<StorageOrderRowDto>.Create(rows, result.Page, result.PageSize, result.TotalCount));
    }

    /// <summary>
    /// Dossiers aus «Dossier» und «Re.-Nr.» (Schnittmenge), ohne gelöschte; <c>null</c> = keine Einschränkung. Re.-Nr.
    /// wie die Auftr.-Nr.: nur «von» = genau diese Nummer, nur «bis» = obere Grenze.
    /// </summary>
    private async Task<Result<IReadOnlyList<Guid>?>> DossierFilterAsync(StorageOrderSearch criteria, CancellationToken cancellationToken)
    {
        List<Guid>? ids = criteria.DossierId is { } dossierId && dossierId != Guid.Empty ? [dossierId] : null;
        if (criteria.InvoiceNumberFrom is not null || criteria.InvoiceNumberTo is not null)
        {
            if (!invoices.IsAvailable)
            {
                return Result.Fail<IReadOnlyList<Guid>?>(StorageErrors.InvoicesUnavailable());
            }

            var (from, to) = InvoiceRange(criteria.InvoiceNumberFrom, criteria.InvoiceNumberTo);
            var found = await invoices.FindDossierIdsByInvoiceNumberAsync(from, to, StorageLimits.MaxDossierIds + 1, cancellationToken).ConfigureAwait(false);
            if (found.IsFailed)
            {
                return Result.Fail<IReadOnlyList<Guid>?>(found.Errors);
            }

            var fromInvoices = found.Value.Where(id => id != Guid.Empty).Distinct().ToList();
            if (fromInvoices.Count > StorageLimits.MaxDossierIds)
            {
                return Result.Fail<IReadOnlyList<Guid>?>(CustomerStorageErrors.TooManyHits(StorageLimits.MaxDossierIds));
            }

            ids = ids is null ? fromInvoices : ids.Intersect(fromInvoices).ToList();
        }

        if (ids is { Count: > 0 } && names.IsAvailable)
        {
            var deleted = (await names.GetDossiersAsync(ids, cancellationToken).ConfigureAwait(false))
                .Where(dossier => dossier.IsDeleted)
                .Select(dossier => dossier.Id)
                .ToHashSet();
            ids = ids.Where(id => !deleted.Contains(id)).ToList();
        }

        return Result.Ok<IReadOnlyList<Guid>?>(ids);
    }

    /// <summary>5.1 (b): Aufträge aus Eigentümer und Objekt-Nr.; <c>null</c> = keine Einschränkung.</summary>
    private async Task<Result<IReadOnlyList<Guid>?>> OrderFilterAsync(StorageOrderSearch criteria, CancellationToken cancellationToken)
    {
        var owner = string.IsNullOrWhiteSpace(criteria.Owner) ? null : criteria.Owner.Trim();
        if (owner is null && criteria.GoodNumber is null)
        {
            return Result.Ok<IReadOnlyList<Guid>?>(null);
        }

        var ids = await store.FindOrderIdsByGoodsAsync(owner, criteria.GoodNumber, StorageLimits.MaxGoodsOrderIds + 1, cancellationToken).ConfigureAwait(false);
        return ids.Count > StorageLimits.MaxGoodsOrderIds
            ? Result.Fail<IReadOnlyList<Guid>?>(CustomerStorageErrors.TooManyHits(StorageLimits.MaxGoodsOrderIds))
            : Result.Ok<IReadOnlyList<Guid>?>(ids);
    }

    private static (long? From, long? To) InvoiceRange(long? from, long? to) =>
        (from, to) switch
        {
            ({ } single, null) => (single, single),
            ({ } low, { } high) => (Math.Min(low, high), Math.Max(low, high)),
            _ => (null, to),
        };
}

/// <summary>
/// Öffnen (5.1): Kopf, Lagermiete-Zeilen (Art 2) des Auftrags, Güter der Zeilen nach Etiketten-Nr., Anzahl
/// Lagermiete-Positionen ohne Zeile und <c>CanEdit</c>. Schreibt nie (F-KL-01) und zeigt die gespeicherten Werte
/// (F-KL-02). Recht <c>.view</c>; Auftrag im Sichtbereich.
/// </summary>
public sealed class GetStorageOrderHandler(
    ICustomerStorageOrderDirectory orders,
    ICustomerStorageReadStore store,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IStorageLocations locations,
    ICurrentUser currentUser)
    : IQueryHandler<GetStorageOrder, StorageOrderDto>
{
    public async Task<Result<StorageOrderDto>> Handle(GetStorageOrder query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageView);
        if (access.IsFailed)
        {
            return access;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await StorageAccess.LoadOrderAsync(orders, scope, query.OrderId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var order = loaded.Value;
        var lines = await store.ListOrderLinesAsync(order.Id, cancellationToken).ConfigureAwait(false);
        var positions = (await orders.ListRentPositionsAsync([order.Id], cancellationToken).ConfigureAwait(false))
            .Where(position => position.OrderId == order.Id && StorageAccess.IsOpenStorageRentPosition(position))
            .ToList();
        var linked = (await store.ListLinkedPositionIdsAsync(order.Id, cancellationToken).ConfigureAwait(false)).ToHashSet();
        IReadOnlyList<CustomerGood> goods = lines.Count == 0
            ? []
            : await store.ListGoodsOfLinesAsync(lines.Select(line => line.Line.Id).ToList(), cancellationToken).ConfigureAwait(false);
        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        var itemNames = await StorageNames.ItemsAsync(items, lines.Select(line => line.Line.ItemId), cancellationToken).ConfigureAwait(false);
        var header = await StorageNames.HeaderAsync(names, order, cancellationToken).ConfigureAwait(false);

        return Result.Ok(new StorageOrderDto(
            header,
            lines.Select(line => StorageMapping.ToLineDto(line.Line, itemNames.GetValueOrDefault(line.Line.ItemId))).ToList(),
            StorageMapping.SortGoods(goods).Select(good => StorageMapping.ToGoodDto(good, view)).ToList(),
            positions.Count(position => !linked.Contains(position.PositionId)),
            currentUser.HasPermission(CustomerStoragePermissions.StorageEdit)));
    }
}

public sealed class ListStorageRentJournalValidator : AbstractValidator<ListStorageRentJournal>
{
    public ListStorageRentJournalValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty().WithMessage("Der Auftrag ist ein Pflichtfeld.");
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage("Die Seite beginnt bei 1.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, StorageLimits.MaxPageSize)
            .WithMessage($"Die Seitengrösse liegt zwischen 1 und {StorageLimits.MaxPageSize}.");
    }
}

/// <summary>Oberes Journal: alle Buchungen der Lagermiete-Zeilen des Auftrags, nach Valuta absteigend. Recht <c>.view</c>.</summary>
public sealed class ListStorageRentJournalHandler(
    ICustomerStorageOrderDirectory orders,
    ICustomerStorageReadStore store,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    ICurrentUser currentUser)
    : IQueryHandler<ListStorageRentJournal, PagedResult<RentJournalRowDto>>
{
    public async Task<Result<PagedResult<RentJournalRowDto>>> Handle(ListStorageRentJournal query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageView);
        if (access.IsFailed)
        {
            return access;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await StorageAccess.LoadOrderAsync(orders, scope, query.OrderId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var page = StorageAccess.Page(query.Page);
        var pageSize = StorageAccess.PageSize(query.PageSize);
        var lines = await store.ListOrderLinesAsync(loaded.Value.Id, cancellationToken).ConfigureAwait(false);
        if (lines.Count == 0)
        {
            return Result.Ok(PagedResult<RentJournalRowDto>.Empty(page, pageSize));
        }

        var found = await store.ListRentJournalPageAsync(lines.Select(line => line.Line.Id).ToList(), page, pageSize, cancellationToken).ConfigureAwait(false);
        var itemNames = await StorageNames.ItemsAsync(items, found.Items.Select(entry => entry.ItemId), cancellationToken).ConfigureAwait(false);
        var rows = found.Items
            .Select(entry =>
            {
                var item = itemNames.GetValueOrDefault(entry.ItemId);
                return new RentJournalRowDto(
                    entry.Id.Value,
                    item?.Number ?? string.Empty,
                    item?.Name ?? string.Empty,
                    entry.MoveType,
                    entry.Quantity,
                    entry.Text,
                    entry.ValueDate,
                    entry.MovedAt);
            })
            .ToList();
        return Result.Ok(PagedResult<RentJournalRowDto>.Create(rows, page, pageSize, found.TotalCount));
    }
}

public sealed class ListStorageGoodsJournalValidator : AbstractValidator<ListStorageGoodsJournal>
{
    public ListStorageGoodsJournalValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty().WithMessage("Der Auftrag ist ein Pflichtfeld.");
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage("Die Seite beginnt bei 1.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, StorageLimits.MaxPageSize)
            .WithMessage($"Die Seitengrösse liegt zwischen 1 und {StorageLimits.MaxPageSize}.");
    }
}

/// <summary>
/// Unteres Journal (A-KL-14): alle Buchungen der Güter, die einer Lagermiete-Zeile des Auftrags zugeordnet sind, nach
/// Etiketten-Nr. und Zeitpunkt absteigend; Orte als Pfad, Auftr.-Nr. der Journalzeile. Recht <c>.view</c>.
/// </summary>
public sealed class ListStorageGoodsJournalHandler(
    ICustomerStorageOrderDirectory orders,
    ICustomerStorageReadStore store,
    IWarehouseNames names,
    IStorageLocations locations,
    ICurrentUser currentUser)
    : IQueryHandler<ListStorageGoodsJournal, PagedResult<GoodsJournalRowDto>>
{
    public async Task<Result<PagedResult<GoodsJournalRowDto>>> Handle(ListStorageGoodsJournal query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageView);
        if (access.IsFailed)
        {
            return access;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await StorageAccess.LoadOrderAsync(orders, scope, query.OrderId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var order = loaded.Value;
        var page = StorageAccess.Page(query.Page);
        var pageSize = StorageAccess.PageSize(query.PageSize);
        var lines = await store.ListOrderLinesAsync(order.Id, cancellationToken).ConfigureAwait(false);
        if (lines.Count == 0)
        {
            return Result.Ok(PagedResult<GoodsJournalRowDto>.Empty(page, pageSize));
        }

        var found = await store.ListGoodsJournalPageAsync(lines.Select(line => line.Line.Id).ToList(), page, pageSize, cancellationToken).ConfigureAwait(false);
        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        var orderNumbers = await OrderNumbersAsync(order, found.Items, cancellationToken).ConfigureAwait(false);
        var rows = found.Items
            .Select(row => new GoodsJournalRowDto(
                row.Entry.Id.Value,
                row.Entry.GoodId.Value,
                row.Description,
                row.UniqueNumber,
                row.LabelNumber,
                row.Entry.Movement,
                row.Entry.Quantity,
                row.Entry.Text,
                view.PathOf(row.Entry.FromLocationId),
                view.PathOf(row.Entry.ToLocationId),
                row.Entry.ValueDate,
                row.Entry.MovedAt,
                row.Entry.OrderId is { } orderId && orderNumbers.TryGetValue(orderId, out var number) ? number : null))
            .ToList();
        return Result.Ok(PagedResult<GoodsJournalRowDto>.Create(rows, page, pageSize, found.TotalCount));
    }

    /// <summary>Auftr.-Nr. der Journalzeilen: dieser Auftrag direkt, andere über P-W1 (höchstens eine Seite).</summary>
    private async Task<Dictionary<Guid, int>> OrderNumbersAsync(StorageRentOrder order, IReadOnlyList<StorageGoodsJournalRow> rows, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, int> { [order.Id] = order.Number };
        var others = rows
            .Select(row => row.Entry.OrderId)
            .Where(id => id is { } value && value != Guid.Empty && value != order.Id)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        foreach (var chunk in others.Chunk(StorageLimits.MaxIdsPerCall))
        {
            foreach (var other in await orders.GetRentOrdersAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result.TryAdd(other.Id, other.Number);
            }
        }

        return result;
    }
}

public sealed class ListSelectableGoodsValidator : AbstractValidator<ListSelectableGoods>
{
    public ListSelectableGoodsValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty().WithMessage("Der Auftrag ist ein Pflichtfeld.");
        RuleFor(query => query.Search).MaximumLength(StorageLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {StorageLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage("Die Seite beginnt bei 1.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, StorageLimits.MaxPageSize)
            .WithMessage($"Die Seitengrösse liegt zwischen 1 und {StorageLimits.MaxPageSize}.");
    }
}

/// <summary>
/// «Auswahl» (R-KL-20): Güter des Kunden des Auftrags, nicht an Lager, nicht gelöscht, Menge grösser als 0, nach
/// Etiketten-Nr.; geblättert und auf dem Server gesucht. Recht <c>.view</c> (die Übernahme in die Tabelle speichert
/// erst «Speichern» mit <c>.edit</c>).
/// </summary>
public sealed class ListSelectableGoodsHandler(
    ICustomerStorageOrderDirectory orders,
    ICustomerStorageReadStore store,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ListSelectableGoods, PagedResult<SelectableGoodDto>>
{
    public async Task<Result<PagedResult<SelectableGoodDto>>> Handle(ListSelectableGoods query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageView);
        if (access.IsFailed)
        {
            return access;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await StorageAccess.LoadOrderAsync(orders, scope, query.OrderId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var page = StorageAccess.Page(query.Page);
        var pageSize = StorageAccess.PageSize(query.PageSize);
        if (loaded.Value.CustomerId is not { } customerId || customerId == Guid.Empty)
        {
            return Result.Ok(PagedResult<SelectableGoodDto>.Empty(page, pageSize));
        }

        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var found = await store.ListSelectableGoodsPageAsync(customerId, search, page, pageSize, cancellationToken).ConfigureAwait(false);
        var rows = found.Items
            .Select(good => new SelectableGoodDto(
                good.Id.Value,
                good.UniqueNumber,
                good.LabelNumber,
                good.Description,
                good.Owner,
                good.Quantity,
                good.NetWeight,
                good.Version))
            .ToList();
        return Result.Ok(PagedResult<SelectableGoodDto>.Create(rows, page, pageSize, found.TotalCount));
    }
}

/// <summary>Was die Maske anbieten kann; verlangt nur die Anmeldung.</summary>
public sealed class GetCustomerStorageCapabilitiesHandler(
    ICustomerStorageOrderDirectory orders,
    ICustomerStorageInvoiceLookup invoices,
    IWarehouseNames names,
    IWarehousePrintLayoutSource layouts,
    ICurrentUser currentUser)
    : IQueryHandler<GetCustomerStorageCapabilities, CustomerStorageCapabilitiesDto>
{
    public Task<Result<CustomerStorageCapabilitiesDto>> Handle(GetCustomerStorageCapabilities query, CancellationToken cancellationToken)
    {
        var signedIn = WarehousePermissions.EnsureSignedIn(currentUser);
        return Task.FromResult(signedIn.IsFailed
            ? Result.Fail<CustomerStorageCapabilitiesDto>(signedIn.Errors)
            : Result.Ok(new CustomerStorageCapabilitiesDto(orders.IsAvailable, names.IsAvailable, invoices.IsAvailable, layouts.IsAvailable)));
    }
}

/// <summary>Abbildung der Zeilen und Güter auf die Verträge der Maske.</summary>
internal static class StorageMapping
{
    /// <summary>
    /// Reiter «Artikel»; «Datum (Valuta)» ist der Beginn der Lagermiete und erst nach der ersten Buchung gesetzt (VK-1;
    /// das Original zeigt bis dahin ein leeres Datum, <c>usp_CUST_InitRentAccountCustWarehouse.sql:432</c>).
    /// </summary>
    public static StorageRentLineDto ToLineDto(RentAccountLine line, WarehouseItem? item) =>
        new(
            line.Id.Value,
            item?.Number ?? string.Empty,
            item?.Name ?? string.Empty,
            line.Quantity,
            line.ReturnedQuantity,
            line.Balance,
            line.EntryCount > 0 ? RentalValues.SwissDate(line.EnteredAt) : null,
            line.IsClosed,
            line.CreatedBy,
            line.CreatedAt,
            line.ModifiedBy,
            line.ModifiedAt,
            line.Version);

    /// <summary>Reiter «Güter».</summary>
    public static StoredGoodDto ToGoodDto(CustomerGood good, StorageLocationView view) =>
        new(
            good.Id.Value,
            good.UniqueNumber,
            good.LabelNumber,
            good.Quantity,
            good.ReturnedQuantity,
            good.Balance,
            good.LocationId?.Value,
            view.PathOf(good.LocationId),
            good.NetWeight,
            good.Owner,
            good.Description,
            good.Remarks,
            good.StoredSince,
            good.RentAccountLineId?.Value,
            good.CreatedBy,
            good.CreatedAt,
            good.ModifiedBy,
            good.ModifiedAt,
            good.Version);

    /// <summary>Nach Etiketten-Nr. (ohne Nummer am Schluss), dann Nr. (<c>XW:494</c>).</summary>
    public static IEnumerable<CustomerGood> SortGoods(IEnumerable<CustomerGood> goods) =>
        goods.OrderBy(good => good.LabelNumber ?? int.MaxValue).ThenBy(good => good.UniqueNumber);
}
