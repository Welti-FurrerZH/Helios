using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

// ---------------------------------------------------------------------------
// Druck der Offerte: Vorlagen zur Auswahl, PDF-Vorschau (Stufe 2 mit Briefkopf und Vertrag),
// Katalog der Marken
// (Entwurf «Offerte» 5.7 und 8.4)
// ---------------------------------------------------------------------------

/// <summary>Druckvorlage zur Auswahl beim Druck einer Offerte.</summary>
/// <param name="Usage"><c>quotation</c> (Offerte) oder <c>general</c> (alle Dokumente).</param>
/// <param name="IsDepartmentTemplate">Die Vorlage gehört zum Bereich der Offerte (sonst gilt sie für alle Bereiche).</param>
/// <param name="HasContract">Die Vorlage nennt einen Vertrag; er wird als zweites PDF gedruckt (<c>GetOfferContractPdf</c>).</param>
public sealed record OfferPrintTemplateDto(Guid Id, string Name, string Usage, bool IsDepartmentTemplate, bool HasContract);

/// <summary>Die Vorlagen für den Druck einer Offerte.</summary>
/// <param name="IsAvailable">Das Modul Dokumente ist angeschlossen; sonst ist die Liste leer und der Druck nicht möglich.</param>
/// <param name="Templates">Die Vorlagen nach Bezeichnung.</param>
public sealed record OfferPrintTemplatesDto(bool IsAvailable, IReadOnlyList<OfferPrintTemplateDto> Templates);

/// <summary>Eine Marke des Offertdrucks für die Anzeige (Maske «Druckvorlage»).</summary>
/// <param name="Kind"><c>value</c>, <c>text</c> oder <c>block</c>.</param>
public sealed record OfferPlaceholderDto(string Name, string Description, string Kind, string Group);

/// <summary>
/// Die Druckvorlagen, mit denen sich die Offerte drucken lässt: Verwendung «Offerte» oder «alle
/// Dokumente», des Bereichs der Offerte oder ohne Bereich (Register A-040; Original
/// <c>usp_COMM_GetTemplate</c>, <c>BL:660-680</c>). Verlangt das Leserecht der Offerte.
/// </summary>
public sealed record ListOfferPrintTemplates(Guid OfferId) : IQuery<OfferPrintTemplatesDto>;

public sealed class ListOfferPrintTemplatesValidator : AbstractValidator<ListOfferPrintTemplates>
{
    public ListOfferPrintTemplatesValidator()
    {
        RuleFor(query => query.OfferId).NotEmpty();
    }
}

public sealed class ListOfferPrintTemplatesHandler(
    IOfferRepository offers,
    IOfferTemplateSource templates,
    ICurrentUser currentUser)
    : IQueryHandler<ListOfferPrintTemplates, OfferPrintTemplatesDto>
{
    public async Task<Result<OfferPrintTemplatesDto>> Handle(ListOfferPrintTemplates query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(OfferPermissions.View))
        {
            return Result.Fail<OfferPrintTemplatesDto>(ForbiddenError.MissingPermission(OfferPermissions.View));
        }

        var offer = await offers.GetByIdAsync(OfferId.From(query.OfferId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<OfferPrintTemplatesDto>(OfferPrintErrors.OfferNotFound(query.OfferId));
        }

        var found = await templates.ListAsync(offer.DepartmentId, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<OfferPrintTemplatesDto>(found.Errors);
        }

        IReadOnlyList<OfferPrintTemplateDto> items = found.Value
            .Select(template => new OfferPrintTemplateDto(template.Id, template.Name, template.Usage, template.DepartmentId is not null, template.HasContract))
            .ToList();
        return Result.Ok(new OfferPrintTemplatesDto(templates.IsAvailable, items));
    }
}

/// <summary>
/// Das PDF einer Offerte mit einer Druckvorlage, zur Vorschau im Browser. Nicht ersetzte Marken
/// und Hinweise trägt <see cref="OfferPdf"/> mit. Nebenwirkungen hat die Vorschau keine (kein
/// Journal, keine Ablage; Entwurf 5.7). Verlangt das Leserecht der Offerte.
/// </summary>
public sealed record GetOfferPdf(Guid OfferId, Guid TemplateId) : IQuery<OfferPdf>;

public sealed class GetOfferPdfValidator : AbstractValidator<GetOfferPdf>
{
    public GetOfferPdfValidator()
    {
        RuleFor(query => query.OfferId).NotEmpty();
        RuleFor(query => query.TemplateId).NotEmpty().WithMessage("Bitte eine Druckvorlage wählen.");
    }
}

public sealed class GetOfferPdfHandler(IOfferPdfBuilder builder, ICurrentUser currentUser) : IQueryHandler<GetOfferPdf, OfferPdf>
{
    public async Task<Result<OfferPdf>> Handle(GetOfferPdf query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(OfferPermissions.View))
        {
            return Result.Fail<OfferPdf>(ForbiddenError.MissingPermission(OfferPermissions.View));
        }

        return await builder.BuildAsync(OfferId.From(query.OfferId), query.TemplateId, cancellationToken);
    }
}

/// <summary>
/// Der Vertrag der Druckvorlage als zweites PDF zur Offerte, zur Vorschau im Browser (Original:
/// zweiter Druckauftrag «Offerte-Vertrag», <c>LLQ:127-138</c>). Nennt die Vorlage keinen Vertrag,
/// scheitert die Abfrage mit der Regel <see cref="OfferPrintErrors.NoContractRule"/>. Keine
/// Nebenwirkungen. Verlangt das Leserecht der Offerte.
/// </summary>
public sealed record GetOfferContractPdf(Guid OfferId, Guid TemplateId) : IQuery<OfferPdf>;

public sealed class GetOfferContractPdfValidator : AbstractValidator<GetOfferContractPdf>
{
    public GetOfferContractPdfValidator()
    {
        RuleFor(query => query.OfferId).NotEmpty();
        RuleFor(query => query.TemplateId).NotEmpty().WithMessage("Bitte eine Druckvorlage wählen.");
    }
}

public sealed class GetOfferContractPdfHandler(IOfferContractPdfBuilder builder, ICurrentUser currentUser)
    : IQueryHandler<GetOfferContractPdf, OfferPdf>
{
    public async Task<Result<OfferPdf>> Handle(GetOfferContractPdf query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(OfferPermissions.View))
        {
            return Result.Fail<OfferPdf>(ForbiddenError.MissingPermission(OfferPermissions.View));
        }

        var result = await builder.BuildContractAsync(OfferId.From(query.OfferId), query.TemplateId, cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<OfferPdf>(result.Errors);
        }

        return result.Value is { } pdf ? Result.Ok(pdf) : Result.Fail<OfferPdf>(OfferPrintErrors.NoContract());
    }
}

/// <summary>
/// Der Katalog der Marken, die der Offertdruck kennt (für die Maske «Druckvorlage»: Anzeige und
/// Warnung bei unbekannten Marken). Verlangt nur eine Anmeldung, wie die Auswahl der Vorlagen im
/// Modul Dokumente.
/// </summary>
public sealed record ListOfferPlaceholders : IQuery<IReadOnlyList<OfferPlaceholderDto>>;

public sealed class ListOfferPlaceholdersHandler(ICurrentUser currentUser)
    : IQueryHandler<ListOfferPlaceholders, IReadOnlyList<OfferPlaceholderDto>>
{
    public Task<Result<IReadOnlyList<OfferPlaceholderDto>>> Handle(ListOfferPlaceholders query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Task.FromResult(Result.Fail<IReadOnlyList<OfferPlaceholderDto>>(new UnauthorizedError()));
        }

        IReadOnlyList<OfferPlaceholderDto> result = OfferPlaceholderCatalog.All
            .Select(placeholder => new OfferPlaceholderDto(
                placeholder.Name,
                placeholder.Description,
                placeholder.Kind switch
                {
                    OfferPlaceholderKind.Text => "text",
                    OfferPlaceholderKind.Block => "block",
                    _ => "value",
                },
                placeholder.Group))
            .ToList();
        return Task.FromResult(Result.Ok(result));
    }
}
