using FluentResults;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Application.Prices;

// ---------------------------------------------------------------------------
// Abfragen der Maske «Artikelpreise» (brauchen das Leserecht der Maske)
// ---------------------------------------------------------------------------

/// <summary>
/// Alle Preislisten mit ihren Perioden, sortiert nach Bezeichnung (Altsystem: der Baum der Maske,
/// <c>usp_ITEM_GetItemPrice</c> mit <c>@IsProc = 1</c>).
/// </summary>
public sealed record ListPriceLists : IQuery<IReadOnlyList<PriceListDto>>;

public sealed class ListPriceListsHandler(
    IPriceListRepository repository,
    IPriceListPeriodRepository periods,
    ICurrentUser currentUser)
    : IQueryHandler<ListPriceLists, IReadOnlyList<PriceListDto>>
{
    public async Task<Result<IReadOnlyList<PriceListDto>>> Handle(ListPriceLists query, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var lists = await repository.ListAsync(cancellationToken);
        var allPeriods = await periods.ListAsync(cancellationToken);

        IReadOnlyList<PriceListDto> result = lists
            .OrderBy(list => list.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(list => list.Id.Value)
            .Select(list => list.ToDto(allPeriods))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Preisliste mit ihren Perioden.</summary>
public sealed record GetPriceList(Guid Id) : IQuery<PriceListDto>;

public sealed class GetPriceListHandler(
    IPriceListRepository repository,
    IPriceListPeriodRepository periods,
    ICurrentUser currentUser)
    : IQueryHandler<GetPriceList, PriceListDto>
{
    public async Task<Result<PriceListDto>> Handle(GetPriceList query, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var list = await repository.GetByIdAsync(PriceListId.From(query.Id), cancellationToken);
        if (list is null)
        {
            return Result.Fail<PriceListDto>(ItemPriceSupport.PriceListNotFound(query.Id));
        }

        var ownPeriods = await periods.ListByPriceListAsync(list.Id, cancellationToken);
        return Result.Ok(list.ToDto(ownPeriods));
    }
}

/// <summary>
/// Die Preise einer Periode, seitenweise, sortiert nach Bezeichnung und Nummer des Artikels
/// (Altsystem: <c>usp_ITEM_GetItemPriceDetail</c>, das alle Preise aller Listen auf einmal lädt).
/// </summary>
/// <param name="PeriodId">Die Periode.</param>
/// <param name="Search">Suchtext: Teil der Bezeichnung oder der Nummer des Artikels.</param>
/// <param name="Page">Seite, ab 1.</param>
/// <param name="PageSize">Zeilen je Seite; höchstens <see cref="PagedQuery.MaxPageSize"/>.</param>
public sealed record ListItemPrices(
    Guid PeriodId,
    string? Search = null,
    int Page = 1,
    int PageSize = PagedQuery.DefaultPageSize) : IQuery<PagedResult<ItemPriceDto>>;

public sealed class ListItemPricesHandler(
    IItemPriceRepository repository,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<ListItemPrices, PagedResult<ItemPriceDto>>
{
    public async Task<Result<PagedResult<ItemPriceDto>>> Handle(ListItemPrices query, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var (page, pageSize) = ItemPriceSupport.Paging(query.Page, query.PageSize);

        var found = await repository.SearchAsync(
            new ItemPriceSearchCriteria(
                PriceListPeriodId.From(query.PeriodId),
                query.Search,
                Skip: (page - 1) * pageSize,
                Take: pageSize),
            cancellationToken);

        var groupsById = (await groups.ListAsync(cancellationToken)).ToDictionary(group => group.Id);

        IReadOnlyList<ItemPriceDto> rows = found.Items.Select(listing => listing.ToDto(groupsById)).ToList();
        return Result.Ok(PagedResult<ItemPriceDto>.Create(rows, page, pageSize, found.TotalCount));
    }
}

/// <summary>Ein Preis mit den Angaben seines Artikels.</summary>
public sealed record GetItemPrice(Guid Id) : IQuery<ItemPriceDto>;

public sealed class GetItemPriceHandler(
    IItemPriceRepository repository,
    IItemRepository items,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<GetItemPrice, ItemPriceDto>
{
    public async Task<Result<ItemPriceDto>> Handle(GetItemPrice query, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var price = await repository.GetByIdAsync(ItemPriceId.From(query.Id), cancellationToken);
        if (price is null)
        {
            return Result.Fail<ItemPriceDto>(ItemPriceSupport.PriceNotFound(query.Id));
        }

        // Der Artikel kann inzwischen gelöscht sein; der Preis bleibt dann ohne Artikelangaben lesbar.
        var item = await items.GetByIdAsync(price.ItemId, cancellationToken);

        var groupsById = new Dictionary<ItemGroupId, ItemGroup>();
        if (item?.GroupId is { } groupId && await groups.GetByIdAsync(groupId, cancellationToken) is { } group)
        {
            groupsById[groupId] = group;
        }

        var listing = new ItemPriceListing(
            price,
            item?.Number ?? string.Empty,
            item?.Name ?? string.Empty,
            item?.GroupId,
            item?.IsActive ?? false);

        return Result.Ok(listing.ToDto(groupsById));
    }
}

// ---------------------------------------------------------------------------
// Abfragen für andere Masken (verlangen nur eine Anmeldung)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Preislisten für die Auswahl in Offerte, Auftrag, Kunde, Bereich und Firma, sortiert nach
/// Bezeichnung (Altsystem: <c>usp_ITEM_GetItemPrice</c> ohne <c>@IsProc</c>, also nur die Listen
/// selbst, nicht ihre Perioden).
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Artikelpreise».
/// </remarks>
/// <param name="DepartmentId">
/// Nur Listen ohne Bereich und Listen dieses Bereichs (Altsystem: Filter der Auswahl in Offerte
/// und Auftrag, <c>[intCompDepID] = 0 OR [intCompDepID] = ?</c>). Ohne Angabe alle Listen.
/// </param>
public sealed record ListPriceListOptions(Guid? DepartmentId = null) : IQuery<IReadOnlyList<PriceListOptionDto>>;

public sealed class ListPriceListOptionsHandler(
    IPriceListRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListPriceListOptions, IReadOnlyList<PriceListOptionDto>>
{
    public async Task<Result<IReadOnlyList<PriceListOptionDto>>> Handle(ListPriceListOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<PriceListOptionDto>>(new UnauthorizedError());
        }

        var lists = await repository.ListAsync(cancellationToken);

        IReadOnlyList<PriceListOptionDto> result = lists
            .Where(list => query.DepartmentId is null || list.DepartmentId is null || list.DepartmentId == query.DepartmentId)
            .OrderBy(list => list.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(list => list.Id.Value)
            .Select(list => list.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Preisabfrage: der Preis eines Artikels an einem Stichtag in einer Preisliste, bei einer Menge
/// und in einer Währung (Altsystem: <c>udf_ITEM_GetItemPrice</c>, aufgerufen von
/// <c>usp_ITEM_GetItemList</c> für Offerte, Auftrag und Rechnung). Die Regeln stehen bei
/// <see cref="PriceFinder"/>.
/// </summary>
/// <remarks>
/// <para>Die Abfrage setzt nur eine Anmeldung voraus: Wer einen Beleg erfasst, braucht Preise,
/// ohne Preislisten verwalten zu dürfen.</para>
/// <para>
/// Der Aufrufer bestimmt die Preisliste wie das Altsystem: die Preisliste des Belegs, sonst jene
/// des Kunden (<c>usp_ITEM_GetItemList.sql:51-58</c>); als Standardpreisliste jene der Firma
/// (<c>udf_ITEM_GetItemPrice.sql:37</c>). Bereich und Firma tragen ihre Preisliste noch als
/// Schlüssel des Altsystems; deshalb nimmt die Abfrage beide Formen an. Den Kurs liefert die
/// Maske «Währung» (Kursperiode am Stichtag).
/// </para>
/// </remarks>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Date">Stichtag.</param>
/// <param name="Quantity">Menge; bestimmt nur den Zeilenbetrag.</param>
/// <param name="PriceListId">Preisliste des Belegs.</param>
/// <param name="PriceListLegacyId">Preisliste des Belegs als Schlüssel des Altsystems; gilt, wenn <paramref name="PriceListId"/> fehlt.</param>
/// <param name="FallbackPriceListId">Standardpreisliste.</param>
/// <param name="FallbackPriceListLegacyId">Standardpreisliste als Schlüssel des Altsystems; gilt, wenn <paramref name="FallbackPriceListId"/> fehlt.</param>
/// <param name="FallbackDate">Stichtag für die Standardpreisliste; ohne Angabe <paramref name="Date"/>.</param>
/// <param name="ExchangeRate">Kurs der Währung des Belegs (Wert einer Einheit in Hauswährung); ohne Angabe 1.</param>
public sealed record FindItemPrice(
    Guid ItemId,
    DateOnly Date,
    decimal Quantity = 1m,
    Guid? PriceListId = null,
    int? PriceListLegacyId = null,
    Guid? FallbackPriceListId = null,
    int? FallbackPriceListLegacyId = null,
    DateOnly? FallbackDate = null,
    decimal? ExchangeRate = null) : IQuery<PriceQuoteDto>;

public sealed class FindItemPriceHandler(
    IItemRepository items,
    IPriceListRepository lists,
    IPriceListPeriodRepository periods,
    IItemPriceRepository prices,
    ICurrentUser currentUser)
    : IQueryHandler<FindItemPrice, PriceQuoteDto>
{
    /// <summary>Name der Regel, wenn der Stichtag fehlt.</summary>
    public const string DateRequiredRule = "item.price.date_required";

    public async Task<Result<PriceQuoteDto>> Handle(FindItemPrice query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<PriceQuoteDto>(new UnauthorizedError());
        }

        if (query.Date == default)
        {
            return Result.Fail<PriceQuoteDto>(ItemPriceSupport.Rule(DateRequiredRule, "Der Stichtag ist erforderlich."));
        }

        var item = await items.GetByIdAsync(ItemId.From(query.ItemId), cancellationToken);
        if (item is null)
        {
            return Result.Fail<PriceQuoteDto>(new NotFoundError("Artikel", query.ItemId));
        }

        var (list, listMissing) = await ResolveAsync(query.PriceListId, query.PriceListLegacyId, cancellationToken);
        if (listMissing)
        {
            return Result.Fail<PriceQuoteDto>(ItemPriceSupport.Rule(
                ItemPriceSupport.PriceListNotFoundRule, "Die Preisliste ist nicht (mehr) vorhanden."));
        }

        var (fallback, fallbackMissing) = await ResolveAsync(query.FallbackPriceListId, query.FallbackPriceListLegacyId, cancellationToken);
        if (fallbackMissing)
        {
            return Result.Fail<PriceQuoteDto>(ItemPriceSupport.Rule(
                ItemPriceSupport.PriceListNotFoundRule, "Die Standardpreisliste ist nicht (mehr) vorhanden."));
        }

        // Nur Preise in nicht gelöschten Perioden zählen; das Repository liefert keine gelöschten.
        var periodsById = (await periods.ListAsync(cancellationToken)).ToDictionary(period => period.Id);
        var candidates = new List<PriceCandidate>();
        foreach (var price in await prices.ListByItemAsync(item.Id, cancellationToken))
        {
            if (periodsById.TryGetValue(price.PeriodId, out var period))
            {
                candidates.Add(new PriceCandidate(period.PriceListId, period.Id, period.ValidFrom, period.ValidTo, price.Price));
            }
        }

        PriceQuote quote;
        try
        {
            quote = PriceFinder.Find(
                new PriceRequest
                {
                    Date = query.Date,
                    PriceListId = list?.Id,
                    FallbackPriceListId = fallback?.Id,
                    FallbackDate = query.FallbackDate,
                    Quantity = query.Quantity,
                    ExchangeRate = query.ExchangeRate,
                },
                candidates);
        }
        catch (DomainException exception)
        {
            return Result.Fail<PriceQuoteDto>(BusinessRuleError.FromException(exception));
        }

        var sourceList = quote.Source switch
        {
            PriceSource.PriceList => list,
            PriceSource.FallbackPriceList => fallback,
            _ => null,
        };

        return Result.Ok(new PriceQuoteDto(
            item.Id.Value,
            query.Date,
            quote.HasPrice,
            quote.Source.ToText(),
            quote.PriceListId?.Value,
            sourceList?.Name ?? string.Empty,
            quote.PeriodId?.Value,
            quote.ValidFrom,
            quote.ValidTo,
            quote.UnitPrice,
            quote.UnitPriceForeign,
            quote.ExchangeRate,
            quote.Quantity,
            quote.Amount,
            quote.AmountForeign,
            item.IsFlatPrice,
            item.IsOverwritable,
            item.IsDiscountAllowed));
    }

    /// <summary>
    /// Die Preisliste zur Id oder zum Schlüssel des Altsystems. <c>Missing</c> ist gesetzt, wenn
    /// eine Liste verlangt, aber nicht gefunden wurde.
    /// </summary>
    private async Task<(PriceList? List, bool Missing)> ResolveAsync(Guid? id, int? legacyId, CancellationToken cancellationToken)
    {
        if (id is { } listId && listId != Guid.Empty)
        {
            var list = await lists.GetByIdAsync(PriceListId.From(listId), cancellationToken);
            return (list, list is null);
        }

        if (legacyId is > 0)
        {
            var list = await lists.FindByLegacyIdAsync(legacyId.Value, cancellationToken);
            return (list, list is null);
        }

        return (null, false);
    }
}
