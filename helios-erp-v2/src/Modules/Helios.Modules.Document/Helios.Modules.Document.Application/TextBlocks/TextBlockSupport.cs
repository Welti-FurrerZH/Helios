using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Application.TextBlocks;

/// <summary>Meldungen der Maske «Textblock», die schon vor dem Handler geprüft werden.</summary>
public static class TextBlockRules
{
    public const string GroupNameRequiredMessage = "Der Name der Gruppe ist auf Deutsch erforderlich.";

    public const string BlockTitleRequiredMessage = "Der Titel ist auf Deutsch erforderlich.";

    public const string SortOrderMessage = "Die Sortierung muss zwischen 0 und 999999 liegen.";

    public const string DepartmentMessage = "Der Bereich ist ungültig. Für alle Bereiche bleibt das Feld leer.";

    public const string LanguageMessage = "Die Sprache wird nicht unterstützt (erlaubt: de, fr, it, en).";

    /// <summary>
    /// Der Text eines Textblocks ist in einer Sprache zu lang, gemessen am gespeicherten,
    /// formatierten Text. Die Zahl entspricht <see cref="TextBlock.TextMaxLength"/>.
    /// </summary>
    public const string TextTooLongMessage = "Der Text ist zu lang: Mit der Formatierung sind je Sprache höchstens 20000 Zeichen möglich.";
}

internal static class TextBlockSupport
{
    /// <summary>Name für Audit-Einträge, wenn kein Benutzer angemeldet ist (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Textblöcke werden in Offerten, Aufträgen und anderen Dokumenten eingefügt. Die Auswahl
    /// verlangt deshalb kein Recht auf die Maske «Textblock», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static ConflictError ChangedByAnotherUser(string what) =>
        new($"{what} wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError GroupNotFound(Guid id) => new("Textblockgruppe", id);

    public static NotFoundError BlockNotFound(Guid id) => new("Textblock", id);
}

/// <summary>Prüfregeln, die Anlegen und Ändern gemeinsam haben.</summary>
internal static class TextBlockValidation
{
    /// <summary>
    /// Regeln für den Text eines Textblocks (formatierter Text) in den vier Sprachen: Jede
    /// Sprache hält die Höchstlänge ein. Gemessen wird wie in der Domäne die Zeichenkette, die
    /// gespeichert würde (<see cref="TextBlock.NormalizeText"/>), nicht die Eingabe: Fremdes HTML
    /// (z. B. aus Word) ist vor der Prüfung oft um ein Vielfaches länger als danach. Ein leerer
    /// oder fehlender Text ist zulässig.
    /// </summary>
    public static void RichTexts(InlineValidator<TextBlockTextsDto> texts)
    {
        texts.RuleFor(value => value.De).Must(text => FitsAsText(text)).WithMessage(TextBlockRules.TextTooLongMessage);
        texts.RuleFor(value => value.Fr).Must(text => FitsAsText(text)).WithMessage(TextBlockRules.TextTooLongMessage);
        texts.RuleFor(value => value.It).Must(text => FitsAsText(text)).WithMessage(TextBlockRules.TextTooLongMessage);
        texts.RuleFor(value => value.En).Must(text => FitsAsText(text)).WithMessage(TextBlockRules.TextTooLongMessage);
    }

    private static bool FitsAsText(string? value) =>
        string.IsNullOrEmpty(value) || TextBlock.NormalizeText(value).Length <= TextBlock.TextMaxLength;

    /// <summary>
    /// Regeln für einen reinen Text (Name, Titel) in den vier Sprachen: jede Sprache hält die
    /// Höchstlänge ein; mit einer Pflichtmeldung ist Deutsch zusätzlich erforderlich.
    /// </summary>
    /// <remarks>
    /// Die Längen gelten für die Eingabe, wie sie ankommt; die Domäne prüft sie nach dem
    /// Entfernen von Leerraum am Rand noch einmal. Bewusst keine eigene Validator-Klasse: Die
    /// Registrierung der Validatoren erfasst jede Klasse der Assembly und verlangt einen
    /// Konstruktor ohne Parameter.
    /// </remarks>
    public static void Texts(InlineValidator<TextBlockTextsDto> texts, int maxLength, string? requiredMessage = null)
    {
        if (requiredMessage is not null)
        {
            texts.RuleFor(value => value.De).NotEmpty().WithMessage(requiredMessage);
        }

        texts.RuleFor(value => value.De).MaximumLength(maxLength);
        texts.RuleFor(value => value.Fr).MaximumLength(maxLength);
        texts.RuleFor(value => value.It).MaximumLength(maxLength);
        texts.RuleFor(value => value.En).MaximumLength(maxLength);
    }
}
