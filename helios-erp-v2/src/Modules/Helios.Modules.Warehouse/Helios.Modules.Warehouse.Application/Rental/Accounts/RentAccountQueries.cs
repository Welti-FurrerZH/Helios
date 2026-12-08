using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Rental.Accounts;

public sealed class SearchRentAccountsValidator : AbstractValidator<SearchRentAccounts>
{
    public SearchRentAccountsValidator()
    {
        RuleFor(query => query.Criteria).NotNull().WithMessage("Die Kriterien fehlen.");
        RuleFor(query => query.Criteria.Balance)
            .IsInEnum()
            .WithMessage("Der Saldo-Status ist ein Pflichtfeld (1 offene, 2 ausgeglichene, 3 alle Konti).")
            .When(query => query.Criteria is not null);
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage("Die Seite beginnt bei 1.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, SearchRentAccounts.MaxPageSize)
            .WithMessage($"Die Seitengrösse liegt zwischen 1 und {SearchRentAccounts.MaxPageSize}.");
    }
}

/// <summary>
/// Suche (R-20 bis R-24): Recht <c>view</c>; Nicht-Administratoren suchen im eigenen Bereich, auch wenn sie einen
/// anderen schicken (R-21). Namen von Kunde und Artikel kommen aus den Ports; fehlen sie, bleiben sie leer.
/// </summary>
public sealed class SearchRentAccountsHandler(
    IRentAccountReadStore store,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    ICurrentUser currentUser)
    : IQueryHandler<SearchRentAccounts, RentSearchResultDto>
{
    public async Task<Result<RentSearchResultDto>> Handle(SearchRentAccounts query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.View);
        if (access.IsFailed)
        {
            return Result.Fail<RentSearchResultDto>(access.Errors);
        }

        var criteria = query.Criteria;
        var restricted = await RentAccountSelection.RestrictedDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var isAdministrator = RentalPermissions.IsAdministrator(currentUser);
        var department = isAdministrator ? Optional(criteria.DepartmentId) : restricted;
        var filter = new RentSearchFilter(
            department,
            Optional(criteria.BranchId),
            Optional(criteria.CustomerId),
            criteria.DossierNumber,
            criteria.OrderNumber,
            Optional(criteria.ItemId),
            criteria.Balance);
        var page = await store.SearchAsync(filter, query.Page, query.PageSize, cancellationToken).ConfigureAwait(false);

        var customers = await RentAccountSelection.CustomersAsync(names, page.Rows.Select(row => row.CustomerId), cancellationToken).ConfigureAwait(false);
        var itemMap = await RentAccountSelection.ItemsAsync(items, page.Rows.Select(row => row.ItemId), cancellationToken).ConfigureAwait(false);
        var rows = page.Rows
            .Select(row =>
            {
                customers.TryGetValue(row.CustomerId, out var customer);
                itemMap.TryGetValue(row.ItemId, out var item);
                return new RentSearchRowDto(
                    row.AccountId,
                    row.OrderId,
                    row.OrderNumber,
                    row.OrderDate,
                    row.DossierNumber,
                    row.CustomerId,
                    customer?.Number ?? 0,
                    customer?.Name ?? string.Empty,
                    row.ItemId,
                    item?.Number ?? string.Empty,
                    item?.Name ?? string.Empty,
                    row.Quantity,
                    row.ReturnedQuantity,
                    row.Quantity - row.ReturnedQuantity);
            })
            .ToList();
        return Result.Ok(new RentSearchResultDto(PagedResult<RentSearchRowDto>.Create(rows, query.Page, query.PageSize, page.TotalCount), page.TotalBalance));
    }

    private static Guid? Optional(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}

/// <summary>
/// «Ok» des Suchdialogs (R-25, R-26): höchstens <see cref="RentalSettings.MaxSelection"/> Zeilen; je Konto die
/// Übersicht je Auftrag und Artikel und die Positionen mit den erlaubten Aktionen. Recht <c>view</c>.
/// </summary>
public sealed class LoadRentAccountsHandler(
    IRentAccountReadStore store,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IRentInvoicedPeriods invoiced,
    IRentOrderDirectory orders,
    IRentItemPricing pricing,
    RentalSettings settings,
    ICurrentUser currentUser)
    : IQueryHandler<LoadRentAccounts, IReadOnlyList<RentAccountViewDto>>
{
    public async Task<Result<IReadOnlyList<RentAccountViewDto>>> Handle(LoadRentAccounts query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.View);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<RentAccountViewDto>>(access.Errors);
        }

        var selection = query.Selection ?? [];
        if (selection.Count > settings.MaxSelection)
        {
            return Result.Fail<IReadOnlyList<RentAccountViewDto>>(RentalErrors.SelectionTooLarge(settings.MaxSelection));
        }

        var department = await RentAccountSelection.RestrictedDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await RentAccountSelection.LoadAsync(selection, department, store, names, items, invoiced, cancellationToken).ConfigureAwait(false);
        var rights = new RentLineRights(
            currentUser.HasPermission(RentalPermissions.Manage),
            currentUser.HasPermission(RentalPermissions.Edit) && orders.IsAvailable && pricing.IsAvailable);
        return Result.Ok<IReadOnlyList<RentAccountViewDto>>(loaded.Accounts.Select(account => RentAccountMapping.ToView(account, rights)).ToList());
    }
}

/// <summary>Journal einer Position (R-25): alle Buchungen (F-02), nach Valuta und Datum absteigend. Recht <c>view</c>.</summary>
public sealed class ListRentJournalHandler(
    IRentAccountReadStore store,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    ICurrentUser currentUser)
    : IQueryHandler<ListRentJournal, IReadOnlyList<RentJournalEntryDto>>
{
    public async Task<Result<IReadOnlyList<RentJournalEntryDto>>> Handle(ListRentJournal query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.View);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<RentJournalEntryDto>>(access.Errors);
        }

        var view = query.LineId == Guid.Empty ? null : await store.FindLineAsync(query.LineId, cancellationToken).ConfigureAwait(false);
        if (view is null || !await IsVisibleAsync(view.Line, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<IReadOnlyList<RentJournalEntryDto>>(RentalErrors.LineNotFound(query.LineId));
        }

        var entries = (await store.ListJournalAsync([query.LineId], cancellationToken).ConfigureAwait(false))
            .Where(entry => entry.LineId == view.Line.Id)
            .OrderByDescending(entry => entry.ValueDate)
            .ThenByDescending(entry => entry.MovedAt)
            .ToList();
        var itemMap = await RentAccountSelection.ItemsAsync(items, entries.Select(entry => entry.ItemId), cancellationToken).ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<RentJournalEntryDto>>(entries.Select(entry => RentAccountMapping.ToJournal(entry, itemMap)).ToList());
    }

    /// <summary>R-21 wie beim Laden: Die Zeile (Konto, Auftrag, Artikel) der Position muss den Bereich des Benutzers treffen.</summary>
    private async Task<bool> IsVisibleAsync(RentAccountLine line, CancellationToken cancellationToken)
    {
        var department = await RentAccountSelection.RestrictedDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        return await RentAccountSelection.IsVisibleAsync(line, department, store, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Fähigkeiten der Maske: angeschlossene Teile, Rechte, Bereich des Benutzers und die Obergrenze der Auswahl
/// (die Maske nimmt sie vom Server statt einer eigenen Zahl). Recht <c>view</c>.
/// </summary>
public sealed class GetRentalCapabilitiesHandler(
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IRentOrderDirectory orders,
    IRentItemPricing pricing,
    IRentInvoicedPeriods invoiced,
    IRentSerialNumbers serialNumbers,
    RentalSettings settings,
    ICurrentUser currentUser)
    : IQueryHandler<GetRentalCapabilities, RentalCapabilitiesDto>
{
    public async Task<Result<RentalCapabilitiesDto>> Handle(GetRentalCapabilities query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.View);
        if (access.IsFailed)
        {
            return Result.Fail<RentalCapabilitiesDto>(access.Errors);
        }

        Guid? department = null;
        if (names.IsAvailable && currentUser.Id is { } userId && userId.Value != Guid.Empty)
        {
            department = await names.GetUserDepartmentIdAsync(userId.Value, cancellationToken).ConfigureAwait(false);
        }

        return Result.Ok(new RentalCapabilitiesDto(
            orders.IsAvailable && pricing.IsAvailable,
            items.IsAvailable,
            names.IsAvailable,
            names.IsAvailable,
            invoiced.IsAvailable,
            serialNumbers.IsAvailable,
            currentUser.HasPermission(RentalPermissions.Edit),
            currentUser.HasPermission(RentalPermissions.Manage),
            RentalPermissions.IsAdministrator(currentUser),
            department is { } id && id != Guid.Empty ? id : null,
            settings.MaxSelection));
    }
}

/// <summary>Welche Aktionen der Benutzer auf Positionen ausführen darf (R-10, R-13, R-19).</summary>
/// <param name="CanManage">Recht <c>manage</c>: Buchung, schliessen, öffnen, Festpreis je Periode.</param>
/// <param name="CanSell">Recht <c>edit</c> und Auftrag samt Preisfindung angeschlossen.</param>
public sealed record RentLineRights(bool CanManage, bool CanSell);

/// <summary>Abbildung der geladenen Auswahl auf die Verträge der Maske.</summary>
public static class RentAccountMapping
{
    /// <summary>Ein Konto mit Übersicht (je Auftrag und Artikel, nach Auftrag und Artikeltext) und Positionen.</summary>
    public static RentAccountViewDto ToView(RentLoadedAccount account, RentLineRights rights)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(rights);
        var overview = account.Lines
            .GroupBy(line => (line.Line.OrderId, line.Line.ItemId))
            .Select(group =>
            {
                var first = group.First();
                var quantity = group.Sum(line => line.Line.Quantity);
                var returned = group.Sum(line => line.Line.ReturnedQuantity);
                return new RentOverviewRowDto(
                    group.Key.OrderId,
                    group.Select(line => line.Line.DossierNumber).FirstOrDefault(number => number is not null),
                    first.Line.OrderNumber,
                    first.Line.OrderDate,
                    group.Key.ItemId,
                    first.ItemName,
                    quantity,
                    returned,
                    quantity - returned);
            })
            .OrderBy(row => row.OrderNumber)
            .ThenBy(row => row.ItemName, RentAccountSelection.TextOrder)
            .ToList();
        return new RentAccountViewDto(
            account.AccountId,
            account.CustomerId,
            account.CustomerNumber,
            account.CustomerName,
            overview,
            account.Lines.Select(line => ToLine(line, rights)).ToList());
    }

    /// <summary>Eine Position mit den Aktionen nach Regel und Recht.</summary>
    public static RentLineDto ToLine(RentLoadedLine loaded, RentLineRights rights)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        ArgumentNullException.ThrowIfNull(rights);
        var line = loaded.Line;
        return new RentLineDto(
            line.Id.Value,
            line.Version,
            line.OrderId,
            line.OrderNumber,
            line.TaskNumber,
            line.ItemId,
            loaded.ItemNumber,
            loaded.ItemName,
            line.Quantity,
            line.ReturnedQuantity,
            line.Balance,
            line.EnteredAt,
            line.IsClosed,
            line.ClosedReason,
            loaded.InvoicedThrough,
            line.CreatedBy,
            line.ModifiedBy,
            rights.CanManage && RentLineRules.CanClose(line),
            rights.CanManage && RentLineRules.CanReopen(line),
            rights.CanSell && RentLineRules.CanSell(line),
            rights.CanManage && RentLineRules.CanBook(line),
            line.IsWarehouseRent,
            line.FixedPricePerPeriod,
            rights.CanManage && RentLineRules.CanSetFixedPrice(line));
    }

    /// <summary>Eine Journalzeile mit Nummer und Text ihres Artikels (beim Verkauf der Verkaufsartikel).</summary>
    public static RentJournalEntryDto ToJournal(RentJournalEntry entry, IReadOnlyDictionary<Guid, WarehouseItem> items)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(items);
        items.TryGetValue(entry.ItemId, out var item);
        return new RentJournalEntryDto(
            entry.Id.Value,
            entry.ItemId,
            item?.Number ?? string.Empty,
            item?.Name ?? string.Empty,
            entry.MoveType,
            entry.Kind,
            entry.Quantity,
            entry.Text,
            entry.ValueDate,
            entry.MovedAt,
            entry.CreatedBy);
    }
}
