using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Application.MailTexts;

/// <summary>Titel und Text eines Textblocks in einer Sprache, wie sie die Maske sendet.</summary>
/// <param name="Language">Sprache: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
/// <param name="Title">Titel als reiner Text, einzeilig.</param>
/// <param name="Body">
/// Text der Mail als formatierter Text. Der Server prüft ihn bei jedem Speichern
/// (<see cref="MailTextBlock.NormalizeBody"/>): Was nicht zum erlaubten Vorrat gehört, entfällt;
/// reiner Text wird zu einem Absatz.
/// </param>
public sealed record MailTextContentInput(string Language, string? Title, string? Body);

/// <summary>Textblock, wie ihn die Maske sendet.</summary>
/// <param name="Id">Bestehender Textblock; <c>null</c> für einen neuen.</param>
/// <param name="Texts">Texte je Sprache; eine nicht genannte Sprache hat keinen eigenen Text.</param>
public sealed record MailTextBlockInput(Guid? Id, int SortOrder, IReadOnlyList<MailTextContentInput> Texts);

/// <summary>Die Angaben, die Anlegen und Ändern gemeinsam haben.</summary>
internal interface IMailTextInput
{
    Guid? DepartmentId { get; }

    int SortOrder { get; }

    string Name { get; }

    string Usage { get; }

    int DaysBack { get; }

    decimal DiscountPercent { get; }

    IReadOnlyList<MailTextBlockInput> Blocks { get; }
}

internal static class MailTextSupport
{
    public const string NameRequiredMessage = "Der Name ist erforderlich.";
    public const string UsageInvalidMessage = "Die Verwendung ist ungültig.";
    public const string FollowUpDepartmentMessage = "Für die Nachfass-Mail ist ein Bereich erforderlich.";
    public const string FollowUpDaysMessage = "Für die Nachfass-Mail muss die Anzahl Tage mindestens 1 sein.";
    public const string FollowUpBlockMessage = "Für die Nachfass-Mail ist ein Textblock erforderlich.";
    public const string GermanTitleMessage = "Jeder Textblock braucht einen deutschen Titel.";
    public const string LanguageMessage = "Jede Sprache (de, fr, it, en) darf je Textblock höchstens einmal vorkommen.";
    public const string BodyTooLongMessage = "Der Text darf samt Formatierung höchstens 20000 Zeichen lang sein.";

    /// <summary>Name für Änderungen ohne angemeldeten Benutzer (wie beim Speichern durch die Infrastruktur).</summary>
    private const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>Abfragen für andere Masken verlangen nur eine Anmeldung.</summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated ? Result.Ok() : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Der Mailtext wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError MailTextNotFound(Guid id) => new("Mailtext", id);

    public static string Actor(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    /// <summary>Die Regeln, die sich ohne Datenzugriff prüfen lassen; sie gelten für Anlegen und Ändern.</summary>
    public static void AddRules<T>(AbstractValidator<T> validator)
        where T : IMailTextInput
    {
        validator.RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage("Der Bereich ist ungültig.");
        validator.RuleFor(command => command.SortOrder).GreaterThanOrEqualTo(0);
        validator.RuleFor(command => command.Name)
            .NotEmpty().WithMessage(NameRequiredMessage)
            .MaximumLength(MailText.NameMaxLength);
        validator.RuleFor(command => command.Usage)
            .Must(code => MailTextUsageCodes.TryParse(code, out _)).WithMessage(UsageInvalidMessage);
        validator.RuleFor(command => command.DaysBack).InclusiveBetween(0, MailText.DaysBackMax);
        validator.RuleFor(command => command.DiscountPercent).InclusiveBetween(0m, MailText.DiscountPercentMax);

        // Nachfass-Mail: Das Altsystem findet den Mailtext über den Bereich der Offerte und nimmt
        // den ersten Textblock; ohne Bereich oder Textblock käme nie eine Mail zustande.
        validator.When(command => command.Usage == MailTextUsageCodes.QuotationFollowUp, () =>
        {
            validator.RuleFor(command => command.DepartmentId)
                .NotNull().WithMessage(FollowUpDepartmentMessage);
            validator.RuleFor(command => command.DaysBack)
                .GreaterThanOrEqualTo(1).WithMessage(FollowUpDaysMessage);
            validator.RuleFor(command => command.Blocks)
                .Must(blocks => blocks is { Count: > 0 }).WithMessage(FollowUpBlockMessage);
        });

        validator.RuleForEach(command => command.Blocks).ChildRules(block =>
        {
            block.RuleFor(entry => entry.SortOrder).GreaterThanOrEqualTo(0);
            block.RuleFor(entry => entry.Texts)
                .Must(HasDistinctSupportedLanguages).WithMessage(LanguageMessage)
                .Must(HasGermanTitle).WithMessage(GermanTitleMessage);
            block.RuleForEach(entry => entry.Texts).ChildRules(text =>
            {
                text.RuleFor(entry => entry.Title).MaximumLength(MailTextBlock.TitleMaxLength);

                // Der Text der Mail ist formatierter Text: Begrenzt ist die gespeicherte
                // Zeichenkette, also das Ergebnis der Prüfung, nicht die Eingabe.
                text.RuleFor(entry => entry.Body)
                    .Must(FitsStoredLength).WithMessage(BodyTooLongMessage);
            });
        });
    }

    private static bool FitsStoredLength(string? body) =>
        MailTextBlock.NormalizeBody(body).Length <= MailTextBlock.BodyMaxLength;

    private static bool HasDistinctSupportedLanguages(IReadOnlyList<MailTextContentInput>? texts)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var text in texts ?? [])
        {
            if (!LanguageCode.TryParse(text.Language, out var language) || !seen.Add(language.Value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasGermanTitle(IReadOnlyList<MailTextContentInput>? texts) =>
        (texts ?? []).Any(text =>
            LanguageCode.TryParse(text.Language, out var language)
            && language == LanguageCode.De
            && !string.IsNullOrWhiteSpace(text.Title));

    /// <summary>Die Angaben des Befehls für die Domäne. Eine ungültige Verwendung ist eine Regelverletzung.</summary>
    public static MailTextSettings ToSettings(IMailTextInput input)
    {
        if (!MailTextUsageCodes.TryParse(input.Usage, out var usage))
        {
            throw new BusinessRuleViolationException("quotation.mailtext.usage_invalid", UsageInvalidMessage);
        }

        return new MailTextSettings(input.DepartmentId, input.SortOrder, input.Name, usage, input.DaysBack, input.DiscountPercent);
    }

    /// <summary>Die Textblöcke des Befehls für die Domäne. Eine unbekannte Sprache ist eine Regelverletzung.</summary>
    public static IReadOnlyList<MailTextBlockData> ToBlocks(IMailTextInput input) =>
        (input.Blocks ?? [])
            .Select(block => new MailTextBlockData(
                block.Id is { } id ? MailTextBlockId.From(id) : (MailTextBlockId?)null,
                block.SortOrder,
                (block.Texts ?? [])
                    .Select(text => new MailTextContent(LanguageCode.Parse(text.Language), text.Title ?? string.Empty, text.Body ?? string.Empty))
                    .ToList()))
            .ToList();

    /// <summary>
    /// Prüft, was nur mit den übrigen Mailtexten entschieden werden kann. Das Altsystem prüfte
    /// beides nicht:
    /// <list type="bullet">
    /// <item>Zwei Mailtexte desselben Bereichs mit gleichem Namen wären in der Auswahlliste der
    /// Druckvorlage nicht zu unterscheiden.</item>
    /// <item>Zwei Nachfass-Mailtexte desselben Bereichs liessen den Dienst jede Offerte zweimal
    /// neu berechnen und verschicken (<c>usp_QUOT_RECA_GetQuotation4Recalculation</c> verbindet
    /// Offerte und Mailtext nur über den Bereich).</item>
    /// </list>
    /// </summary>
    public static async Task<ConflictError?> FindConflictAsync(
        IMailTextRepository repository,
        IMailTextInput input,
        MailTextId? except,
        CancellationToken cancellationToken)
    {
        var others = (await repository.ListAsync(cancellationToken))
            .Where(other => except is null || other.Id != except.Value)
            .Where(other => other.DepartmentId == input.DepartmentId)
            .ToList();

        var name = MailText.NormalizeName(input.Name);
        if (name.Length > 0 && others.Any(other => string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return ConflictError.AlreadyExists("Mailtext", name);
        }

        if (input.Usage == MailTextUsageCodes.QuotationFollowUp
            && others.Any(other => other.Usage == MailTextUsage.QuotationFollowUp))
        {
            return new ConflictError(
                ErrorCodes.Resource.AlreadyExists,
                "Für diesen Bereich gibt es bereits einen Mailtext für die Nachfass-Mail.");
        }

        return null;
    }
}
