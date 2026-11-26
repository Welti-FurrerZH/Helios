using FluentResults;
using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Application.Groups;

// ---------------------------------------------------------------------------
// Abfragen der Maske «Artikelgruppe» (brauchen das Leserecht der Maske)
// ---------------------------------------------------------------------------

/// <summary>
/// Alle Artikelgruppen des Mandanten, sortiert nach Sortierung und Beschreibung
/// (Altsystem: <c>usp_ITEM_GetItemGroup</c>).
/// </summary>
public sealed record ListItemGroups : IQuery<IReadOnlyList<ItemGroupDto>>;

public sealed class ListItemGroupsHandler(
    IItemGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListItemGroups, IReadOnlyList<ItemGroupDto>>
{
    public async Task<Result<IReadOnlyList<ItemGroupDto>>> Handle(ListItemGroups query, CancellationToken cancellationToken)
    {
        var permission = ItemGroupSupport.EnsurePermission(currentUser, ItemGroupPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var groups = await repository.ListAsync(cancellationToken);

        IReadOnlyList<ItemGroupDto> result = groups.InListOrder().Select(group => group.ToDto()).ToList();
        return Result.Ok(result);
    }
}

/// <summary>Eine Artikelgruppe.</summary>
public sealed record GetItemGroup(Guid Id) : IQuery<ItemGroupDto>;

public sealed class GetItemGroupHandler(
    IItemGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetItemGroup, ItemGroupDto>
{
    public async Task<Result<ItemGroupDto>> Handle(GetItemGroup query, CancellationToken cancellationToken)
    {
        var permission = ItemGroupSupport.EnsurePermission(currentUser, ItemGroupPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(ItemGroupId.From(query.Id), cancellationToken);
        return group is null
            ? Result.Fail<ItemGroupDto>(ItemGroupSupport.GroupNotFound(query.Id))
            : Result.Ok(group.ToDto());
    }
}

// ---------------------------------------------------------------------------
// Artikelgruppen für andere Masken (Auswahllisten)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Artikelgruppen für die Auswahllisten anderer Masken (Altsystem: <c>usp_ITEM_GetItemGroup</c>
/// in den Contexts «Item», «ItemPrice» und «Warehouse»), sortiert nach Sortierung und Beschreibung.
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Artikelgruppe»:
/// wer Artikel bearbeitet, muss die Gruppen sehen, ohne sie verwalten zu dürfen.
/// </remarks>
/// <param name="TypeNumber">
/// Nur Gruppen dieses Typs (Nummer im Typ «Artikelgruppentyp», Gruppenschlüssel 1078); ohne
/// Angabe alle Gruppen.
/// </param>
public sealed record ListItemGroupOptions(int? TypeNumber = null) : IQuery<IReadOnlyList<ItemGroupOptionDto>>;

public sealed class ListItemGroupOptionsHandler(
    IItemGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListItemGroupOptions, IReadOnlyList<ItemGroupOptionDto>>
{
    public async Task<Result<IReadOnlyList<ItemGroupOptionDto>>> Handle(ListItemGroupOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<ItemGroupOptionDto>>(new UnauthorizedError());
        }

        var groups = await repository.ListAsync(cancellationToken);

        IReadOnlyList<ItemGroupOptionDto> result = groups
            .Where(group => query.TypeNumber is null || group.TypeNumber == query.TypeNumber)
            .InListOrder()
            .Select(group => group.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}
