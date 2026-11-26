using FluentResults;
using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Application.TextBlocks;

// Abfragen der Maske «Textblock». Andere Masken lesen die Textblöcke über die Abfrage in
// TextBlockOptionQueries.cs; diese hier verlangen das Recht auf die Maske.

/// <summary>
/// Alle Gruppen des Mandanten mit ihren Textblöcken, sortiert nach der Sortierung
/// (Altsystem: <c>usp_SYST_InitGetTextBlock</c>). Wie dort erscheinen die Gruppen aller Bereiche.
/// </summary>
public sealed record ListTextBlockGroups : IQuery<IReadOnlyList<TextBlockGroupDto>>;

public sealed class ListTextBlockGroupsHandler(
    ITextBlockGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListTextBlockGroups, IReadOnlyList<TextBlockGroupDto>>
{
    public async Task<Result<IReadOnlyList<TextBlockGroupDto>>> Handle(ListTextBlockGroups query, CancellationToken cancellationToken)
    {
        var permission = TextBlockSupport.EnsurePermission(currentUser, TextBlockPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var groups = await repository.ListAsync(cancellationToken);

        IReadOnlyList<TextBlockGroupDto> result = TextBlockMapping.Sorted(groups)
            .Select(group => group.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Gruppe mit ihren Textblöcken.</summary>
public sealed record GetTextBlockGroup(Guid Id) : IQuery<TextBlockGroupDto>;

public sealed class GetTextBlockGroupHandler(
    ITextBlockGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetTextBlockGroup, TextBlockGroupDto>
{
    public async Task<Result<TextBlockGroupDto>> Handle(GetTextBlockGroup query, CancellationToken cancellationToken)
    {
        var permission = TextBlockSupport.EnsurePermission(currentUser, TextBlockPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextBlockGroupId.From(query.Id), cancellationToken);
        return group is null
            ? Result.Fail<TextBlockGroupDto>(TextBlockSupport.GroupNotFound(query.Id))
            : Result.Ok(group.ToDto());
    }
}
