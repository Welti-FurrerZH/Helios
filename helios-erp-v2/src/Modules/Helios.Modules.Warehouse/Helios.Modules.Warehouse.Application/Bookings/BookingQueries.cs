using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Structure;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Bookings;

// Abfragen des Reiters «Artikel-Lagerung» (Entwurf «Lager» 8.4 «L3»): Quellen eines Artikels, «aus Auftrag
// übernehmen» (R-L27) und «Artikel einlagern» (R-L31) mit dem Vorschlag eines Orts (R-L32).

// ---------------------------------------------------------------------------
// Datensätze
// ---------------------------------------------------------------------------

/// <summary>Etappe im Dialog «aus Auftrag übernehmen» (Spalten Dossier, Auftrag, Arbeitsschrittnr., Datum (Von), Kunde).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="DossierNumber">Nummer des Dossiers.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Arbeitsschrittnummer.</param>
/// <param name="DateFrom">«Datum (Von)».</param>
/// <param name="CustomerName">Name des Kunden (Annahme R-L27).</param>
public sealed record IssueTaskDto(Guid TaskId, long? DossierNumber, int OrderNumber, int TaskNumber, DateOnly DateFrom, string CustomerName);

/// <summary>
/// Vorgeschlagene Zeile der Erfassung. (LB) Zusätzlich zur Signatur in LE 8.4 Nummer und Bezeichnung des Artikels
/// und die Pfade der Orte, damit die Maske sie ohne weitere Abfragen zeigt.
/// </summary>
/// <param name="ItemId">Artikel.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="SourceLocationId">Quelle (Auslagern, R-L32).</param>
/// <param name="TargetLocationId">Ziel (Rücknahme, R-L32).</param>
/// <param name="OrderTaskText">Spalte «Bestellung»: «Auftragsnummer-M‹Etappe›».</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="TaskId">Etappe.</param>
/// <param name="PositionId">Auftragsposition.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung des Artikels.</param>
/// <param name="SourcePath">Pfad der Quelle mit Menge (R-L10).</param>
/// <param name="TargetPath">Pfad des Ziels (R-L10).</param>
public sealed record BookingLineProposalDto(
    Guid ItemId,
    decimal Quantity,
    Guid? SourceLocationId,
    Guid? TargetLocationId,
    string OrderTaskText,
    Guid? OrderId,
    Guid? TaskId,
    Guid? PositionId,
    string ItemNumber,
    string ItemName,
    string SourcePath,
    string TargetPath);

/// <summary>Vorschlag des Dialogs «Artikel einlagern» (R-L31).</summary>
/// <param name="TaskId">Die gefundene Etappe.</param>
/// <param name="IsReturnTask">Rücknahme-Etappe: Vorschlag aus dem ganzen Auftrag.</param>
/// <param name="Lines">Die Zeilen.</param>
/// <param name="Notes">Hinweise (z. B. Mietartikel mit Seriennummern, die nur der Scanner zurücknimmt).</param>
public sealed record ReturnProposalDto(Guid TaskId, bool IsReturnTask, IReadOnlyList<BookingLineProposalDto> Lines, IReadOnlyList<string> Notes);

// ---------------------------------------------------------------------------
// Quellen eines Artikels
// ---------------------------------------------------------------------------

/// <summary>Orte mit Bestand des Artikels im Sichtbereich, Pfad mit Menge (R-L10, R-L21).</summary>
/// <param name="ItemId">Der Artikel.</param>
public sealed record ListItemSources(Guid ItemId) : IQuery<IReadOnlyList<LocationOptionDto>>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class ListItemSourcesValidator : AbstractValidator<ListItemSources>
{
    /// <summary>Regeln.</summary>
    public ListItemSourcesValidator() => RuleFor(query => query.ItemId).NotEmpty();
}

/// <summary>Liest die Bestände über den Index (<c>tenant_id</c>, <c>item_id</c>) und filtert über den Baum.</summary>
public sealed class ListItemSourcesHandler(
    IStockRepository stock,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ListItemSources, IReadOnlyList<LocationOptionDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<LocationOptionDto>>> Handle(ListItemSources request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var quantities = new Dictionary<StorageLocationId, decimal>();
        foreach (var balance in await stock.ListOfItemsAsync([request.ItemId], cancellationToken).ConfigureAwait(false))
        {
            quantities[balance.LocationId] = quantities.GetValueOrDefault(balance.LocationId) + balance.Quantity;
        }

        return Result.Ok(LocationOptionBuilder.Build(tree, scope, [], quantities, stockOnly: true, showQuantity: true, search: null));
    }
}

// ---------------------------------------------------------------------------
// «aus Auftrag übernehmen» (R-L27)
// ---------------------------------------------------------------------------

/// <summary>
/// Etappen mit auszulagernden Positionen im Dispositionsbereich des Benutzers (R-L27); ohne bekannten Bereich
/// alle. Ohne Auftrag (P-L1) leer.
/// </summary>
/// <param name="Search">Auftragsnummer, optional mit «-M‹Etappe›»; leer = alle.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite (1 bis 200).</param>
public sealed record ListIssueTasks(string? Search, int Page = 1, int PageSize = 50) : IQuery<PagedResult<IssueTaskDto>>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class ListIssueTasksValidator : AbstractValidator<ListIssueTasks>
{
    /// <summary>Regeln.</summary>
    public ListIssueTasksValidator()
    {
        RuleFor(query => query.Search).MaximumLength(50);
        RuleFor(query => query.Page).InclusiveBetween(1, StructureSupport.MaxPage);
        RuleFor(query => query.PageSize).InclusiveBetween(1, BookingLimits.MaxPageSize);
    }
}

/// <summary>Liest die Etappen über P-L1 und die Namen (Dossier, Kunde) über P-L3, je höchstens eine Seite.</summary>
public sealed class ListIssueTasksHandler(
    IWarehouseOrderGateway orders,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ListIssueTasks, PagedResult<IssueTaskDto>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<IssueTaskDto>>> Handle(ListIssueTasks request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        if (!orders.IsAvailable)
        {
            return Result.Ok(PagedResult<IssueTaskDto>.Empty(request.Page, request.PageSize));
        }

        var department = await StructureSupport.UserDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim();
        var tasks = await orders.ListIssueTasksAsync(department, search, request.Page, request.PageSize, cancellationToken).ConfigureAwait(false);
        if (tasks.IsFailed)
        {
            return Result.Fail<PagedResult<IssueTaskDto>>(tasks.Errors);
        }

        var page = tasks.Value;
        var dossierIds = page.Items.Select(task => task.DossierId).OfType<Guid>().Distinct().ToList();
        var customerIds = page.Items.Select(task => task.CustomerId).OfType<Guid>().Distinct().ToList();
        var dossiers = dossierIds.Count == 0
            ? new Dictionary<Guid, long?>()
            : (await names.GetDossiersAsync(dossierIds, cancellationToken).ConfigureAwait(false))
                .GroupBy(dossier => dossier.Id)
                .ToDictionary(group => group.Key, group => group.First().Number);
        var customers = customerIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await names.GetCustomersAsync(customerIds, cancellationToken).ConfigureAwait(false))
                .GroupBy(customer => customer.Id)
                .ToDictionary(group => group.Key, group => group.First().Name);

        return Result.Ok(page.Map(task => new IssueTaskDto(
            task.TaskId,
            task.DossierId is { } dossier ? dossiers.GetValueOrDefault(dossier) : null,
            task.OrderNumber,
            task.TaskNumber,
            task.DateFrom,
            task.CustomerId is { } customer ? customers.GetValueOrDefault(customer) ?? string.Empty : string.Empty)));
    }
}

/// <summary>
/// Je auszulagernde Position der Etappe eine Zeile (R-L27): Artikel, bestellte Menge, Bestellung, Quelle nach
/// R-L32.
/// </summary>
/// <param name="TaskId">Die Etappe.</param>
public sealed record ProposeIssueLines(Guid TaskId) : IQuery<IReadOnlyList<BookingLineProposalDto>>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class ProposeIssueLinesValidator : AbstractValidator<ProposeIssueLines>
{
    /// <summary>Regeln.</summary>
    public ProposeIssueLinesValidator() => RuleFor(query => query.TaskId).NotEmpty();
}

/// <summary>Liest die Positionen über P-L1, Artikel über P-L4 und die Bestände der Artikel über den Index.</summary>
public sealed class ProposeIssueLinesHandler(
    IWarehouseOrderGateway orders,
    IStockRepository stock,
    IWarehouseTreeReader trees,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ProposeIssueLines, IReadOnlyList<BookingLineProposalDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<BookingLineProposalDto>>> Handle(ProposeIssueLines request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var positions = await orders.ListIssuePositionsAsync(request.TaskId, cancellationToken).ConfigureAwait(false);
        if (positions.IsFailed)
        {
            return Result.Fail<IReadOnlyList<BookingLineProposalDto>>(positions.Errors);
        }

        var rows = positions.Value.Where(position => !position.IsDeleted).ToList();
        if (rows.Count == 0)
        {
            return Result.Ok<IReadOnlyList<BookingLineProposalDto>>([]);
        }

        var suggest = await LocationSuggestion.CreateAsync(rows.Select(row => row.ItemId), stock, trees, names, currentUser, cancellationToken).ConfigureAwait(false);
        var catalog = await ProposalItems.LoadAsync(items, rows.Select(row => row.ItemId), cancellationToken).ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<BookingLineProposalDto>>(rows
            .Select(row =>
            {
                var source = suggest.Pick(row.ItemId);
                var item = catalog.GetValueOrDefault(row.ItemId);
                return new BookingLineProposalDto(
                    row.ItemId,
                    row.Quantity,
                    source?.LocationId.Value,
                    null,
                    BookingFormat.OrderTask(row.OrderNumber, row.TaskNumber),
                    row.OrderId,
                    row.TaskId,
                    row.PositionId,
                    item?.Number ?? string.Empty,
                    item?.Name ?? string.Empty,
                    source is null ? string.Empty : LocationRules.SelectionPath(source.Path, false, false, source.Quantity),
                    string.Empty);
            })
            .ToList());
    }
}

// ---------------------------------------------------------------------------
// «Artikel einlagern» (R-L31)
// ---------------------------------------------------------------------------

/// <summary>
/// Vorschlag der Rücknahme zu Auftrags- und Arbeitsschrittnummer (R-L31): Rücknahme-Etappe → offene Mietartikel
/// des ganzen Auftrags (Mietkonto) und gelieferte Verkaufsartikel des Auftrags; sonst die der Etappe. Mietartikel
/// mit Seriennummern stehen nicht zur Wahl. Ziel nach R-L32.
/// </summary>
/// <param name="OrderNumber">Auftragsnummer (Feld «Auftr.-Nr.»).</param>
/// <param name="TaskNumber">Arbeitsschrittnummer.</param>
public sealed record ProposeReturnLines(int OrderNumber, int TaskNumber) : IQuery<ReturnProposalDto>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class ProposeReturnLinesValidator : AbstractValidator<ProposeReturnLines>
{
    /// <summary>Regeln.</summary>
    public ProposeReturnLinesValidator()
    {
        RuleFor(query => query.OrderNumber).GreaterThan(0);
        RuleFor(query => query.TaskNumber).GreaterThan(0);
    }
}

/// <summary>Liest Etappe und Positionen über P-L1, offene Mietmengen über <see cref="IRentLedger"/>.</summary>
public sealed class ProposeReturnLinesHandler(
    IWarehouseOrderGateway orders,
    IRentLedger rentLedger,
    IStockRepository stock,
    IWarehouseTreeReader trees,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ProposeReturnLines, ReturnProposalDto>
{
    /// <summary>Regel: Auftrag gelöscht.</summary>
    public const string OrderDeletedRule = "warehouse.booking.order_deleted";

    /// <inheritdoc />
    public async Task<Result<ReturnProposalDto>> Handle(ProposeReturnLines request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        if (!orders.IsAvailable)
        {
            return Result.Fail<ReturnProposalDto>(WarehouseErrors.Rule(BookingRuleNames.OrderUnavailable, "Der Auftrag ist nicht angeschlossen."));
        }

        var task = await orders.FindTaskAsync(request.OrderNumber, request.TaskNumber, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return Result.Fail<ReturnProposalDto>(new NotFoundError("Arbeitsschritt", BookingFormat.OrderTask(request.OrderNumber, request.TaskNumber)));
        }

        if (task.IsDeleted)
        {
            return Result.Fail<ReturnProposalDto>(WarehouseErrors.Rule(OrderDeletedRule, "Der Auftrag ist gelöscht."));
        }

        var positions = await orders.ListReturnPositionsAsync(task.TaskId, cancellationToken).ConfigureAwait(false);
        if (positions.IsFailed)
        {
            return Result.Fail<ReturnProposalDto>(positions.Errors);
        }

        var open = (await rentLedger.ListOpenAsync(task.OrderId, cancellationToken).ConfigureAwait(false))
            .Where(row => row.Balance > 0m && (task.IsReturn || row.TaskId == task.TaskId))
            .ToList();
        var sales = positions.Value
            .Where(row => !row.IsDeleted && row.GroupTypeNumber == 1 && row.DeliveredQuantity > 0m)
            .ToList();

        var itemIds = sales.Select(row => row.ItemId).Concat(open.Select(row => row.ItemId)).ToList();
        var catalog = await ProposalItems.LoadAsync(items, itemIds, cancellationToken).ConfigureAwait(false);
        var suggest = await LocationSuggestion.CreateAsync(itemIds, stock, trees, names, currentUser, cancellationToken).ConfigureAwait(false);
        var taskNumbers = positions.Value.GroupBy(row => row.TaskId).ToDictionary(group => group.Key, group => group.First().TaskNumber);

        var notes = new List<string>();
        var lines = new List<BookingLineProposalDto>();
        BookingLineProposalDto Line(Guid itemId, decimal quantity, Guid? positionId, int taskNumber)
        {
            var target = suggest.Pick(itemId);
            var item = catalog.GetValueOrDefault(itemId);
            return new BookingLineProposalDto(
                itemId,
                quantity,
                null,
                target?.LocationId.Value,
                BookingFormat.OrderTask(task.OrderNumber, taskNumber),
                task.OrderId,
                task.TaskId,
                positionId,
                item?.Number ?? string.Empty,
                item?.Name ?? string.Empty,
                string.Empty,
                target is null ? string.Empty : LocationRules.SelectionPath(target.Path, false, false, null));
        }

        // Miete und Hilfsmaterial: offene Menge laut Mietkonto (R-L31), je Position und Artikel zusammengefasst.
        foreach (var group in open.GroupBy(row => (row.PositionId, row.ItemId, row.TaskId)))
        {
            var item = catalog.GetValueOrDefault(group.Key.ItemId);
            if (item is { HasSerialNumbers: true })
            {
                notes.Add($"{item.Number} {item.Name}: Mietartikel mit Seriennummern nimmt der Scanner zurück.".Trim());
                continue;
            }

            var taskNumber = taskNumbers.TryGetValue(group.Key.TaskId, out var number) ? number : request.TaskNumber;
            lines.Add(Line(group.Key.ItemId, group.Sum(row => row.Balance), group.Key.PositionId, taskNumber));
        }

        // Verkauf: gelieferte Menge der Positionen (R-L31).
        foreach (var row in sales)
        {
            lines.Add(Line(row.ItemId, row.DeliveredQuantity, row.PositionId, row.TaskNumber));
        }

        if (lines.Count == 0 && notes.Count == 0)
        {
            notes.Add("Für diesen Arbeitsschritt ist nichts zurückzunehmen.");
        }

        return Result.Ok(new ReturnProposalDto(task.TaskId, task.IsReturn, lines, notes.Distinct().ToList()));
    }
}

// ---------------------------------------------------------------------------
// Gemeinsam
// ---------------------------------------------------------------------------

/// <summary>Artikel der Vorschläge (Nummer, Bezeichnung, Seriennummern); ohne Artikelstamm leer.</summary>
internal static class ProposalItems
{
    public static async Task<Dictionary<Guid, WarehouseItem>> LoadAsync(
        IWarehouseItemCatalog items,
        IEnumerable<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        var ids = itemIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var result = new Dictionary<Guid, WarehouseItem>();
        if (ids.Count == 0 || !items.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in ids.Chunk(BookingLimits.MaxIdsPerCall))
        {
            foreach (var item in await items.GetManyAsync(chunk, BookingLimits.Language, cancellationToken).ConfigureAwait(false))
            {
                result[item.Id] = item;
            }
        }

        return result;
    }
}

/// <summary>
/// R-L32: Vorschlag eines Orts für einen Artikel – Fach, Container oder Liftvan im Lager und im Sichtbereich, mit
/// Freigabe für den Bereich des Benutzers (ohne bekannten Bereich: jeder sichtbare) und Bestand des Artikels; der
/// mit der grössten Menge, bei Gleichstand der Pfad alphabetisch (F-L29).
/// </summary>
internal sealed class LocationSuggestion
{
    private readonly Dictionary<Guid, List<SourceCandidate>> _byItem;

    private LocationSuggestion(Dictionary<Guid, List<SourceCandidate>> byItem) => _byItem = byItem;

    public static async Task<LocationSuggestion> CreateAsync(
        IEnumerable<Guid> itemIds,
        IStockRepository stock,
        IWarehouseTreeReader trees,
        IWarehouseNames names,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var ids = itemIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var byItem = new Dictionary<Guid, List<SourceCandidate>>();
        if (ids.Count == 0)
        {
            return new LocationSuggestion(byItem);
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var department = await StructureSupport.UserDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var balances = new List<StockBalance>();
        foreach (var chunk in ids.Chunk(StructureSupport.ChunkSize))
        {
            balances.AddRange(await stock.ListOfItemsAsync(chunk, cancellationToken).ConfigureAwait(false));
        }

        foreach (var group in balances.Where(balance => balance.Quantity > 0m).GroupBy(balance => (balance.ItemId, balance.LocationId)))
        {
            var node = tree.Find(group.Key.LocationId);
            if (node is null
                || !node.IsStockLocation
                || !tree.IsInWarehouse(node.Id)
                || !scope.CanSee(tree, node.Id)
                || (department is { } shared && !node.ShareDepartmentIds.Contains(shared)))
            {
                continue;
            }

            if (!byItem.TryGetValue(group.Key.ItemId, out var list))
            {
                list = [];
                byItem[group.Key.ItemId] = list;
            }

            list.Add(new SourceCandidate(node.Id, tree.PathOf(node.Id), group.Sum(balance => balance.Quantity)));
        }

        return new LocationSuggestion(byItem);
    }

    /// <summary>Der vorgeschlagene Ort für den Artikel; sonst <c>null</c>.</summary>
    public SourceCandidate? Pick(Guid itemId) =>
        _byItem.TryGetValue(itemId, out var candidates) ? SourceSuggestion.Pick(candidates) : null;
}
