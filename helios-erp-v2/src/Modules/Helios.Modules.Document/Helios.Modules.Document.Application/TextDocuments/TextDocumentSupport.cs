using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Application.TextDocuments;

/// <summary>Meldungen der Maske «Dokumente», die schon vor dem Handler geprüft werden.</summary>
public static class TextDocumentRules
{
    public const string GroupNameRequiredMessage = "Der Name der Gruppe ist erforderlich.";

    public const string DescriptionRequiredMessage = "Die Beschreibung ist erforderlich.";

    public const string FileNameRequiredMessage = "Der Dateiname ist erforderlich.";

    public const string DocumentRequiredMessage = "Die Angaben des Dokuments fehlen.";

    public const string SortOrderMessage = "Die Sortierung muss zwischen 0 und 999999 liegen.";

    public const string DepartmentMessage = "Der Bereich ist ungültig. Für alle Bereiche bleibt das Feld leer.";

    public const string LanguageMessage = "Die Sprache wird nicht unterstützt (erlaubt: de, fr, it, en oder leer für alle Sprachen).";
}

internal static class TextDocumentSupport
{
    /// <summary>Name für Audit-Einträge, wenn kein Benutzer angemeldet ist (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Dokumente werden in Offerten, Aufträgen und Projektschritten gewählt und beim Druck
    /// gelesen. Die Auswahl verlangt deshalb kein Recht auf die Maske «Dokumente», nur eine
    /// Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static ConflictError ChangedByAnotherUser(string what) =>
        new($"{what} wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError GroupNotFound(Guid id) => new("Dokumentgruppe", id);

    public static NotFoundError DocumentNotFound(Guid id) => new("Dokument", id);
}

/// <summary>Prüfregeln, die Anlegen und Ändern gemeinsam haben.</summary>
internal static class TextDocumentValidation
{
    /// <summary>
    /// Regeln für die Angaben eines Dokuments. Die Längen gelten für die Eingabe, wie sie
    /// ankommt; die Domäne prüft sie nach dem Entfernen von Leerraum am Rand noch einmal und
    /// prüft zusätzlich die Form von Teilpfad und Dateiname.
    /// </summary>
    /// <remarks>
    /// Bewusst keine eigene Validator-Klasse: Die Registrierung der Validatoren erfasst jede
    /// Klasse der Assembly und verlangt einen Konstruktor ohne Parameter.
    /// </remarks>
    public static void Fields(InlineValidator<TextDocumentFieldsDto> fields)
    {
        fields.RuleFor(value => value.SortOrder)
            .InclusiveBetween(0, TextDocumentGroup.SortOrderMax).WithMessage(TextDocumentRules.SortOrderMessage);
        fields.RuleFor(value => value.Language)
            .Must(language => string.IsNullOrWhiteSpace(language) || LanguageCode.IsSupported(language))
            .WithMessage(TextDocumentRules.LanguageMessage);
        fields.RuleFor(value => value.Description)
            .NotEmpty().WithMessage(TextDocumentRules.DescriptionRequiredMessage)
            .MaximumLength(TextDocument.DescriptionMaxLength);
        fields.RuleFor(value => value.PathPart).MaximumLength(TextDocument.PathPartMaxLength);
        fields.RuleFor(value => value.FileName)
            .NotEmpty().WithMessage(TextDocumentRules.FileNameRequiredMessage)
            .MaximumLength(TextDocument.FileNameMaxLength);
        fields.RuleFor(value => value.SourceDirectory).MaximumLength(TextDocument.SourceDirectoryMaxLength);
        fields.RuleFor(value => value.FirstPageTray).MaximumLength(TextDocument.TrayMaxLength);
        fields.RuleFor(value => value.OtherPagesTray).MaximumLength(TextDocument.TrayMaxLength);
    }
}
