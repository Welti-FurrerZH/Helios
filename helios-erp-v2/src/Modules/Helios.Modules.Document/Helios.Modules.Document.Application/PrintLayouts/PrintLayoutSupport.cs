using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Document.Application.PrintLayouts;

/// <summary>Meldungen der Maske «Drucklayout», die schon vor dem Handler geprüft werden.</summary>
public static class PrintLayoutRules
{
    public const string NameRequiredMessage = "Die Bezeichnung ist erforderlich.";

    public const string ReferenceMessage = "Die Auswahl ist ungültig. Ohne Auswahl bleibt das Feld leer.";

    public const string LogoPositionMessage = "Die Lage des Logos ist ungültig (erlaubt: left, center, right).";

    public const string AddressWindowMessage = "Die Lage des Adressfensters ist ungültig (erlaubt: left, right).";

    public const string LogoWidthMessage = "Die Breite des Logos muss zwischen 10 und 150 mm liegen (höchstens eine Nachkommastelle).";

    public const string MarginMessage = "Ein Rand muss zwischen 5 und 60 mm liegen (höchstens eine Nachkommastelle).";

    public const string FontNameMessage = "Die Schrift ist erforderlich: höchstens 64 Zeichen, nur Buchstaben, Ziffern, Leerzeichen und Bindestriche.";

    public const string FontSizeMessage = "Die Schriftgrösse muss zwischen 7 und 16 Punkt liegen, in halben Punkten.";

    public const string SenderLineMessage = "Die Absenderzeile darf höchstens 120 Zeichen lang sein.";

    /// <summary>Zahlen wie <see cref="PrintLayout.HeaderTextMaxLines"/>, <see cref="PrintLayout.HeaderTextMaxCharacters"/>, <see cref="PrintLayout.HeaderTextMaxLength"/>.</summary>
    public const string HeaderTextMessage =
        "Der Kopftext ist zu lang: Damit er sicher auf der ersten Seite Platz hat, sind höchstens 10 Zeilen und 500 Zeichen möglich (mit der Formatierung höchstens 4000 Zeichen).";

    /// <summary>Zahlen wie <see cref="PrintLayout.FooterTextMaxLines"/>, <see cref="PrintLayout.FooterTextMaxCharacters"/>, <see cref="PrintLayout.FooterTextMaxLength"/>.</summary>
    public const string FooterTextMessage =
        "Der Fusstext ist zu lang: Damit er sicher in der Fusszeile Platz hat, sind höchstens 6 Zeilen und 400 Zeichen möglich (mit der Formatierung höchstens 3000 Zeichen).";

    public const string LanguageMessage = "Die Sprache wird nicht unterstützt (erlaubt: de, fr, it, en).";

    public const string LogoRequiredMessage = "Bitte eine Bilddatei (PNG oder JPEG) wählen.";
}

/// <summary>Die Angaben eines Drucklayouts, die Anlegen, Ändern und die Vorschau eines Entwurfs gemeinsam haben.</summary>
internal interface IPrintLayoutFields
{
    Guid? DepartmentId { get; }

    string Name { get; }

    bool IsDefault { get; }

    string LogoPosition { get; }

    decimal LogoWidthMm { get; }

    string? SenderLine { get; }

    string? HeaderText { get; }

    string? FooterText { get; }

    decimal MarginTopMm { get; }

    decimal MarginRightMm { get; }

    decimal MarginBottomMm { get; }

    decimal MarginLeftMm { get; }

    string AddressWindow { get; }

    string FontName { get; }

    decimal FontSizePt { get; }

    bool ShowPageNumbers { get; }
}

internal static class PrintLayoutSupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Druckvorlage und Druck (Offerte, Auftrag, Rechnung) lesen die Layouts. Die Auswahl und das
    /// wirksame Layout verlangen deshalb kein Recht auf die Maske «Drucklayout», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Das Drucklayout wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError LayoutNotFound(Guid id) => new("Drucklayout", id);

    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    /// <summary>
    /// Die Angaben eines Befehls als Angaben der Domäne. Eine unbekannte Lage des Logos oder des
    /// Adressfensters lehnt die Validierung ab; hier wird sie noch einmal als Regelverstoss gemeldet.
    /// </summary>
    public static Result<PrintLayoutSettings> ToSettings(IPrintLayoutFields fields)
    {
        if (!PrintLayoutOptionCodes.TryParseLogoPosition(fields.LogoPosition, out var logoPosition))
        {
            return Result.Fail<PrintLayoutSettings>(Rule(PrintLayout.LogoPositionInvalidRule, PrintLayoutRules.LogoPositionMessage));
        }

        if (!PrintLayoutOptionCodes.TryParseAddressWindow(fields.AddressWindow, out var addressWindow))
        {
            return Result.Fail<PrintLayoutSettings>(Rule(PrintLayout.AddressWindowInvalidRule, PrintLayoutRules.AddressWindowMessage));
        }

        return Result.Ok(new PrintLayoutSettings(
            fields.DepartmentId,
            fields.Name,
            fields.IsDefault,
            logoPosition,
            fields.LogoWidthMm,
            fields.SenderLine,
            fields.HeaderText,
            fields.FooterText,
            fields.MarginTopMm,
            fields.MarginRightMm,
            fields.MarginBottomMm,
            fields.MarginLeftMm,
            addressWindow,
            fields.FontName,
            fields.FontSizePt,
            fields.ShowPageNumbers));
    }

    /// <summary>
    /// Verhindert zwei aktive Layouts mit derselben Bezeichnung im selben Bereich (ohne Rücksicht auf
    /// Gross- und Kleinschreibung): In der Auswahl der Druckvorlage wären sie nicht zu unterscheiden.
    /// </summary>
    public static async Task<ConflictError?> FindNameConflictAsync(
        IPrintLayoutRepository repository,
        PrintLayoutSettings settings,
        PrintLayoutId? except,
        CancellationToken cancellationToken)
    {
        var key = PrintLayout.NormalizeNameKey(settings.Name);
        if (key.Length == 0)
        {
            return null;
        }

        var layouts = await repository.ListAsync(cancellationToken);
        var exists = layouts.Any(layout =>
            layout.NameKey == key
            && layout.DepartmentId == settings.DepartmentId
            && (except is null || layout.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Drucklayout", PrintLayout.NormalizeName(settings.Name)) : null;
    }

    /// <summary>
    /// Je Bereich und für die Firma (ohne Bereich) gibt es höchstens eine Vorgabe. Ist schon ein
    /// anderes Layout die Vorgabe, wird abgelehnt statt still umgestellt: So ändert ein Speichern nie
    /// unbemerkt ein zweites Layout.
    /// </summary>
    public static async Task<BusinessRuleError?> FindDefaultConflictAsync(
        IPrintLayoutRepository repository,
        PrintLayoutSettings settings,
        PrintLayoutId? except,
        CancellationToken cancellationToken)
    {
        if (!settings.IsDefault)
        {
            return null;
        }

        var current = await repository.FindDefaultAsync(settings.DepartmentId, cancellationToken);
        if (current is null || (except is not null && current.Id == except.Value))
        {
            return null;
        }

        var scope = settings.DepartmentId is null ? "die Firma (Layouts ohne Bereich)" : "diesen Bereich";
        return Rule(
            PrintLayout.DefaultTakenRule,
            $"Für {scope} ist bereits «{current.Name}» die Vorgabe. Bitte dort zuerst «Vorgabe» ausschalten.");
    }
}

/// <summary>Prüfregeln, die Anlegen, Ändern und die Vorschau eines Entwurfs gemeinsam haben.</summary>
/// <remarks>
/// Bewusst keine eigene Validator-Klasse: Die Registrierung der Validatoren erfasst jede Klasse der
/// Assembly und verlangt einen Konstruktor ohne Parameter. Die Domäne prüft dieselben Regeln noch
/// einmal; die Längen von Kopf- und Fusstext werden wie dort am geprüften Text gemessen.
/// </remarks>
internal static class PrintLayoutValidation
{
    public static void Fields<TCommand>(AbstractValidator<TCommand> validator, bool requireName = true)
        where TCommand : class, IPrintLayoutFields
    {
        if (requireName)
        {
            validator.RuleFor(command => command.Name)
                .NotEmpty().WithMessage(PrintLayoutRules.NameRequiredMessage);
        }

        validator.RuleFor(command => command.Name)
            .MaximumLength(PrintLayout.NameMaxLength);
        validator.RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(PrintLayoutRules.ReferenceMessage);
        validator.RuleFor(command => command.LogoPosition)
            .Must(code => PrintLayoutOptionCodes.TryParseLogoPosition(code, out _)).WithMessage(PrintLayoutRules.LogoPositionMessage);
        validator.RuleFor(command => command.AddressWindow)
            .Must(code => PrintLayoutOptionCodes.TryParseAddressWindow(code, out _)).WithMessage(PrintLayoutRules.AddressWindowMessage);
        validator.RuleFor(command => command.LogoWidthMm)
            .Must(value => PrintLayout.IsInRange(value, PrintLayout.MinLogoWidthMm, PrintLayout.MaxLogoWidthMm, 1))
            .WithMessage(PrintLayoutRules.LogoWidthMessage);
        validator.RuleFor(command => command.MarginTopMm).Must(IsMargin).WithMessage(PrintLayoutRules.MarginMessage);
        validator.RuleFor(command => command.MarginRightMm).Must(IsMargin).WithMessage(PrintLayoutRules.MarginMessage);
        validator.RuleFor(command => command.MarginBottomMm).Must(IsMargin).WithMessage(PrintLayoutRules.MarginMessage);
        validator.RuleFor(command => command.MarginLeftMm).Must(IsMargin).WithMessage(PrintLayoutRules.MarginMessage);
        validator.RuleFor(command => command.FontName)
            .Must(name => PrintLayout.IsValidFontName(name)).WithMessage(PrintLayoutRules.FontNameMessage);
        validator.RuleFor(command => command.FontSizePt)
            .Must(value => PrintLayout.IsValidFontSize(value)).WithMessage(PrintLayoutRules.FontSizeMessage);
        validator.RuleFor(command => command.SenderLine)
            .Must(line => PrintLayout.NormalizeName(line).Length <= PrintLayout.SenderLineMaxLength)
            .WithMessage(PrintLayoutRules.SenderLineMessage);
        validator.RuleFor(command => command.HeaderText)
            .Must(text => Fits(text, PrintLayout.HeaderTextMaxLength, PrintLayout.HeaderTextMaxCharacters, PrintLayout.HeaderTextMaxLines))
            .WithMessage(PrintLayoutRules.HeaderTextMessage);
        validator.RuleFor(command => command.FooterText)
            .Must(text => Fits(text, PrintLayout.FooterTextMaxLength, PrintLayout.FooterTextMaxCharacters, PrintLayout.FooterTextMaxLines))
            .WithMessage(PrintLayoutRules.FooterTextMessage);
    }

    private static bool IsMargin(decimal value) =>
        PrintLayout.IsInRange(value, PrintLayout.MinMarginMm, PrintLayout.MaxMarginMm, 1);

    private static bool Fits(string? text, int maxLength, int maxCharacters, int maxLines)
    {
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        var cleaned = PrintLayout.NormalizeText(text);
        var (characters, lines) = PrintLayout.MeasureText(cleaned);
        return cleaned.Length <= maxLength && characters <= maxCharacters && lines <= maxLines;
    }
}
