using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Application.Templates;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Application.PrintLayouts;

// PDF-Vorschau der Masken «Drucklayout» und «Druckvorlage» über IPdfRenderer. Je Maske zwei Wege:
// der gespeicherte Stand (Get…Preview) und der Entwurf, wie er gerade im Formular steht
// (Preview…Draft), damit Ränder, Schrift und Texte vor dem Speichern beurteilt werden können. Ein
// Entwurf wird nur geprüft und dargestellt, nie gespeichert. Die Vorschau verlangt das Leserecht
// der jeweiligen Maske.

/// <summary>Meldung, wenn der Druck das Dokument nicht darstellen kann.</summary>
public static class PrintPreviewRules
{
    public const string PreviewFailedRule = "document.print_layout.preview_failed";

    /// <summary>Bezeichnung eines Entwurfs ohne Bezeichnung (Titel des PDF).</summary>
    public const string UnnamedDraft = "Entwurf";
}

/// <summary>Vorschau eines gespeicherten Drucklayouts (Musteradresse, Mustertext, Mustertabelle).</summary>
/// <param name="Id">Das Layout.</param>
/// <param name="Language">Sprache der Mustertexte (de, fr, it, en); ohne Angabe Deutsch.</param>
public sealed record GetPrintLayoutPreview(Guid Id, string? Language = null) : IQuery<PrintPreviewDto>;

public sealed class GetPrintLayoutPreviewValidator : AbstractValidator<GetPrintLayoutPreview>
{
    public GetPrintLayoutPreviewValidator()
    {
        RuleFor(query => query.Id).NotEmpty();
        RuleFor(query => query.Language).Must(PrintPreviewSupport.IsLanguage).WithMessage(PrintLayoutRules.LanguageMessage);
    }
}

public sealed class GetPrintLayoutPreviewHandler(
    IPrintLayoutRepository repository,
    IPdfRenderer renderer,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<GetPrintLayoutPreview, PrintPreviewDto>
{
    public async Task<Result<PrintPreviewDto>> Handle(GetPrintLayoutPreview query, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var layout = await repository.GetByIdAsync(PrintLayoutId.From(query.Id), cancellationToken);
        if (layout is null)
        {
            return Result.Fail<PrintPreviewDto>(PrintLayoutSupport.LayoutNotFound(query.Id));
        }

        var language = PrintPreviewSupport.LanguageOf(query.Language);
        var document = PrintPreviewComposer.ForLayout(
            layout.Name,
            PrintLayoutPrinting.ToEffective(layout, PrintLayoutSources.Template),
            language,
            clock.Today);
        return await PrintPreviewSupport.RenderAsync(renderer, document, layout.Name, cancellationToken);
    }
}

/// <summary>
/// Vorschau eines Drucklayouts, wie es gerade im Formular steht (nicht gespeichert). Das Logo stammt
/// aus dem gespeicherten Layout <c>Id</c>; ohne <c>Id</c> (neues Layout) ist keines dabei.
/// </summary>
public sealed record PreviewPrintLayoutDraft(
    Guid? Id,
    Guid? DepartmentId,
    string Name,
    bool IsDefault,
    string LogoPosition,
    decimal LogoWidthMm,
    string? SenderLine,
    string? HeaderText,
    string? FooterText,
    decimal MarginTopMm,
    decimal MarginRightMm,
    decimal MarginBottomMm,
    decimal MarginLeftMm,
    string AddressWindow,
    string FontName,
    decimal FontSizePt,
    bool ShowPageNumbers,
    string? Language = null) : IQuery<PrintPreviewDto>, IPrintLayoutFields;

public sealed class PreviewPrintLayoutDraftValidator : AbstractValidator<PreviewPrintLayoutDraft>
{
    public PreviewPrintLayoutDraftValidator()
    {
        RuleFor(query => query.Id).Must(id => id != Guid.Empty).WithMessage(PrintLayoutRules.ReferenceMessage);
        RuleFor(query => query.Language).Must(PrintPreviewSupport.IsLanguage).WithMessage(PrintLayoutRules.LanguageMessage);

        // Ein Entwurf darf noch ohne Bezeichnung sein.
        PrintLayoutValidation.Fields(this, requireName: false);
    }
}

public sealed class PreviewPrintLayoutDraftHandler(
    IPrintLayoutRepository repository,
    IPdfRenderer renderer,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<PreviewPrintLayoutDraft, PrintPreviewDto>
{
    public async Task<Result<PrintPreviewDto>> Handle(PreviewPrintLayoutDraft query, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var settings = PrintLayoutSupport.ToSettings(query);
        if (settings.IsFailed)
        {
            return Result.Fail<PrintPreviewDto>(settings.Errors);
        }

        PrintLayout? saved = null;
        if (query.Id is { } id)
        {
            saved = await repository.GetByIdAsync(PrintLayoutId.From(id), cancellationToken);
            if (saved is null)
            {
                return Result.Fail<PrintPreviewDto>(PrintLayoutSupport.LayoutNotFound(id));
            }
        }

        PrintLayout draft;
        try
        {
            // Nur für die Darstellung: Das Layout wird geprüft wie beim Speichern, aber nie abgelegt.
            var name = PrintLayout.NormalizeName(settings.Value.Name);
            draft = PrintLayout.Create(
                PrintLayoutId.New(),
                settings.Value with { Name = name.Length == 0 ? PrintPreviewRules.UnnamedDraft : name, IsDefault = false });
            if (saved?.Logo is { Length: > 0 } logo)
            {
                draft.ReplaceLogo(logo);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail<PrintPreviewDto>(BusinessRuleError.FromException(exception));
        }

        var language = PrintPreviewSupport.LanguageOf(query.Language);
        var document = PrintPreviewComposer.ForLayout(
            draft.Name,
            PrintLayoutPrinting.ToEffective(draft, PrintLayoutSources.Template),
            language,
            clock.Today);
        return await PrintPreviewSupport.RenderAsync(renderer, document, draft.Name, cancellationToken);
    }
}

/// <summary>
/// Vorschau einer gespeicherten Druckvorlage mit ihrem wirksamen Drucklayout: Briefkopf,
/// Musteradresse, Haupttext mit Musterwerten, Mustertabelle, Grussformel, Werbetext, Fusstext.
/// </summary>
/// <param name="Id">Die Druckvorlage.</param>
/// <param name="Language">Sprache der Texte (de, fr, it, en; ersatzweise Deutsch); ohne Angabe Deutsch.</param>
public sealed record GetTemplatePreview(Guid Id, string? Language = null) : IQuery<PrintPreviewDto>;

public sealed class GetTemplatePreviewValidator : AbstractValidator<GetTemplatePreview>
{
    public GetTemplatePreviewValidator()
    {
        RuleFor(query => query.Id).NotEmpty();
        RuleFor(query => query.Language).Must(PrintPreviewSupport.IsLanguage).WithMessage(PrintLayoutRules.LanguageMessage);
    }
}

public sealed class GetTemplatePreviewHandler(
    ITemplateRepository templates,
    IPrintLayoutRepository layouts,
    IPdfRenderer renderer,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<GetTemplatePreview, PrintPreviewDto>
{
    public async Task<Result<PrintPreviewDto>> Handle(GetTemplatePreview query, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, TemplatePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var template = await templates.GetByIdAsync(TemplateId.From(query.Id), cancellationToken);
        if (template is null)
        {
            return Result.Fail<PrintPreviewDto>(new NotFoundError("Druckvorlage", query.Id));
        }

        return await PrintPreviewSupport.RenderTemplateAsync(
            template, layouts, renderer, PrintPreviewSupport.LanguageOf(query.Language), clock.Today, cancellationToken);
    }
}

/// <summary>
/// Vorschau einer Druckvorlage, wie sie gerade im Formular steht (nicht gespeichert). Das Layout ist
/// das gewählte (<c>PrintLayoutId</c>), sonst die Vorgabe des Bereichs bzw. der Firma.
/// </summary>
public sealed record PreviewTemplateDraft(
    Guid? DepartmentId,
    string Name,
    string Usage,
    string? FileName,
    Guid? ContractId,
    Guid? ContractBlockId,
    Guid? MailTextId,
    Guid? MailTextBlockId,
    Guid? TextDocumentId,
    TemplateTextsDto? Body,
    TemplateTextsDto? Advertisement,
    TemplateTextsDto? Footer,
    TemplateTextsDto? Closing,
    Guid? PrintLayoutId,
    string? Language = null) : IQuery<PrintPreviewDto>, ITemplateFields;

public sealed class PreviewTemplateDraftValidator : AbstractValidator<PreviewTemplateDraft>
{
    public PreviewTemplateDraftValidator()
    {
        RuleFor(query => query.Usage)
            .Must(usage => TemplateUsageCodes.TryParse(usage, out _)).WithMessage(TemplateRules.UsageMessage);
        RuleFor(query => query.PrintLayoutId).Must(id => id != Guid.Empty).WithMessage(TemplateRules.ReferenceMessage);
        RuleFor(query => query.DepartmentId).Must(id => id != Guid.Empty).WithMessage(TemplateRules.ReferenceMessage);
        RuleFor(query => query.Language).Must(PrintPreviewSupport.IsLanguage).WithMessage(PrintLayoutRules.LanguageMessage);
    }
}

public sealed class PreviewTemplateDraftHandler(
    IPrintLayoutRepository layouts,
    IPdfRenderer renderer,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<PreviewTemplateDraft, PrintPreviewDto>
{
    public async Task<Result<PrintPreviewDto>> Handle(PreviewTemplateDraft query, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, TemplatePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var settings = TemplateSupport.ToSettings(query);
        if (settings is null)
        {
            return Result.Fail<PrintPreviewDto>(TemplateSupport.UsageInvalid());
        }

        Template draft;
        try
        {
            // Nur für die Darstellung: Die Vorlage wird geprüft wie beim Speichern, aber nie abgelegt.
            var name = Template.NormalizeName(settings.Name);
            draft = Template.Create(TemplateId.New(), settings with { Name = name.Length == 0 ? PrintPreviewRules.UnnamedDraft : name });
        }
        catch (DomainException exception)
        {
            return Result.Fail<PrintPreviewDto>(BusinessRuleError.FromException(exception));
        }

        return await PrintPreviewSupport.RenderTemplateAsync(
            draft, layouts, renderer, PrintPreviewSupport.LanguageOf(query.Language), clock.Today, cancellationToken);
    }
}

internal static class PrintPreviewSupport
{
    public static bool IsLanguage(string? language) => string.IsNullOrWhiteSpace(language) || LanguageCode.IsSupported(language);

    /// <summary>Eine unbekannte Sprache lehnt die Validierung ab; ohne sie gilt hier Deutsch.</summary>
    public static LanguageCode LanguageOf(string? language) =>
        LanguageCode.TryParse(language, out var parsed) ? parsed : LanguageCode.Default;

    public static async Task<Result<PrintPreviewDto>> RenderTemplateAsync(
        Template template,
        IPrintLayoutRepository layouts,
        IPdfRenderer renderer,
        LanguageCode language,
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var (layout, source) = await PrintLayoutResolution.ResolveAsync(layouts, template.PrintLayoutId, template.DepartmentId, cancellationToken);
        var document = PrintPreviewComposer.ForTemplate(template, PrintLayoutPrinting.ToEffective(layout, source), language, date);
        return await RenderAsync(renderer, document, template.Name, cancellationToken);
    }

    /// <summary>
    /// Erzeugt das PDF. Kann der Druck das Dokument nicht darstellen (ungültige Masse, beschädigtes
    /// Bild), kommt seine deutsche Meldung als Regelverstoss zurück.
    /// </summary>
    public static async Task<Result<PrintPreviewDto>> RenderAsync(
        IPdfRenderer renderer,
        PrintDocument document,
        string name,
        CancellationToken cancellationToken)
    {
        try
        {
            var pdf = await renderer.RenderAsync(document, cancellationToken);
            return Result.Ok(new PrintPreviewDto(pdf.Content, pdf.PageCount, PrintPreviewComposer.FileNameFor(name)));
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<PrintPreviewDto>(PrintLayoutSupport.Rule(PrintPreviewRules.PreviewFailedRule, exception.Message));
        }
    }
}
