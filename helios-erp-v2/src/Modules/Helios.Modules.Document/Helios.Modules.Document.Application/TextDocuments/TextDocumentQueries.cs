using FluentResults;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Application.TextDocuments;

// Abfragen der Maske «Dokumente». Andere Masken lesen die Dokumente über die Abfragen in
// TextDocumentOptionQueries.cs; diese hier verlangen das Recht auf die Maske.

/// <summary>
/// Alle Gruppen des Mandanten mit ihren Dokumenten, sortiert nach der Sortierung
/// (Altsystem: <c>usp_SYST_InitGetTextDocument</c>).
/// </summary>
/// <remarks>
/// Das Altsystem zeigt beim Öffnen nur die Gruppen des Bereichs, in dem der Benutzer
/// angemeldet ist, und wechselt den Bereich über die Aktion «Request». Hier erscheinen die
/// Gruppen aller Bereiche; die Maske zeigt den Bereich in der Liste.
/// </remarks>
public sealed record ListTextDocumentGroups : IQuery<IReadOnlyList<TextDocumentGroupDto>>;

public sealed class ListTextDocumentGroupsHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListTextDocumentGroups, IReadOnlyList<TextDocumentGroupDto>>
{
    public async Task<Result<IReadOnlyList<TextDocumentGroupDto>>> Handle(ListTextDocumentGroups query, CancellationToken cancellationToken)
    {
        var permission = TextDocumentSupport.EnsurePermission(currentUser, TextDocumentPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var groups = await repository.ListAsync(cancellationToken);

        IReadOnlyList<TextDocumentGroupDto> result = TextDocumentMapping.Sorted(groups)
            .Select(group => group.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Gruppe mit ihren Dokumenten.</summary>
public sealed record GetTextDocumentGroup(Guid Id) : IQuery<TextDocumentGroupDto>;

public sealed class GetTextDocumentGroupHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetTextDocumentGroup, TextDocumentGroupDto>
{
    public async Task<Result<TextDocumentGroupDto>> Handle(GetTextDocumentGroup query, CancellationToken cancellationToken)
    {
        var permission = TextDocumentSupport.EnsurePermission(currentUser, TextDocumentPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextDocumentGroupId.From(query.Id), cancellationToken);
        return group is null
            ? Result.Fail<TextDocumentGroupDto>(TextDocumentSupport.GroupNotFound(query.Id))
            : Result.Ok(group.ToDto());
    }
}
