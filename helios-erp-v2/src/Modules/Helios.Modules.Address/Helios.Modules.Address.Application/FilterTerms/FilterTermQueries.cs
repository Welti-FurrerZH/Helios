using FluentResults;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Application.FilterTerms;

// Abfragen der Maske «Adressen Filterbegriffe». Andere Masken lesen die Begriffe über die
// Abfrage in FilterTermOptionQueries.cs; diese hier verlangen das Recht auf die Maske.

/// <summary>
/// Alle Gruppen des Mandanten mit ihren Begriffen, sortiert nach der Nummer der Gruppe
/// (Altsystem: <c>usp_SYST_InitGetTextFilter</c>; die Maske zeigt die Nummer als «Sortierung»).
/// </summary>
public sealed record ListFilterTermGroups : IQuery<IReadOnlyList<FilterTermGroupDto>>;

public sealed class ListFilterTermGroupsHandler(
    IFilterTermGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListFilterTermGroups, IReadOnlyList<FilterTermGroupDto>>
{
    public async Task<Result<IReadOnlyList<FilterTermGroupDto>>> Handle(ListFilterTermGroups query, CancellationToken cancellationToken)
    {
        var permission = FilterTermSupport.EnsurePermission(currentUser, FilterTermPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var groups = await repository.ListAsync(cancellationToken);

        IReadOnlyList<FilterTermGroupDto> result = groups
            .OrderBy(group => group.Number)
            .Select(group => group.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Gruppe mit ihren Begriffen.</summary>
public sealed record GetFilterTermGroup(Guid Id) : IQuery<FilterTermGroupDto>;

public sealed class GetFilterTermGroupHandler(
    IFilterTermGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetFilterTermGroup, FilterTermGroupDto>
{
    public async Task<Result<FilterTermGroupDto>> Handle(GetFilterTermGroup query, CancellationToken cancellationToken)
    {
        var permission = FilterTermSupport.EnsurePermission(currentUser, FilterTermPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(FilterTermGroupId.From(query.Id), cancellationToken);
        return group is null
            ? Result.Fail<FilterTermGroupDto>(FilterTermSupport.GroupNotFound(query.Id))
            : Result.Ok(group.ToDto());
    }
}
