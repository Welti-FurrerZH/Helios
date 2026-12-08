using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;

/// <summary>
/// Suche der Korrektur (R-KL-40): nur Güter mit Lagermiete-Zeile. Mit Auftrags-Nr. gelten deren Zeilen und der Kunde
/// ihres Kontos (eine unbekannte Nummer ergibt keine Treffer; das Original übersah sie und zeigte alle Güter); Bereich
/// und Sparte der Zeile schränken ein (berichtigt F-KL-16). Ohne Kunde, Auftrags-Nr. und Bereich wird nicht gesucht.
/// Bereich (KE 4.7, A-KL-12): ein Administrator wählt ihn frei; für jeden anderen Benutzer mit bekanntem Bereich gilt
/// immer der eigene, ein übergebener wird übergangen (das Original setzt ihn im Suchdialog und sperrt das Feld,
/// <c>CustomerGoodsCorrBooking.resolved.xml:5</c>, <c>:89</c>, <c>:141</c>; die Prozedur wertete ihn nur nicht aus).
/// </summary>
public sealed class SearchCorrectionGoodsHandler(ICorrectionReadStore store, IWarehouseNames names, ICurrentUser currentUser)
    : IQueryHandler<SearchCorrectionGoods, PagedResult<CorrectionGoodRowDto>>
{
    /// <summary>Regel: kein Kriterium.</summary>
    public const string CriterionRequiredRule = CustomerStorageRuleNames.CorrectionsPrefix + "criterion_required";

    public async Task<Result<PagedResult<CorrectionGoodRowDto>>> Handle(SearchCorrectionGoods query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.CorrectionsView);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<CorrectionGoodRowDto>>(access.Errors);
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var filter = new CorrectionGoodsFilter(
            scope.SeesAll ? Optional(query.DepartmentId) : scope.DepartmentId,
            Optional(query.BranchId),
            Optional(query.CustomerId),
            query.OrderNumber is > 0 ? query.OrderNumber : null);
        if (filter.CustomerId is null && filter.OrderNumber is null && filter.DepartmentId is null)
        {
            return Result.Fail<PagedResult<CorrectionGoodRowDto>>(CustomerStorageErrors.Rule(
                CriterionRequiredRule,
                "Bitte einen Kunden, eine Auftrags-Nr. oder einen Bereich angeben."));
        }

        var page = Math.Clamp(query.Page, 1, GoodsCorrectionLimits.MaxPage);
        var pageSize = query.PageSize < 1 ? GoodsCorrectionLimits.DefaultPageSize : Math.Min(query.PageSize, GoodsCorrectionLimits.MaxPageSize);
        var found = await store.SearchAsync(filter, page, pageSize, cancellationToken).ConfigureAwait(false);
        var items = found.Goods
            .Select(good => new CorrectionGoodRowDto(good.Id.Value, good.LabelNumber, good.Description, good.Balance))
            .ToList();
        return Result.Ok(PagedResult<CorrectionGoodRowDto>.Create(items, page, pageSize, found.TotalCount));
    }

    private static Guid? Optional(Guid? id) => id is { } value && value != Guid.Empty ? value : null;
}

/// <summary>
/// Laden der Korrektur (R-KL-41): je Auftrag und Artikel die Summen der Lagermiete-Zeilen der gewählten Güter (alle
/// nicht gelöschten Aufträge; das Original nur Aufträge aktiver Dossiers, vgl. A-KL-23), die Güter und je Gut sein
/// Journal (neueste zuerst).
/// </summary>
public sealed class LoadGoodsCorrectionHandler(
    ICorrectionReadStore store,
    IStorageLocations locations,
    IWarehouseItemCatalog items,
    ICurrentUser currentUser)
    : IQueryHandler<LoadGoodsCorrection, GoodsCorrectionDto>
{
    /// <summary>Regel: zu viele Journalzeilen.</summary>
    public const string TooManyJournalRowsRule = CustomerStorageRuleNames.CorrectionsPrefix + "too_many_journal_rows";

    public async Task<Result<GoodsCorrectionDto>> Handle(LoadGoodsCorrection query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.CorrectionsView);
        if (access.IsFailed)
        {
            return Result.Fail<GoodsCorrectionDto>(access.Errors);
        }

        var ids = query.GoodIds.Distinct().Select(id => new CustomerGoodId(id)).ToList();
        var loaded = (await store.ListGoodsAsync(ids, cancellationToken).ConfigureAwait(false))
            .Where(good => !good.IsDeleted)
            .ToDictionary(good => good.Id);
        var missing = ids.FirstOrDefault(id => !loaded.ContainsKey(id));
        if (!missing.IsEmpty)
        {
            return Result.Fail<GoodsCorrectionDto>(CustomerStorageErrors.GoodNotFound(missing.Value));
        }

        var goods = loaded.Values
            .OrderBy(good => good.LabelNumber is null)
            .ThenBy(good => good.LabelNumber)
            .ThenBy(good => good.UniqueNumber)
            .ToList();
        var journal = await store.ListJournalAsync(ids, GoodsCorrectionLimits.MaxJournalRows + 1, cancellationToken).ConfigureAwait(false);
        if (journal.Count > GoodsCorrectionLimits.MaxJournalRows)
        {
            return Result.Fail<GoodsCorrectionDto>(CustomerStorageErrors.Rule(
                TooManyJournalRowsRule,
                $"Die Güter haben mehr als {GoodsCorrectionLimits.MaxJournalRows} Journalzeilen. Bitte weniger Güter wählen."));
        }

        var lineIds = goods.Where(good => good.RentAccountLineId is { IsEmpty: false }).Select(good => good.RentAccountLineId!.Value).Distinct().ToList();
        IReadOnlyList<CorrectionLine> lines = lineIds.Count == 0 ? [] : await store.ListLinesAsync(lineIds, cancellationToken).ConfigureAwait(false);
        var groups = await RentGroupsAsync(lines, cancellationToken).ConfigureAwait(false);

        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        var position = goods.Select((good, index) => (good.Id, index)).ToDictionary(item => item.Id, item => item.index);
        var journalRows = journal
            .OrderBy(entry => position.TryGetValue(entry.GoodId, out var index) ? index : int.MaxValue)
            .ThenByDescending(entry => entry.MovedAt)
            .ThenByDescending(entry => entry.Id.Value)
            .Select(entry => new CorrectionJournalRowDto(
                entry.Id.Value,
                entry.GoodId.Value,
                entry.Movement,
                entry.Quantity,
                entry.ValueDate,
                entry.Text,
                view.PathOf(entry.FromLocationId),
                view.PathOf(entry.ToLocationId),
                entry.MovedAt,
                entry.Version))
            .ToList();

        return Result.Ok(new GoodsCorrectionDto(
            groups,
            [.. goods.Select(good => CustomerGoodMapping.ToDto(good, view))],
            journalRows));
    }

    private async Task<IReadOnlyList<CorrectionRentGroupDto>> RentGroupsAsync(IReadOnlyList<CorrectionLine> lines, CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
        {
            return [];
        }

        var itemIds = lines.Select(line => line.ItemId).Distinct().ToList();
        var names = items.IsAvailable
            ? (await items.GetManyAsync(itemIds, "de", cancellationToken).ConfigureAwait(false))
                .GroupBy(item => item.Id)
                .ToDictionary(group => group.Key, group => group.First())
            : new Dictionary<Guid, WarehouseItem>();
        return GoodsCorrectionGroups.Build(lines, names);
    }
}

/// <summary>Summen der Lagermiete-Zeilen je Auftrag und Artikel (R-KL-41).</summary>
public static class GoodsCorrectionGroups
{
    /// <summary>Je Auftrag und Artikel Menge, Rücknahme und Saldo; nach Auftrags-Nr., dann Artikel.</summary>
    public static IReadOnlyList<CorrectionRentGroupDto> Build(
        IEnumerable<CorrectionLine> lines,
        IReadOnlyDictionary<Guid, WarehouseItem> items)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(items);
        return lines
            .DistinctBy(line => line.Id)
            .GroupBy(line => (line.OrderId, line.ItemId))
            .Select(group =>
            {
                var first = group.First();
                var quantity = group.Sum(line => line.Quantity);
                var returned = group.Sum(line => line.ReturnedQuantity);
                var itemName = items.TryGetValue(first.ItemId, out var item) ? $"{item.Number} {item.Name}".Trim() : string.Empty;
                return new CorrectionRentGroupDto(
                    first.OrderId,
                    group.Select(line => line.DossierNumber).FirstOrDefault(number => number is not null),
                    first.OrderNumber,
                    first.OrderDate,
                    itemName,
                    quantity,
                    returned,
                    quantity - returned);
            })
            .OrderBy(group => group.OrderNumber)
            .ThenBy(group => group.ItemName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

/// <summary>
/// Speichern der Korrektur (R-KL-42): nur geänderte Journalzeilen, nur Valuta und Text; Mengen, Orte, Typ und das
/// Gut bleiben (berichtigt F-KL-17: das Original schrieb alle geladenen Zeilen und überschrieb die Zollfelder des
/// Guts). Scheitert eine Zeile, bleibt alles unverändert.
/// </summary>
public sealed class CorrectGoodsJournalHandler(IGoodsJournalRepository journal, ICurrentUser currentUser)
    : ICommandHandler<CorrectGoodsJournal>
{
    public async Task<Result> Handle(CorrectGoodsJournal command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.CorrectionsEdit);
        if (access.IsFailed)
        {
            return access;
        }

        var ids = command.Rows.Select(row => new GoodsJournalEntryId(row.Id)).ToList();
        var loaded = (await journal.FindManyAsync(ids, cancellationToken).ConfigureAwait(false))
            .Where(entry => !entry.IsDeleted)
            .ToDictionary(entry => entry.Id.Value);
        foreach (var row in command.Rows)
        {
            if (!loaded.TryGetValue(row.Id, out var entry))
            {
                return Result.Fail(CustomerStorageErrors.JournalEntryNotFound(row.Id));
            }

            if (entry.Version != row.ExpectedVersion)
            {
                return Result.Fail(CustomerStorageErrors.ConcurrentChange());
            }
        }

        try
        {
            foreach (var row in command.Rows)
            {
                var entry = loaded[row.Id];
                if (entry.Correct(row.ValueDate, row.Text))
                {
                    journal.Update(entry);
                }
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(CustomerStorageErrors.FromException(exception));
        }

        return Result.Ok();
    }
}
