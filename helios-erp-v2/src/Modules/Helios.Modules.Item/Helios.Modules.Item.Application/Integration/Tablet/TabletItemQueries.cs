using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Application.Integration.Tablet;

// Zulieferungen des Moduls Artikel an die Schnittstelle zum Tablet «XOR Mobile» (Entwurf XOR 2.5,
// 6.2; Paket X2). Ohne Route, nur über ISender (Adapter im Host unter Integration/Tablet/):
//
//   var items = await sender.Send(new ListTabletItems(), cancellationToken);
//   var found = await sender.Send(new FindTabletItems(legacyIds, numbers), cancellationToken);
//   var byIds = await sender.Send(new ListTabletItemsByIds(itemIds), cancellationToken);   // höchstens 200
//
// Verlangt wird «tablet.transfer.send» (Benutzer) oder «tablet.transfer.run» (Dienste der
// Schnittstelle). Die Einheit kommt als Nummer des Typs 1072; den Text liest der Adapter über die
// Systemverwaltung (das Modul Artikel kennt die Texte der Typen nicht).

/// <summary>Rechte und Grenzen der Zulieferungen an die Schnittstelle zum Tablet.</summary>
public static class TabletItemAccess
{
    /// <summary>Recht «Senden» der Schnittstelle (im Modul Tablet mit demselben Text definiert).</summary>
    public const string SendPermission = "tablet.transfer.send";

    /// <summary>Recht der Hintergrunddienste der Schnittstelle.</summary>
    public const string RunPermission = "tablet.transfer.run";

    /// <summary>Art der Artikelgruppe «Verkauf».</summary>
    public const int SalesGroupType = 1;

    /// <summary>Art der Artikelgruppe «Miete».</summary>
    public const int RentGroupType = 3;

    /// <summary>Höchstens so viele Schlüssel bzw. Nummern je Suche (Vertrag K-6).</summary>
    public const int MaxKeys = ItemBatchLimits.MaxIds;

    /// <summary>Seitengrösse beim Lesen der Artikel (der Bestand ist klein).</summary>
    internal const int PageSize = 1000;

    /// <summary>Angemeldet und eines der beiden Rechte der Schnittstelle.</summary>
    public static Result Ensure(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail(new UnauthorizedError());
        }

        return currentUser.HasPermission(SendPermission) || currentUser.HasPermission(RunPermission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(SendPermission));
    }
}

/// <summary>Ein Artikel für die Artikelliste (<c>Artikelstamm</c>) und den Rückweg (XR-17, XR-28).</summary>
/// <param name="Id">Der Artikel.</param>
/// <param name="LegacyId">Alter Schlüssel (<c>intItemID</c>), Grundlage von <c>ExtKeyArtikel</c> (XR-15).</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Name">Bezeichnung auf Deutsch.</param>
/// <param name="UnitNumber">Mengeneinheit (Nummer im Typ 1072; 0 = keine).</param>
/// <param name="GroupTypeNumber">Art der Artikelgruppe (1 Verkauf, 3 Miete …); 0 ohne Gruppe.</param>
/// <param name="IsWarehouseRent">Die Gruppe ist eine Lagermiete.</param>
/// <param name="IsActive">Aktiv.</param>
/// <param name="Number1">1. Artikelnummer (Kurzbezeichnung im Bedarf «Fahrzeuge: …» des Auftragstexts).</param>
/// <param name="GroupName">Name der Artikelgruppe; leer ohne.</param>
/// <param name="EmployeeFunctionId">Funktion des Mitarbeiters, die der Artikel verrechnet (Bedarf «Mitarbeiter: …»).</param>
/// <param name="VehicleFunctionId">Fahrzeugtyp, den der Artikel verrechnet (Bedarf «Fahrzeuge: …»).</param>
public sealed record TabletItemDto(
    Guid Id,
    int? LegacyId,
    string Number,
    string Name,
    int UnitNumber,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    bool IsActive,
    string Number1 = "",
    string GroupName = "",
    Guid? EmployeeFunctionId = null,
    Guid? VehicleFunctionId = null);

/// <summary>
/// Die Artikel der Artikelliste (Entwurf XOR 2.5; Original <c>usp_ITEM_GetItemListWithoutWarehouse</c>):
/// aktiv, ohne 4. Artikelnummer (Hilfsartikel), Gruppe der Art Verkauf oder Miete, keine Lagermiete;
/// nach Bezeichnung, dann Nummer.
/// </summary>
public sealed record ListTabletItems : IQuery<IReadOnlyList<TabletItemDto>>;

public sealed class ListTabletItemsHandler(
    IItemRepository items,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<ListTabletItems, IReadOnlyList<TabletItemDto>>
{
    public async Task<Result<IReadOnlyList<TabletItemDto>>> Handle(ListTabletItems query, CancellationToken cancellationToken)
    {
        var access = TabletItemAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var groupsById = (await groups.ListAsync(cancellationToken)).ToDictionary(group => group.Id);
        var found = new List<ItemDefinition>();
        foreach (var groupType in new[] { TabletItemAccess.SalesGroupType, TabletItemAccess.RentGroupType })
        {
            // Gesucht und geblättert wird in der Datenbank (aktiv, Art der Gruppe, ohne Hilfsartikel).
            for (var skip = 0; ; skip += TabletItemAccess.PageSize)
            {
                var page = await items.SearchAsync(
                    new ItemSearchCriteria(null, true, null, null, groupType, ExcludeHelperItems: true, skip, TabletItemAccess.PageSize),
                    cancellationToken);
                found.AddRange(page.Items);
                if (page.Items.Count < TabletItemAccess.PageSize)
                {
                    break;
                }
            }
        }

        IReadOnlyList<TabletItemDto> result = found
            .Where(item => !item.IsDeleted && item.IsActive && string.IsNullOrWhiteSpace(item.Number4))
            .Select(item => TabletItemMapping.ToDto(item, groupsById))
            .Where(item => item.GroupTypeNumber is TabletItemAccess.SalesGroupType or TabletItemAccess.RentGroupType && !item.IsWarehouseRent)
            .DistinctBy(item => item.Id)
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Number, StringComparer.Ordinal)
            .ThenBy(item => item.Id)
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Die nicht gelöschten Artikel (auch nicht aktive) zu alten Schlüsseln und zu Artikelnummern
/// (Rückweg, XR-17, XR-28: zuerst der Schlüssel, sonst die Nummer). Eine Nummer kann mehrere Artikel
/// treffen; der Aufrufer verlangt genau einen. Reihenfolge: zuerst die Treffer der Schlüssel, dann
/// die der Nummern, jeder Artikel einmal.
/// </summary>
/// <param name="LegacyIds">Höchstens 200 alte Schlüssel (<c>intItemID</c>).</param>
/// <param name="Numbers">Höchstens 200 Artikelnummern (genauer Vergleich ohne Rand).</param>
public sealed record FindTabletItems(IReadOnlyList<int> LegacyIds, IReadOnlyList<string> Numbers) : IQuery<IReadOnlyList<TabletItemDto>>;

public sealed class FindTabletItemsValidator : AbstractValidator<FindTabletItems>
{
    public FindTabletItemsValidator()
    {
        RuleFor(query => query.LegacyIds)
            .Must(keys => keys is null || keys.Count <= TabletItemAccess.MaxKeys)
            .WithMessage(ItemBatchLimits.TooManyIdsMessage);
        RuleFor(query => query.Numbers)
            .Must(numbers => numbers is null || numbers.Count <= TabletItemAccess.MaxKeys)
            .WithMessage(ItemBatchLimits.TooManyIdsMessage);
    }
}

public sealed class FindTabletItemsHandler(
    IItemRepository items,
    IItemBatchReader reader,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<FindTabletItems, IReadOnlyList<TabletItemDto>>
{
    public async Task<Result<IReadOnlyList<TabletItemDto>>> Handle(FindTabletItems query, CancellationToken cancellationToken)
    {
        var access = TabletItemAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var legacyIds = (query.LegacyIds ?? []).Where(key => key > 0).ToHashSet();
        var numbers = (query.Numbers ?? [])
            .Where(number => !string.IsNullOrWhiteSpace(number))
            .Select(number => number.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (legacyIds.Count == 0 && numbers.Count == 0)
        {
            return Result.Ok<IReadOnlyList<TabletItemDto>>([]);
        }

        var found = new List<ItemDefinition>();
        if (legacyIds.Count > 0)
        {
            // Es gibt keine gebündelte Lesemethode nach altem Schlüssel; der Bestand ist klein (einige
            // Tausend Artikel) und wird seitenweise gelesen, bis alle Schlüssel gefunden sind.
            var missing = new HashSet<int>(legacyIds);
            for (var skip = 0; missing.Count > 0; skip += TabletItemAccess.PageSize)
            {
                var page = await items.SearchAsync(
                    new ItemSearchCriteria(null, null, null, null, null, ExcludeHelperItems: false, skip, TabletItemAccess.PageSize),
                    cancellationToken);
                foreach (var item in page.Items.Where(item => item.LegacyId is { } key && legacyIds.Contains(key)))
                {
                    found.Add(item);
                    missing.Remove(item.LegacyId!.Value);
                }

                if (page.Items.Count < TabletItemAccess.PageSize)
                {
                    break;
                }
            }
        }

        if (numbers.Count > 0)
        {
            found.AddRange(await reader.ListByNumbersAsync(numbers, cancellationToken));
        }

        var groupsById = (await groups.ListAsync(cancellationToken)).ToDictionary(group => group.Id);
        IReadOnlyList<TabletItemDto> result = found
            .Where(item => !item.IsDeleted)
            .DistinctBy(item => item.Id)
            .Select(item => TabletItemMapping.ToDto(item, groupsById))
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Die nicht gelöschten Artikel mit diesen Ids (auch nicht aktive) für die Positionen der Hindatei und
/// den Bedarf im Auftragstext (Entwurf XOR 4.5); unbekannte fehlen, die Reihenfolge folgt der Anfrage.
/// Ein Zugriff über den Primärschlüssel (<see cref="IItemBatchReader.ListByIdsAsync"/>).
/// </summary>
/// <param name="Ids">Höchstens 200 Ids.</param>
public sealed record ListTabletItemsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<TabletItemDto>>;

public sealed class ListTabletItemsByIdsValidator : AbstractValidator<ListTabletItemsByIds>
{
    public ListTabletItemsByIdsValidator()
    {
        RuleFor(query => query.Ids)
            .Must(ids => ids is null || ids.Count <= TabletItemAccess.MaxKeys)
            .WithMessage(ItemBatchLimits.TooManyIdsMessage);
    }
}

public sealed class ListTabletItemsByIdsHandler(
    IItemBatchReader reader,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<ListTabletItemsByIds, IReadOnlyList<TabletItemDto>>
{
    public async Task<Result<IReadOnlyList<TabletItemDto>>> Handle(ListTabletItemsByIds query, CancellationToken cancellationToken)
    {
        var access = TabletItemAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var wanted = (query.Ids ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<TabletItemDto>>([]);
        }

        var found = (await reader.ListByIdsAsync(wanted.Select(ItemId.From).ToList(), cancellationToken))
            .Where(item => !item.IsDeleted)
            .ToDictionary(item => item.Id.Value);
        var groupsById = (await groups.ListAsync(cancellationToken)).ToDictionary(group => group.Id);
        IReadOnlyList<TabletItemDto> result = wanted
            .Where(found.ContainsKey)
            .Select(id => TabletItemMapping.ToDto(found[id], groupsById))
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>Abbildung eines Artikels auf <see cref="TabletItemDto"/>.</summary>
internal static class TabletItemMapping
{
    public static TabletItemDto ToDto(ItemDefinition item, IReadOnlyDictionary<ItemGroupId, ItemGroup> groupsById)
    {
        var group = item.GroupId is { } groupId && groupsById.TryGetValue(groupId, out var found) ? found : null;
        return new TabletItemDto(
            item.Id.Value,
            item.LegacyId,
            item.Number,
            item.Name,
            item.UnitNumber,
            group?.TypeNumber ?? 0,
            group?.IsWarehouseRent ?? false,
            item.IsActive,
            item.Number1,
            group?.Name ?? string.Empty,
            item.EmployeeFunctionId,
            item.VehicleFunctionId);
    }
}
