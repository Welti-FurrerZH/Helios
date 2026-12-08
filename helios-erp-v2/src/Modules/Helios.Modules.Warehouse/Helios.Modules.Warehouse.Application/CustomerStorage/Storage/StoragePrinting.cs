using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Storage;

public sealed class BuildCustomerStorageListValidator : AbstractValidator<BuildCustomerStorageList>
{
    public BuildCustomerStorageListValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty().WithMessage("Der Auftrag ist ein Pflichtfeld.");
        RuleFor(query => query.Kind).IsInEnum().WithMessage("Bitte eine Liste wählen (1, 2 oder 3).");
    }
}

/// <summary>
/// Listen 1 bis 3 eines Auftrags (5.7) als PDF im Drucklayout des Bereichs des Auftrags (P-W5; scheitert das Lesen,
/// ohne Briefkopf). Listen 1 und 2 mit Stichtag rechnen Saldo und Güter an Lager aus den Journalen
/// (<see cref="GoodsStockAtDate"/>, Umlagerungen zählen 0, F-KL-13); ohne Stichtag zeigen sie den aktuellen Stand.
/// Liste 3 zeigt den aktuellen Stand mit beiden Journalen. Recht <c>.view</c>; ohne Nebenwirkung.
/// </summary>
public sealed class BuildCustomerStorageListHandler(
    ICustomerStorageOrderDirectory orders,
    ICustomerStorageReadStore store,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IStorageLocations locations,
    IWarehousePrintLayoutSource layouts,
    IPdfRenderer renderer,
    IDateTimeProvider clock,
    ICurrentUser currentUser,
    ILogger<BuildCustomerStorageListHandler> logger)
    : IQueryHandler<BuildCustomerStorageList, CustomerStoragePdf>
{
    public async Task<Result<CustomerStoragePdf>> Handle(BuildCustomerStorageList query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageView);
        if (access.IsFailed)
        {
            return access;
        }

        if (!Enum.IsDefined(query.Kind))
        {
            return Result.Fail(new ValidationError(nameof(query.Kind), "Bitte eine Liste wählen (1, 2 oder 3)."));
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await StorageAccess.LoadOrderAsync(orders, scope, query.OrderId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var order = loaded.Value;
        var lines = (await store.ListOrderLinesAsync(order.Id, cancellationToken).ConfigureAwait(false)).Select(line => line.Line).ToList();
        var lineIds = lines.Select(line => line.Id).ToList();
        IReadOnlyList<CustomerGood> goods = lineIds.Count == 0 ? [] : await store.ListGoodsOfLinesAsync(lineIds, cancellationToken).ConfigureAwait(false);
        if (goods.Count > StorageLimits.MaxPrintRows)
        {
            return Result.Fail(StorageErrors.TooManyRows(StorageLimits.MaxPrintRows));
        }

        var cutoff = query.Kind == CustomerStorageListKind.JournalAndInventory ? null : query.CutoffDate;
        var needsJournals = cutoff is not null || query.Kind == CustomerStorageListKind.JournalAndInventory;
        IReadOnlyList<RentJournalEntry> rentJournal = [];
        IReadOnlyList<GoodsJournalEntry> goodsJournal = [];
        if (needsJournals && lineIds.Count > 0)
        {
            rentJournal = await store.ListRentJournalAsync(lineIds, StorageLimits.MaxPrintJournalRows + 1, cancellationToken).ConfigureAwait(false);
            goodsJournal = goods.Count == 0
                ? []
                : await store.ListGoodsJournalAsync(goods.Select(good => good.Id).ToList(), StorageLimits.MaxPrintJournalRows + 1, cancellationToken).ConfigureAwait(false);
            if (rentJournal.Count > StorageLimits.MaxPrintJournalRows || goodsJournal.Count > StorageLimits.MaxPrintJournalRows)
            {
                return Result.Fail(StorageErrors.TooManyRows(StorageLimits.MaxPrintJournalRows));
            }
        }

        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        var itemIds = lines.Select(line => line.ItemId).Concat(rentJournal.Select(entry => entry.ItemId));
        var itemNames = await StorageNames.ItemsAsync(items, itemIds, cancellationToken).ConfigureAwait(false);
        var header = await StorageNames.HeaderAsync(names, order, cancellationToken).ConfigureAwait(false);
        var today = clock.Today;
        var input = StorageListBuilder.Build(query.Kind, header, cutoff, today, lines, goods, rentJournal, goodsJournal, itemNames, view);

        var document = StoragePrintComposer.ComposeList(input);
        var layout = await StoragePrintSupport.LayoutAsync(layouts, order.DepartmentId, logger, cancellationToken).ConfigureAwait(false);
        return await StoragePrintSupport.RenderAsync(
            renderer,
            layout is null ? document : layout.ApplyTo(document),
            StoragePrintComposer.FileName(query.Kind, order.Number),
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Liste 12 «Kundenlager Lagerliste» (5.7; berichtigt F-KL-23): Lagermiete-Zeilen mit Saldo ungleich 0 (auch
/// geschlossene), ohne Artikel mit Kennzeichen «Lagerbox»; der gewählte Bereich filtert (Nicht-Administratoren immer
/// der eigene), «alle» ohne Filter (A-KL-24); mit Lager nur offene Zeilen mit Gütern in diesem Lager. Gruppiert nach
/// Bereich des Auftrags, sortiert nach Kunde; Lagerort = erster Ort eines Guts der Zeile (nach Etiketten-Nr.). Recht
/// <c>.view</c>. Gelesen werden bis <see cref="StorageLimits.MaxOccupancyLines"/> Zeilen, damit die Filter «Lagerbox» und
/// «Lager» wirken; gedruckt werden höchstens <see cref="StorageLimits.MaxPrintRows"/> Tabellenzeilen samt der Zeile
/// «Anzahl» je Bereich (Grenze der Druckgrundlage), sonst «Bitte einschränken». Das Original druckt alle Zeilen.
/// </summary>
public sealed class BuildStorageOccupancyListHandler(
    ICustomerStorageReadStore store,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IStorageLocations locations,
    IWarehousePrintLayoutSource layouts,
    IPdfRenderer renderer,
    IDateTimeProvider clock,
    ICurrentUser currentUser,
    ILogger<BuildStorageOccupancyListHandler> logger)
    : IQueryHandler<BuildStorageOccupancyList, CustomerStoragePdf>
{
    public async Task<Result<CustomerStoragePdf>> Handle(BuildStorageOccupancyList query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageView);
        if (access.IsFailed)
        {
            return access;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var department = scope.SeesAll ? NonEmpty(query.DepartmentId) : scope.DepartmentId;
        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        LocationNode? warehouse = null;
        if (NonEmpty(query.WarehouseId) is { } warehouseId)
        {
            var id = StorageLocationId.From(warehouseId);
            warehouse = view.Tree.Find(id);
            if (warehouse is null || warehouse.Kind != StorageLocationKind.Warehouse || !scope.CanSee(view.Tree, id))
            {
                return Result.Fail(StorageErrors.WarehouseNotSelectable());
            }
        }

        var lines = await store.ListBalanceLinesAsync(department, StorageLimits.MaxOccupancyLines + 1, cancellationToken).ConfigureAwait(false);
        if (lines.Count > StorageLimits.MaxOccupancyLines)
        {
            return Result.Fail(StorageErrors.TooManyRows(StorageLimits.MaxOccupancyLines));
        }

        var itemFacts = await StorageNames.ItemsAsync(items, lines.Select(line => line.Line.ItemId), cancellationToken).ConfigureAwait(false);
        var kept = lines
            .Where(line => itemFacts.GetValueOrDefault(line.Line.ItemId) is not { IsWarehouseBox: true })
            .Where(line => warehouse is null || !line.Line.IsClosed)
            .ToList();
        if (warehouse is null && TableRows(kept.Count, kept.Select(line => line.Line.DepartmentId).Distinct().Count()) > StorageLimits.MaxPrintRows)
        {
            return Result.Fail(StorageErrors.TooManyRows(StorageLimits.MaxPrintRows));
        }

        IReadOnlyList<StoredGoodPlace> places = kept.Count == 0
            ? []
            : await store.ListStoredPlacesAsync(kept.Select(line => line.Line.Id).ToList(), cancellationToken).ConfigureAwait(false);
        var customers = await StorageNames.CustomersAsync(names, kept.Select(line => (Guid?)line.CustomerId), cancellationToken).ConfigureAwait(false);
        var departments = names.IsAvailable
            ? (await names.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false)).GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First())
            : new Dictionary<Guid, WarehouseDepartment>();

        var input = StorageOccupancyBuilder.Build(
            kept,
            places,
            warehouse,
            view,
            itemFacts,
            customers,
            departments,
            department is { } selected ? departments.GetValueOrDefault(selected)?.Name ?? string.Empty : StoragePrintComposer.All,
            clock.Today);
        if (TableRows(input.Groups.Sum(group => group.Rows.Count), input.Groups.Count) > StorageLimits.MaxPrintRows)
        {
            return Result.Fail(StorageErrors.TooManyRows(StorageLimits.MaxPrintRows));
        }

        var document = StoragePrintComposer.ComposeOccupancy(input);
        var layout = await StoragePrintSupport.LayoutAsync(layouts, department ?? scope.DepartmentId, logger, cancellationToken).ConfigureAwait(false);
        return await StoragePrintSupport.RenderAsync(
            renderer,
            layout is null ? document : layout.ApplyTo(document),
            StoragePrintComposer.OccupancyFileName(clock.Today),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tabellenzeilen der Liste 12: je Zeile eine, je Bereich die Zeile «Anzahl».</summary>
    internal static int TableRows(int rows, int groups) => rows + groups;

    private static Guid? NonEmpty(Guid? id) => id is { } value && value != Guid.Empty ? value : null;
}

/// <summary>Daten der Listen 1 bis 3 (rein, ohne Datenzugriff).</summary>
internal static class StorageListBuilder
{
    public static StorageListInput Build(
        CustomerStorageListKind kind,
        StorageOrderHeaderDto header,
        DateOnly? cutoff,
        DateOnly today,
        IReadOnlyList<RentAccountLine> lines,
        IReadOnlyList<CustomerGood> goods,
        IReadOnlyList<RentJournalEntry> rentJournal,
        IReadOnlyList<GoodsJournalEntry> goodsJournal,
        IReadOnlyDictionary<Guid, WarehouseItem> items,
        StorageLocationView view)
    {
        var listLines = lines
            .Select(line =>
            {
                var item = items.GetValueOrDefault(line.ItemId);
                var (quantity, returned) = cutoff is { } day ? LineAt(line, rentJournal, day) : (line.Quantity, line.ReturnedQuantity);
                return new StorageListLine(item?.Number ?? string.Empty, item?.Name ?? string.Empty, quantity, returned, quantity - returned, line.IsClosed);
            })
            .ToList();

        var journalByGood = goodsJournal.GroupBy(entry => entry.GoodId).ToDictionary(group => group.Key, group => group.ToList());
        var listGoods = StorageMapping.SortGoods(goods)
            .Select(good =>
            {
                if (cutoff is { } day)
                {
                    var entries = journalByGood.GetValueOrDefault(good.Id) ?? [];
                    var position = GoodsStockAtDate.Compute(
                        entries.Select(entry => new GoodsMovementEntry(entry.Movement, entry.Quantity, entry.ValueDate, entry.MovedAt, entry.FromLocationId, entry.ToLocationId)),
                        day);
                    return position.IsStored
                        ? new StorageListGood(good.UniqueNumber, good.LabelNumber, good.Description, good.Owner, view.PathOf(position.LocationId), position.Quantity)
                        : null;
                }

                return good.IsStored
                    ? new StorageListGood(good.UniqueNumber, good.LabelNumber, good.Description, good.Owner, view.PathOf(good.LocationId), good.Balance)
                    : null;
            })
            .OfType<StorageListGood>()
            .ToList();

        IReadOnlyList<StorageListRentEntry> rentRows = [];
        IReadOnlyList<StorageListGoodsEntry> goodsRows = [];
        if (kind == CustomerStorageListKind.JournalAndInventory)
        {
            rentRows = rentJournal
                .OrderBy(entry => entry.ValueDate)
                .ThenBy(entry => entry.MovedAt)
                .Select(entry =>
                {
                    var item = items.GetValueOrDefault(entry.ItemId);
                    return new StorageListRentEntry(item?.Number ?? string.Empty, item?.Name ?? string.Empty, entry.MoveType, entry.Quantity, entry.Text, entry.ValueDate, entry.MovedAt);
                })
                .ToList();
            var goodsById = goods.ToDictionary(good => good.Id);
            goodsRows = goodsJournal
                .Where(entry => goodsById.ContainsKey(entry.GoodId))
                .Select(entry => (Entry: entry, Good: goodsById[entry.GoodId]))
                .OrderBy(row => row.Good.LabelNumber ?? int.MaxValue)
                .ThenBy(row => row.Good.UniqueNumber)
                .ThenBy(row => row.Entry.ValueDate)
                .ThenBy(row => row.Entry.MovedAt)
                .Select(row => new StorageListGoodsEntry(
                    row.Good.LabelNumber,
                    row.Good.UniqueNumber,
                    row.Good.Description,
                    row.Entry.Movement,
                    row.Entry.Quantity,
                    view.PathOf(row.Entry.FromLocationId),
                    view.PathOf(row.Entry.ToLocationId),
                    row.Entry.Text,
                    row.Entry.ValueDate,
                    row.Entry.MovedAt))
                .ToList();
        }

        return new StorageListInput(kind, header, cutoff, today, listLines, listGoods, rentRows, goodsRows);
    }

    /// <summary>Menge und Rücknahme der Zeile am Stichtag: Buchungen mit Valuta bis und mit Stichtag.</summary>
    public static (decimal Quantity, decimal Returned) LineAt(RentAccountLine line, IEnumerable<RentJournalEntry> journal, DateOnly cutoff)
    {
        var entries = journal.Where(entry => entry.LineId == line.Id && entry.ValueDate <= cutoff).ToList();
        return (
            entries.Where(entry => entry.MoveType == RentMoveType.Delivery).Sum(entry => entry.Quantity),
            entries.Where(entry => entry.MoveType == RentMoveType.Return).Sum(entry => entry.Quantity));
    }
}

/// <summary>Daten der Liste 12 (rein, ohne Datenzugriff).</summary>
internal static class StorageOccupancyBuilder
{
    public static OccupancyListInput Build(
        IReadOnlyList<StorageLineView> lines,
        IReadOnlyList<StoredGoodPlace> places,
        LocationNode? warehouse,
        StorageLocationView view,
        IReadOnlyDictionary<Guid, WarehouseItem> items,
        IReadOnlyDictionary<Guid, WarehouseCustomer> customers,
        IReadOnlyDictionary<Guid, WarehouseDepartment> departments,
        string departmentLabel,
        DateOnly printDate)
    {
        var placesByLine = places
            .Where(place => warehouse is null || view.Tree.WarehouseOf(place.LocationId)?.Id == warehouse.Id)
            .GroupBy(place => place.LineId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(place => place.LabelNumber ?? int.MaxValue).ThenBy(place => place.UniqueNumber).First().LocationId);

        var rows = lines
            .Where(line => warehouse is null || (!line.Line.IsClosed && placesByLine.ContainsKey(line.Line.Id)))
            .Select(line => (View: line, Customer: customers.GetValueOrDefault(line.CustomerId)?.Name ?? string.Empty))
            .ToList();

        var groups = rows
            .GroupBy(row => row.View.Line.DepartmentId)
            .Select(group => (Name: departments.GetValueOrDefault(group.Key)?.Name ?? string.Empty, Rows: group))
            .OrderBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => new OccupancyListGroup(
                group.Name,
                group.Rows
                    .OrderBy(row => row.Customer, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(row => row.View.Line.OrderNumber)
                    .ThenBy(row => row.View.Line.TaskNumber)
                    .Select(row => new OccupancyListRow(
                        row.View.Line.DossierNumber,
                        row.View.Line.OrderNumber,
                        row.Customer,
                        items.GetValueOrDefault(row.View.Line.ItemId)?.Name ?? string.Empty,
                        placesByLine.TryGetValue(row.View.Line.Id, out var location) ? view.PathOf(location) : string.Empty,
                        row.View.Line.Quantity,
                        row.View.Line.ReturnedQuantity,
                        row.View.Line.Balance))
                    .ToList()))
            .ToList();

        return new OccupancyListInput(
            departmentLabel,
            warehouse is null ? StoragePrintComposer.All : warehouse.Name,
            printDate,
            groups);
    }
}

/// <summary>Drucklayout und Erzeugen des PDF.</summary>
internal static class StoragePrintSupport
{
    /// <summary>Layout des Bereichs (P-W5); scheitert das Lesen, erscheint der Druck ohne Briefkopf.</summary>
    public static async Task<WarehousePrintLayout?> LayoutAsync(
        IWarehousePrintLayoutSource layouts,
        Guid? departmentId,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var layout = await layouts.GetAsync(departmentId, cancellationToken).ConfigureAwait(false);
        if (layout.IsFailed)
        {
            logger.LogWarning(
                "Kundenlager drucken: Das Drucklayout des Bereichs {DepartmentId} liess sich nicht lesen ({Reason}); der Druck erscheint ohne Briefkopf.",
                departmentId,
                string.Join("; ", layout.Errors.Select(error => error.Message)));
            return null;
        }

        return layout.Value;
    }

    public static async Task<Result<CustomerStoragePdf>> RenderAsync(
        IPdfRenderer renderer,
        PrintDocument document,
        string fileName,
        CancellationToken cancellationToken)
    {
        try
        {
            var pdf = await renderer.RenderAsync(document, cancellationToken).ConfigureAwait(false);
            return Result.Ok(new CustomerStoragePdf(pdf.Content, fileName, pdf.PageCount));
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail(StorageErrors.NotPrintable(exception.Message));
        }
    }
}
