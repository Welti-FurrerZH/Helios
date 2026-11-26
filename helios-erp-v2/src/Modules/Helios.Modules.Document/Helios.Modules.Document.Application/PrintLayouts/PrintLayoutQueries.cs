using FluentResults;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Application.PrintLayouts;

// Abfragen der Maske «Drucklayout». Andere Masken lesen die Layouts über die Abfragen in
// PrintLayoutOptionQueries.cs; diese hier verlangen das Recht auf die Maske.

/// <summary>Alle Drucklayouts des Mandanten, sortiert nach Bezeichnung (alle Bereiche; die Maske filtert).</summary>
public sealed record ListPrintLayouts : IQuery<IReadOnlyList<PrintLayoutDto>>;

public sealed class ListPrintLayoutsHandler(
    IPrintLayoutRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListPrintLayouts, IReadOnlyList<PrintLayoutDto>>
{
    public async Task<Result<IReadOnlyList<PrintLayoutDto>>> Handle(ListPrintLayouts query, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var layouts = await repository.ListAsync(cancellationToken);

        IReadOnlyList<PrintLayoutDto> result = PrintLayoutMapping.Sorted(layouts)
            .Select(layout => layout.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Drucklayout.</summary>
public sealed record GetPrintLayout(Guid Id) : IQuery<PrintLayoutDto>;

public sealed class GetPrintLayoutHandler(
    IPrintLayoutRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetPrintLayout, PrintLayoutDto>
{
    public async Task<Result<PrintLayoutDto>> Handle(GetPrintLayout query, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var layout = await repository.GetByIdAsync(PrintLayoutId.From(query.Id), cancellationToken);
        return layout is null
            ? Result.Fail<PrintLayoutDto>(PrintLayoutSupport.LayoutNotFound(query.Id))
            : Result.Ok(layout.ToDto());
    }
}

/// <summary>Das Logo eines Drucklayouts als Bilddatei (für die Anzeige in der Maske).</summary>
public sealed record GetPrintLayoutLogo(Guid Id) : IQuery<PrintLayoutLogoFileDto>;

public sealed class GetPrintLayoutLogoHandler(
    IPrintLayoutRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetPrintLayoutLogo, PrintLayoutLogoFileDto>
{
    public async Task<Result<PrintLayoutLogoFileDto>> Handle(GetPrintLayoutLogo query, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var layout = await repository.GetByIdAsync(PrintLayoutId.From(query.Id), cancellationToken);
        if (layout is null)
        {
            return Result.Fail<PrintLayoutLogoFileDto>(PrintLayoutSupport.LayoutNotFound(query.Id));
        }

        return layout.Logo is { Length: > 0 } logo
            ? Result.Ok(new PrintLayoutLogoFileDto(logo, layout.LogoContentType))
            : Result.Fail<PrintLayoutLogoFileDto>(new NotFoundError("Das Drucklayout hat kein Logo."));
    }
}
