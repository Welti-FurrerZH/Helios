using FluentResults;
using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Application.Templates;

// Abfragen der Maske «Druckvorlage». Andere Masken lesen die Vorlagen über die Abfragen in
// TemplateOptionQueries.cs; diese hier verlangen das Recht auf die Maske.

/// <summary>
/// Alle Druckvorlagen des Mandanten, sortiert nach Bezeichnung (Altsystem:
/// <c>usp_COMM_GetTemplate</c> ohne Filter). Wie dort erscheinen die Vorlagen aller Bereiche;
/// die Maske filtert die Liste nach dem Bereich.
/// </summary>
public sealed record ListTemplates : IQuery<IReadOnlyList<TemplateDto>>;

public sealed class ListTemplatesHandler(
    ITemplateRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListTemplates, IReadOnlyList<TemplateDto>>
{
    public async Task<Result<IReadOnlyList<TemplateDto>>> Handle(ListTemplates query, CancellationToken cancellationToken)
    {
        var permission = TemplateSupport.EnsurePermission(currentUser, TemplatePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var templates = await repository.ListAsync(cancellationToken);

        IReadOnlyList<TemplateDto> result = TemplateMapping.Sorted(templates)
            .Select(template => template.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Druckvorlage.</summary>
public sealed record GetTemplate(Guid Id) : IQuery<TemplateDto>;

public sealed class GetTemplateHandler(
    ITemplateRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetTemplate, TemplateDto>
{
    public async Task<Result<TemplateDto>> Handle(GetTemplate query, CancellationToken cancellationToken)
    {
        var permission = TemplateSupport.EnsurePermission(currentUser, TemplatePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var template = await repository.GetByIdAsync(TemplateId.From(query.Id), cancellationToken);
        return template is null
            ? Result.Fail<TemplateDto>(TemplateSupport.TemplateNotFound(query.Id))
            : Result.Ok(template.ToDto());
    }
}
