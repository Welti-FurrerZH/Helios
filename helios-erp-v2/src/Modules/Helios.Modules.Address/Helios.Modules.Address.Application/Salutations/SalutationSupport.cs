using FluentResults;
using FluentValidation;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Application.Salutations;

/// <summary>Übersetzung einer Anrede, wie sie beim Anlegen und Ändern mitgegeben wird.</summary>
/// <param name="Language">Sprachcode <c>fr</c>, <c>it</c> oder <c>en</c>. Deutsch steht in den Feldern der Anrede selbst.</param>
public sealed record SalutationTranslationInput(string Language, string? Name, string? LetterForm);

/// <summary>Angaben, die Anlegen und Ändern gemeinsam haben.</summary>
public interface ISalutationInput
{
    string Name { get; }

    string? LetterForm { get; }

    IReadOnlyList<SalutationTranslationInput> Translations { get; }
}

/// <summary>Meldungen, die Validierung und Handler gemeinsam verwenden.</summary>
public static class SalutationRules
{
    public const string TranslationLanguageMessage =
        "Übersetzungen sind in den Sprachen fr, it und en möglich, je Sprache höchstens eine.";
}

/// <summary>Gemeinsame Validierungsregeln der Anrede-Anwendungsfälle.</summary>
public abstract class SalutationInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : ISalutationInput
{
    protected SalutationInputValidator()
    {
        // Das Altsystem liess eine Anrede ohne Text zu; sie wäre in jeder Auswahlliste eine leere Zeile.
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage("Die Anrede ist erforderlich.")
            .MaximumLength(Salutation.NameMaxLength);
        RuleFor(command => command.LetterForm).MaximumLength(Salutation.LetterFormMaxLength);

        RuleFor(command => command.Translations)
            .NotNull()
            .Must(HaveValidLanguages).WithMessage(SalutationRules.TranslationLanguageMessage);

        RuleForEach(command => command.Translations).ChildRules(translation =>
        {
            translation.RuleFor(entry => entry.Name).MaximumLength(Salutation.NameMaxLength);
            translation.RuleFor(entry => entry.LetterForm).MaximumLength(Salutation.LetterFormMaxLength);
        });
    }

    private static bool HaveValidLanguages(IReadOnlyList<SalutationTranslationInput> translations)
    {
        if (translations is null)
        {
            // Wird von NotNull gemeldet.
            return true;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var translation in translations)
        {
            if (translation is null
                || !LanguageCode.TryParse(translation.Language, out var language)
                || language.Value == LanguageCode.Default.Value
                || !seen.Add(language.Value))
            {
                return false;
            }
        }

        return true;
    }
}

internal static class SalutationSupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Die Auswahlliste der Anreden gehört zu jeder Maske, die eine Anrede zeigt (Adresse,
    /// Kontakt, Benutzer). Sie verlangt deshalb kein Recht auf die Maske «Anrede», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Anrede wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError SalutationNotFound(Guid id) => new("Anrede", id);

    /// <summary>Übersetzungen der Eingabe als Werte der Domäne. Einträge ohne jeden Text entfallen.</summary>
    public static IReadOnlyList<SalutationText> ToTexts(IReadOnlyList<SalutationTranslationInput>? translations)
    {
        var texts = new List<SalutationText>();
        foreach (var translation in translations ?? [])
        {
            if (translation is null || !LanguageCode.TryParse(translation.Language, out var language))
            {
                throw new BusinessRuleViolationException(
                    "address.salutation.translation_language_unknown",
                    SalutationRules.TranslationLanguageMessage);
            }

            if (string.IsNullOrWhiteSpace(translation.Name) && string.IsNullOrWhiteSpace(translation.LetterForm))
            {
                continue;
            }

            texts.Add(new SalutationText(language, translation.Name ?? string.Empty, translation.LetterForm ?? string.Empty));
        }

        return texts;
    }
}
