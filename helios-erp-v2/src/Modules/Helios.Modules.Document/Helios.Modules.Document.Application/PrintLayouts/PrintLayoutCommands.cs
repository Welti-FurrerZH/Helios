using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Document.Application.PrintLayouts;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim Speichern,
// das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück; der Aufrufer lädt das
// Layout danach neu (GetPrintLayout) und erhält die gültige Marke.
//
// Der Bereich gehört zur Systemverwaltung und wird hier nur als Id geführt. Ob es ihn gibt, prüft
// dieses Modul nicht; die Oberfläche bietet nur vorhandene an.
//
// Das Logo wird getrennt von den übrigen Angaben hochgeladen und entfernt (SetPrintLayoutLogo,
// RemovePrintLayoutLogo): So schickt nicht jedes Speichern das Bild mit.

// ---------------------------------------------------------------------------
// Drucklayout anlegen
// ---------------------------------------------------------------------------

/// <summary>Legt ein Drucklayout ohne Logo an.</summary>
/// <remarks>
/// <c>DepartmentId</c>: Bereich oder <c>null</c> für alle Bereiche. <c>IsDefault</c>: Vorgabe des
/// Bereichs bzw. der Firma (höchstens eine je Bereich und eine für die Firma). <c>LogoPosition</c>:
/// <c>left</c>, <c>center</c>, <c>right</c>; <c>AddressWindow</c>: <c>left</c>, <c>right</c>.
/// <c>HeaderText</c> und <c>FooterText</c> sind formatierter Text (<c>docs/druck/formatierte-texte.md</c>);
/// die Domäne prüft jede Eingabe. Masse in Millimetern (höchstens eine Nachkommastelle), Schrift in
/// Punkt (halbe Punkte).
/// </remarks>
public sealed record CreatePrintLayout(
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
    bool ShowPageNumbers) : ICommand<Guid>, IPrintLayoutFields;

public sealed class CreatePrintLayoutValidator : AbstractValidator<CreatePrintLayout>
{
    public CreatePrintLayoutValidator()
    {
        PrintLayoutValidation.Fields(this);
    }
}

public sealed class CreatePrintLayoutHandler(
    IPrintLayoutRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreatePrintLayout, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePrintLayout command, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var settings = PrintLayoutSupport.ToSettings(command);
        if (settings.IsFailed)
        {
            return Result.Fail<Guid>(settings.Errors);
        }

        var duplicate = await PrintLayoutSupport.FindNameConflictAsync(repository, settings.Value, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        var defaultTaken = await PrintLayoutSupport.FindDefaultConflictAsync(repository, settings.Value, null, cancellationToken);
        if (defaultTaken is not null)
        {
            return Result.Fail<Guid>(defaultTaken);
        }

        try
        {
            var layout = PrintLayout.Create(PrintLayoutId.New(), settings.Value);

            await repository.AddAsync(layout, cancellationToken);
            return Result.Ok(layout.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Drucklayout ändern (ohne Logo)
// ---------------------------------------------------------------------------

/// <summary>Ändert alle Angaben eines Drucklayouts ausser dem Logo.</summary>
/// <remarks><c>ExpectedVersion</c>: Versionsmarke des Stands, auf dem die Änderung beruht.</remarks>
public sealed record UpdatePrintLayout(
    Guid Id,
    uint ExpectedVersion,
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
    bool ShowPageNumbers) : ICommand, IPrintLayoutFields;

public sealed class UpdatePrintLayoutValidator : AbstractValidator<UpdatePrintLayout>
{
    public UpdatePrintLayoutValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        PrintLayoutValidation.Fields(this);
    }
}

public sealed class UpdatePrintLayoutHandler(
    IPrintLayoutRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdatePrintLayout>
{
    public async Task<Result> Handle(UpdatePrintLayout command, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var layout = await repository.GetByIdAsync(PrintLayoutId.From(command.Id), cancellationToken);
        if (layout is null)
        {
            return Result.Fail(PrintLayoutSupport.LayoutNotFound(command.Id));
        }

        if (layout.Version != command.ExpectedVersion)
        {
            return Result.Fail(PrintLayoutSupport.ChangedByAnotherUser());
        }

        var settings = PrintLayoutSupport.ToSettings(command);
        if (settings.IsFailed)
        {
            return Result.Fail(settings.Errors);
        }

        var duplicate = await PrintLayoutSupport.FindNameConflictAsync(repository, settings.Value, layout.Id, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        var defaultTaken = await PrintLayoutSupport.FindDefaultConflictAsync(repository, settings.Value, layout.Id, cancellationToken);
        if (defaultTaken is not null)
        {
            return Result.Fail(defaultTaken);
        }

        try
        {
            layout.Change(settings.Value);

            repository.Update(layout);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Drucklayout löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeletePrintLayout(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeletePrintLayoutValidator : AbstractValidator<DeletePrintLayout>
{
    public DeletePrintLayoutValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

/// <summary>
/// Löscht ein Layout, auf das keine Druckvorlage mehr verweist. Ist es eine Vorgabe, gilt danach
/// die nächste Stufe (Vorgabe der Firma bzw. die eingebaute Vorgabe).
/// </summary>
public sealed class DeletePrintLayoutHandler(
    IPrintLayoutRepository repository,
    ITemplateRepository templates,
    ICurrentUser currentUser)
    : ICommandHandler<DeletePrintLayout>
{
    public async Task<Result> Handle(DeletePrintLayout command, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var layout = await repository.GetByIdAsync(PrintLayoutId.From(command.Id), cancellationToken);
        if (layout is null)
        {
            return Result.Fail(PrintLayoutSupport.LayoutNotFound(command.Id));
        }

        if (layout.Version != command.ExpectedVersion)
        {
            return Result.Fail(PrintLayoutSupport.ChangedByAnotherUser());
        }

        // Eine Vorlage, die auf ein gelöschtes Layout zeigt, druckte still mit der Vorgabe weiter.
        var users = (await templates.ListAsync(cancellationToken))
            .Where(template => template.PrintLayoutId == command.Id)
            .OrderBy(template => template.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (users.Count > 0)
        {
            var example = users[0].Name;
            var count = users.Count == 1 ? "einer Druckvorlage" : $"{users.Count} Druckvorlagen";
            return Result.Fail(PrintLayoutSupport.Rule(
                PrintLayout.InUseRule,
                $"Das Drucklayout wird von {count} verwendet (z. B. «{example}»). Bitte dort zuerst ein anderes Layout wählen oder das Feld leeren."));
        }

        repository.Remove(layout);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Logo hochladen und entfernen
// ---------------------------------------------------------------------------

/// <summary>Ersetzt das Logo eines Layouts.</summary>
/// <param name="Id">Das Layout.</param>
/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Änderung beruht.</param>
/// <param name="Content">
/// Die Bytes der Bilddatei: PNG oder JPEG, höchstens 1 MB und 5000 Bildpunkte je Seite. Die Art wird
/// an den ersten Bytes erkannt, die Grösse aus dem Dateikopf gelesen.
/// </param>
public sealed record SetPrintLayoutLogo(Guid Id, uint ExpectedVersion, byte[]? Content) : ICommand;

public sealed class SetPrintLayoutLogoValidator : AbstractValidator<SetPrintLayoutLogo>
{
    public SetPrintLayoutLogoValidator()
    {
        // Den Inhalt prüft die Domäne: Eine Meldung der Validierung trüge die Bytes als abgelehnten Wert mit.
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class SetPrintLayoutLogoHandler(
    IPrintLayoutRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<SetPrintLayoutLogo>
{
    public async Task<Result> Handle(SetPrintLayoutLogo command, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var layout = await repository.GetByIdAsync(PrintLayoutId.From(command.Id), cancellationToken);
        if (layout is null)
        {
            return Result.Fail(PrintLayoutSupport.LayoutNotFound(command.Id));
        }

        if (layout.Version != command.ExpectedVersion)
        {
            return Result.Fail(PrintLayoutSupport.ChangedByAnotherUser());
        }

        try
        {
            layout.ReplaceLogo(command.Content ?? []);

            repository.Update(layout);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Entfernt das Logo eines Layouts.</summary>
public sealed record RemovePrintLayoutLogo(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class RemovePrintLayoutLogoValidator : AbstractValidator<RemovePrintLayoutLogo>
{
    public RemovePrintLayoutLogoValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class RemovePrintLayoutLogoHandler(
    IPrintLayoutRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<RemovePrintLayoutLogo>
{
    public async Task<Result> Handle(RemovePrintLayoutLogo command, CancellationToken cancellationToken)
    {
        var permission = PrintLayoutSupport.EnsurePermission(currentUser, PrintLayoutPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var layout = await repository.GetByIdAsync(PrintLayoutId.From(command.Id), cancellationToken);
        if (layout is null)
        {
            return Result.Fail(PrintLayoutSupport.LayoutNotFound(command.Id));
        }

        if (layout.Version != command.ExpectedVersion)
        {
            return Result.Fail(PrintLayoutSupport.ChangedByAnotherUser());
        }

        layout.RemoveLogo();
        repository.Update(layout);
        return Result.Ok();
    }
}
