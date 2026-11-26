using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Modules.Document.Domain.Templates;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Document.Application.Templates;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Vorlage danach neu (GetTemplate) und erhält die gültige Marke.
//
// Vertrag, Mailtext und Bereich gehören zu anderen Modulen und werden hier nur als Id geführt.
// Ob es sie gibt, prüft dieses Modul nicht; die Oberfläche bietet nur vorhandene an.
//
// Das Dokument (Maske «Dokumente») liegt im selben Modul: Verweist die Vorlage neu auf ein
// Dokument, muss es vorhanden sein. Ein unveränderter Verweis auf ein inzwischen gelöschtes
// Dokument bleibt stehen, damit die übrigen Angaben weiterhin gespeichert werden können.

// ---------------------------------------------------------------------------
// Druckvorlage anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

/// <summary>Legt eine Druckvorlage an.</summary>
/// <remarks>
/// <c>DepartmentId</c>: Bereich oder <c>null</c> für alle Bereiche. <c>Usage</c>: <c>general</c>,
/// <c>quotation</c>, <c>order</c> oder <c>invoice</c>. <c>FileName</c>: Dateiname der
/// Berichtsdatei ohne Pfad. Ein Textblock (Vertrag, Mailtext) setzt seine Gruppe voraus. Die
/// vier Texte sind formatierter Text (<c>docs/druck/formatierte-texte.md</c>); die Domäne prüft
/// jede Eingabe (fremdes HTML wird bereinigt, reiner Text wird zu einem Absatz). Ein fehlender
/// Text gilt als leer. <c>PrintLayoutId</c>: Drucklayout der Maske «Drucklayout»; leer = Vorgabe
/// des Bereichs bzw. der Firma. Ein neu gewähltes Layout muss vorhanden sein.
/// </remarks>
public sealed record CreateTemplate(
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
    Guid? PrintLayoutId = null) : ICommand<Guid>, ITemplateFields;

public sealed class CreateTemplateValidator : AbstractValidator<CreateTemplate>
{
    public CreateTemplateValidator()
    {
        TemplateValidation.Fields(this);
    }
}

/// <remarks>
/// <c>printLayouts</c> ist nachträglich und wahlweise angefügt, damit bestehende Aufrufer gültig
/// bleiben; ohne ihn lässt sich kein Drucklayout neu wählen.
/// </remarks>
public sealed class CreateTemplateHandler(
    ITemplateRepository repository,
    ITextDocumentGroupRepository textDocuments,
    ICurrentUser currentUser,
    IPrintLayoutRepository? printLayouts = null)
    : ICommandHandler<CreateTemplate, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTemplate command, CancellationToken cancellationToken)
    {
        var permission = TemplateSupport.EnsurePermission(currentUser, TemplatePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var settings = TemplateSupport.ToSettings(command);
        if (settings is null)
        {
            return Result.Fail<Guid>(TemplateSupport.UsageInvalid());
        }

        var duplicate = await TemplateSupport.FindNameConflictAsync(repository, settings, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        var missingDocument = await TemplateSupport.FindTextDocumentProblemAsync(
            textDocuments, settings.TextDocumentId, null, cancellationToken);
        if (missingDocument is not null)
        {
            return Result.Fail<Guid>(missingDocument);
        }

        var missingLayout = await TemplateSupport.FindPrintLayoutProblemAsync(
            printLayouts, settings.PrintLayoutId, null, cancellationToken);
        if (missingLayout is not null)
        {
            return Result.Fail<Guid>(missingLayout);
        }

        try
        {
            var template = Template.Create(TemplateId.New(), settings);

            await repository.AddAsync(template, cancellationToken);
            return Result.Ok(template.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Druckvorlage ändern
// ---------------------------------------------------------------------------

/// <summary>Ändert alle Angaben einer Druckvorlage.</summary>
/// <remarks><c>ExpectedVersion</c>: Versionsmarke des Stands, auf dem die Änderung beruht.</remarks>
public sealed record UpdateTemplate(
    Guid Id,
    uint ExpectedVersion,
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
    Guid? PrintLayoutId = null) : ICommand, ITemplateFields;

public sealed class UpdateTemplateValidator : AbstractValidator<UpdateTemplate>
{
    public UpdateTemplateValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        TemplateValidation.Fields(this);
    }
}

/// <remarks>
/// <c>printLayouts</c> ist nachträglich und wahlweise angefügt, damit bestehende Aufrufer gültig
/// bleiben; ohne ihn lässt sich kein Drucklayout neu wählen.
/// </remarks>
public sealed class UpdateTemplateHandler(
    ITemplateRepository repository,
    ITextDocumentGroupRepository textDocuments,
    ICurrentUser currentUser,
    IPrintLayoutRepository? printLayouts = null)
    : ICommandHandler<UpdateTemplate>
{
    public async Task<Result> Handle(UpdateTemplate command, CancellationToken cancellationToken)
    {
        var permission = TemplateSupport.EnsurePermission(currentUser, TemplatePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var template = await repository.GetByIdAsync(TemplateId.From(command.Id), cancellationToken);
        if (template is null)
        {
            return Result.Fail(TemplateSupport.TemplateNotFound(command.Id));
        }

        if (template.Version != command.ExpectedVersion)
        {
            return Result.Fail(TemplateSupport.ChangedByAnotherUser());
        }

        var settings = TemplateSupport.ToSettings(command);
        if (settings is null)
        {
            return Result.Fail(TemplateSupport.UsageInvalid());
        }

        var duplicate = await TemplateSupport.FindNameConflictAsync(repository, settings, template.Id, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        // Nur ein geänderter Verweis wird geprüft (siehe Hinweis am Anfang der Datei).
        var missingDocument = await TemplateSupport.FindTextDocumentProblemAsync(
            textDocuments, settings.TextDocumentId, template.TextDocumentId, cancellationToken);
        if (missingDocument is not null)
        {
            return Result.Fail(missingDocument);
        }

        var missingLayout = await TemplateSupport.FindPrintLayoutProblemAsync(
            printLayouts, settings.PrintLayoutId, template.PrintLayoutId, cancellationToken);
        if (missingLayout is not null)
        {
            return Result.Fail(missingLayout);
        }

        try
        {
            template.Change(settings);

            repository.Update(template);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Druckvorlage löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteTemplate(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteTemplateValidator : AbstractValidator<DeleteTemplate>
{
    public DeleteTemplateValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteTemplateHandler(
    ITemplateRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteTemplate>
{
    public async Task<Result> Handle(DeleteTemplate command, CancellationToken cancellationToken)
    {
        var permission = TemplateSupport.EnsurePermission(currentUser, TemplatePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var template = await repository.GetByIdAsync(TemplateId.From(command.Id), cancellationToken);
        if (template is null)
        {
            return Result.Fail(TemplateSupport.TemplateNotFound(command.Id));
        }

        if (template.Version != command.ExpectedVersion)
        {
            return Result.Fail(TemplateSupport.ChangedByAnotherUser());
        }

        // Wie im Altsystem ohne weitere Prüfung: Dort verweist kein Dokument dauerhaft auf eine
        // Vorlage, sie wird beim Drucken gewählt. Sobald Offerte, Auftrag oder Rechnung die
        // gewählte Vorlage speichern, gehört hier die Prüfung auf verwendende Dokumente hin.
        repository.Remove(template);
        return Result.Ok();
    }
}
