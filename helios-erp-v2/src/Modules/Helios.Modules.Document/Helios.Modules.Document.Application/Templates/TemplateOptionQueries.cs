using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Application.Templates;

// Lesezugriff für andere Masken (Offerte, Auftrag, Rechnung: «Vorlage wählen» und Druck):
//
//   var options = await sender.Send(new ListTemplateOptions("quotation", departmentId), cancellationToken);
//   var content = await sender.Send(new GetTemplateContent(templateId, "fr"), cancellationToken);
//
// Der Inhalt führt jeden der vier Texte zweimal: formatiert (Body, Advertisement, Footer,
// Closing; siehe docs/druck/formatierte-texte.md) und als reinen Text mit \n als Zeilenumbruch
// (BodyPlain, AdvertisementPlain, FooterPlain, ClosingPlain) für Ziele, die reiner Text sind.
//
// Im Altsystem liest der Druck der Offerte die Vorlagen über usp_COMM_GetTemplate (Auswahl)
// und usp_COMM_LL_GetTemplate (Inhalt), unabhängig vom Recht auf die Maske «Druckvorlage».
// Die Abfragen hier verlangen deshalb nur eine Anmeldung.

/// <summary>
/// Die Druckvorlagen des Mandanten für die Auswahl, ohne ihre Texte, sortiert nach Bezeichnung.
/// </summary>
/// <param name="Usage">
/// Dokument, das eine Vorlage wählt (<c>quotation</c>, <c>order</c>, <c>invoice</c>): Es
/// erscheinen die Vorlagen dieser Verwendung und die Vorlagen für alle Dokumente
/// (<c>general</c>). Ohne Angabe erscheinen alle Vorlagen.
/// </param>
/// <param name="DepartmentId">
/// Bereich des Dokuments: Es erscheinen die Vorlagen dieses Bereichs und die Vorlagen ohne
/// Bereich. Ohne Angabe erscheinen die Vorlagen aller Bereiche.
/// </param>
public sealed record ListTemplateOptions(string? Usage = null, Guid? DepartmentId = null)
    : IQuery<IReadOnlyList<TemplateOptionDto>>;

public sealed class ListTemplateOptionsValidator : AbstractValidator<ListTemplateOptions>
{
    public ListTemplateOptionsValidator()
    {
        RuleFor(query => query.Usage)
            .Must(usage => string.IsNullOrWhiteSpace(usage) || TemplateUsageCodes.TryParse(usage, out _))
            .WithMessage(TemplateRules.UsageMessage);
    }
}

public sealed class ListTemplateOptionsHandler(
    ITemplateRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListTemplateOptions, IReadOnlyList<TemplateOptionDto>>
{
    public async Task<Result<IReadOnlyList<TemplateOptionDto>>> Handle(ListTemplateOptions query, CancellationToken cancellationToken)
    {
        var signedIn = TemplateSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        IEnumerable<Template> wanted = await repository.ListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(query.Usage))
        {
            // Eine unbekannte Verwendung lehnt die Validierung ab; ohne sie passt hier keine Vorlage.
            if (!TemplateUsageCodes.TryParse(query.Usage, out var usage))
            {
                return Result.Fail<IReadOnlyList<TemplateOptionDto>>(TemplateSupport.UsageInvalid());
            }

            wanted = wanted.Where(template => template.Usage == usage || template.Usage == TemplateUsage.General);
        }

        if (query.DepartmentId is { } departmentId && departmentId != Guid.Empty)
        {
            wanted = wanted.Where(template => template.DepartmentId is null || template.DepartmentId == departmentId);
        }

        IReadOnlyList<TemplateOptionDto> result = TemplateMapping.Sorted(wanted)
            .Select(template => template.ToOptionDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Der Inhalt einer Druckvorlage für den Druck eines Dokuments: Angaben und Texte in einer
/// Sprache (Altsystem: <c>usp_COMM_LL_GetTemplate</c>). Vertragstext, Mailtext und die Texte des
/// Bereichs liest der Aufrufer über die Ids aus den Masken, zu denen sie gehören.
/// </summary>
/// <param name="Id">Die Druckvorlage.</param>
/// <param name="Language">
/// Sprache der Texte (de, fr, it, en); ohne Angabe Deutsch. Ist ein Text in der Sprache nicht
/// erfasst (er enthält kein sichtbares Zeichen), gilt für ihn der deutsche.
/// </param>
public sealed record GetTemplateContent(Guid Id, string? Language = null) : IQuery<TemplateContentDto>;

public sealed class GetTemplateContentValidator : AbstractValidator<GetTemplateContent>
{
    public GetTemplateContentValidator()
    {
        RuleFor(query => query.Id).NotEmpty();
        RuleFor(query => query.Language)
            .Must(language => string.IsNullOrWhiteSpace(language) || LanguageCode.IsSupported(language))
            .WithMessage(TemplateRules.LanguageMessage);
    }
}

public sealed class GetTemplateContentHandler(
    ITemplateRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetTemplateContent, TemplateContentDto>
{
    public async Task<Result<TemplateContentDto>> Handle(GetTemplateContent query, CancellationToken cancellationToken)
    {
        var signedIn = TemplateSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Eine unbekannte Sprache lehnt die Validierung ab; ohne sie gilt hier Deutsch.
        var language = LanguageCode.TryParse(query.Language, out var parsed) ? parsed : LanguageCode.Default;

        var template = await repository.GetByIdAsync(TemplateId.From(query.Id), cancellationToken);
        return template is null
            ? Result.Fail<TemplateContentDto>(TemplateSupport.TemplateNotFound(query.Id))
            : Result.Ok(template.ToContentDto(language));
    }
}
