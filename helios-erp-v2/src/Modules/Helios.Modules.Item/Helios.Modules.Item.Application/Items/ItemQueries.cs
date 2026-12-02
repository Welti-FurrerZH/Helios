using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Application.Items;

// ---------------------------------------------------------------------------
// Abfragen der Maske «Artikel» (brauchen das Leserecht der Maske)
// ---------------------------------------------------------------------------

/// <summary>
/// Artikel des Mandanten, seitenweise, sortiert nach Artikelnummer und Bezeichnung
/// (Altsystem: <c>usp_ITEM_GetItem</c>, das alle Artikel auf einmal lädt).
/// </summary>
/// <param name="Search">Suchtext: Teil der Bezeichnung (in einer der vier Sprachen) oder einer der Artikelnummern.</param>
/// <param name="IsActive">Nur aktive oder nur nicht aktive Artikel (Altsystem: Filter «nur aktive Artikel»).</param>
/// <param name="GroupId">Nur Artikel dieser Gruppe.</param>
/// <param name="CategoryId">Nur Artikel dieser Kategorie.</param>
/// <param name="Page">Seite, ab 1.</param>
/// <param name="PageSize">Zeilen je Seite; höchstens <see cref="PagedQuery.MaxPageSize"/>.</param>
public sealed record ListItems(
    string? Search = null,
    bool? IsActive = null,
    Guid? GroupId = null,
    Guid? CategoryId = null,
    int Page = 1,
    int PageSize = PagedQuery.DefaultPageSize) : IQuery<PagedResult<ItemDto>>;

public sealed class ListItemsHandler(
    IItemRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListItems, PagedResult<ItemDto>>
{
    public async Task<Result<PagedResult<ItemDto>>> Handle(ListItems query, CancellationToken cancellationToken)
    {
        var permission = ItemSupport.EnsurePermission(currentUser, ItemPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var (page, pageSize) = ItemSupport.Paging(query.Page, query.PageSize);

        var found = await repository.SearchAsync(
            new ItemSearchCriteria(
                query.Search,
                query.IsActive,
                query.GroupId is { } groupId ? ItemGroupId.From(groupId) : null,
                query.CategoryId is { } categoryId ? ItemCategoryId.From(categoryId) : null,
                GroupTypeNumber: null,
                ExcludeHelperItems: false,
                Skip: (page - 1) * pageSize,
                Take: pageSize),
            cancellationToken);

        IReadOnlyList<ItemDto> items = found.Items.Select(item => item.ToDto()).ToList();
        return Result.Ok(PagedResult<ItemDto>.Create(items, page, pageSize, found.TotalCount));
    }
}

/// <summary>Ein Artikel.</summary>
public sealed record GetItem(Guid Id) : IQuery<ItemDto>;

public sealed class GetItemHandler(
    IItemRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetItem, ItemDto>
{
    public async Task<Result<ItemDto>> Handle(GetItem query, CancellationToken cancellationToken)
    {
        var permission = ItemSupport.EnsurePermission(currentUser, ItemPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var item = await repository.GetByIdAsync(ItemId.From(query.Id), cancellationToken);
        return item is null
            ? Result.Fail<ItemDto>(ItemSupport.ItemNotFound(query.Id))
            : Result.Ok(item.ToDto());
    }
}

// ---------------------------------------------------------------------------
// Artikel für andere Masken (Suche und Auswahl)
// ---------------------------------------------------------------------------

/// <summary>
/// Sucht Artikel für die Auswahl in Offerte, Auftrag, Rechnung, Lager und Preisen, seitenweise,
/// sortiert nach Artikelnummer und Bezeichnung (Altsystem: <c>usp_ITEM_GetItemList</c>).
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Artikel»: wer
/// einen Beleg erfasst, muss Artikel wählen können, ohne sie verwalten zu dürfen. Preise liefert
/// sie nicht; sie gehören zur Maske «Artikelpreise».
/// </remarks>
/// <param name="Search">Suchtext: Teil der Bezeichnung oder einer der Artikelnummern.</param>
/// <param name="GroupTypeNumber">
/// Nur Artikel, deren Gruppe diesen Typ trägt (Nummer im Typ «Artikelgruppentyp», Gruppenschlüssel
/// 1078; Altsystem: Parameter <c>@intType</c>). Artikel ohne Gruppe gehören dann nicht dazu.
/// </param>
/// <param name="GroupId">Nur Artikel dieser Gruppe.</param>
/// <param name="IncludeInactive">Auch nicht aktive Artikel liefern (Vorgabe wie im Altsystem: nur aktive).</param>
/// <param name="IncludeHelperItems">
/// Auch Hilfsartikel liefern, also Artikel mit einer 4. Artikelnummer (Vorgabe wie im Altsystem: ohne).
/// </param>
/// <param name="Page">Seite, ab 1.</param>
/// <param name="PageSize">Zeilen je Seite; höchstens <see cref="PagedQuery.MaxPageSize"/>.</param>
/// <param name="Language">
/// Sprache von Bezeichnung und Beschreibung (de, fr, it, en); ohne Angabe Deutsch. Ist ein Text
/// in der Sprache nicht erfasst, gilt für dieses Feld der deutsche; <see cref="ItemOptionDto"/>
/// sagt dann, dass er nicht übersetzt ist. Gesucht wird immer in allen Sprachen, sortiert immer
/// nach Artikelnummer und deutscher Bezeichnung.
/// </param>
/// <param name="CategoryId">
/// Nur Artikel dieser Artikelkategorie (Filter «Artikelkategorie» des Lagers, Entwurf Lager VL-1;
/// Altsystem <c>XW:1275-1276</c>). Als letzter Parameter, damit vorhandene Aufrufe gültig bleiben;
/// eine leere Id gilt als «nicht angegeben».
/// </param>
public sealed record SearchItemOptions(
    string? Search = null,
    int? GroupTypeNumber = null,
    Guid? GroupId = null,
    bool IncludeInactive = false,
    bool IncludeHelperItems = false,
    int Page = 1,
    int PageSize = PagedQuery.DefaultPageSize,
    string? Language = null,
    Guid? CategoryId = null) : IQuery<PagedResult<ItemOptionDto>>;

public sealed class SearchItemOptionsValidator : AbstractValidator<SearchItemOptions>
{
    public SearchItemOptionsValidator()
    {
        RuleFor(query => query.Language).SupportedItemLanguage();
    }
}

public sealed class SearchItemOptionsHandler(
    IItemRepository repository,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<SearchItemOptions, PagedResult<ItemOptionDto>>
{
    public async Task<Result<PagedResult<ItemOptionDto>>> Handle(SearchItemOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<PagedResult<ItemOptionDto>>(new UnauthorizedError());
        }

        var (page, pageSize) = ItemSupport.Paging(query.Page, query.PageSize);

        var found = await repository.SearchAsync(
            new ItemSearchCriteria(
                query.Search,
                query.IncludeInactive ? null : true,
                query.GroupId is { } groupId ? ItemGroupId.From(groupId) : null,
                CategoryId: query.CategoryId is { } categoryId && categoryId != Guid.Empty ? ItemCategoryId.From(categoryId) : null,
                query.GroupTypeNumber,
                ExcludeHelperItems: !query.IncludeHelperItems,
                Skip: (page - 1) * pageSize,
                Take: pageSize),
            cancellationToken);

        var groupsById = (await groups.ListAsync(cancellationToken)).ToDictionary(group => group.Id);
        var language = ItemSupport.LanguageOrDefault(query.Language);

        IReadOnlyList<ItemOptionDto> items = found.Items.Select(item => item.ToOption(groupsById, language)).ToList();
        return Result.Ok(PagedResult<ItemOptionDto>.Create(items, page, pageSize, found.TotalCount));
    }
}

/// <summary>
/// Ein Artikel für eine andere Maske, z. B. um einen im Beleg gespeicherten Artikel zu
/// beschriften. Liefert auch nicht aktive Artikel und Hilfsartikel. Verlangt nur eine Anmeldung.
/// </summary>
/// <param name="Id">Id des Artikels.</param>
/// <param name="Language">
/// Sprache von Bezeichnung und Beschreibung (de, fr, it, en); ohne Angabe Deutsch. Ist ein Text
/// in der Sprache nicht erfasst, gilt für dieses Feld der deutsche.
/// </param>
public sealed record GetItemOption(Guid Id, string? Language = null) : IQuery<ItemOptionDto>;

public sealed class GetItemOptionValidator : AbstractValidator<GetItemOption>
{
    public GetItemOptionValidator()
    {
        RuleFor(query => query.Language).SupportedItemLanguage();
    }
}

public sealed class GetItemOptionHandler(
    IItemRepository repository,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<GetItemOption, ItemOptionDto>
{
    public async Task<Result<ItemOptionDto>> Handle(GetItemOption query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<ItemOptionDto>(new UnauthorizedError());
        }

        var item = await repository.GetByIdAsync(ItemId.From(query.Id), cancellationToken);
        if (item is null)
        {
            return Result.Fail<ItemOptionDto>(ItemSupport.ItemNotFound(query.Id));
        }

        var groupsById = new Dictionary<ItemGroupId, ItemGroup>();
        if (item.GroupId is { } groupId && await groups.GetByIdAsync(groupId, cancellationToken) is { } group)
        {
            groupsById[groupId] = group;
        }

        return Result.Ok(item.ToOption(groupsById, ItemSupport.LanguageOrDefault(query.Language)));
    }
}

/// <summary>
/// Die Artikelkategorien für die Auswahlliste der Maske «Artikel», sortiert nach Bezeichnung
/// (Altsystem: <c>usp_ITEM_GetItemCategory</c> im Context «Item»).
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Artikelkategorie».
/// Sie steht bei den Artikeln, weil die Maske «Artikelkategorie» selbst keine solche Abfrage hat.
/// </remarks>
public sealed record ListItemCategoryOptions : IQuery<IReadOnlyList<ItemCategoryOptionDto>>;

public sealed class ListItemCategoryOptionsHandler(
    IItemCategoryRepository categories,
    ICurrentUser currentUser)
    : IQueryHandler<ListItemCategoryOptions, IReadOnlyList<ItemCategoryOptionDto>>
{
    public async Task<Result<IReadOnlyList<ItemCategoryOptionDto>>> Handle(ListItemCategoryOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<ItemCategoryOptionDto>>(new UnauthorizedError());
        }

        var all = await categories.ListAsync(cancellationToken);

        IReadOnlyList<ItemCategoryOptionDto> result = all
            .OrderBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(category => category.Number, StringComparer.Ordinal)
            .ThenBy(category => category.Id.Value)
            .Select(category => new ItemCategoryOptionDto(category.Id.Value, category.Number, category.Name))
            .ToList();

        return Result.Ok(result);
    }
}
