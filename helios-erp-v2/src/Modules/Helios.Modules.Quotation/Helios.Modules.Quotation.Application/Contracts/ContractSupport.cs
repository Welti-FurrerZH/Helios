using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Application.Contracts;

/// <summary>Meldungen der Maske «Vertrag», die Validator und Tests gemeinsam verwenden.</summary>
public static class ContractRules
{
    public const string NameRequiredMessage = "Der Name ist erforderlich.";

    public const string TitleRequiredMessage = "Der Titel (Deutsch) ist erforderlich.";

    public const string SortOrderMessage = "Die Sortierung muss eine ganze Zahl von 0 bis 999999 sein.";

    public const string DepartmentInvalidMessage = "Der Bereich ist ungültig.";

    public const string LanguageInvalidMessage = "Die Sprache der Texte muss de, fr, it oder en sein.";

    public const string LanguageDuplicateMessage = "Für eine Sprache sind die Texte mehr als einmal angegeben.";

    public const string BlockDuplicateMessage = "Derselbe Textblock ist mehr als einmal angegeben.";

    public const string TextTooLongMessage = "Der Vertragstext darf samt Formatierung höchstens 100000 Zeichen lang sein.";
}

/// <summary>
/// Prüft den Inhalt der Maske «Vertrag». Die Feldnamen der Meldungen beginnen bei den Befehlen
/// mit «Data.», z. B. «Data.Name» oder «Data.Blocks[0].Texts».
/// </summary>
public sealed class ContractInputValidator : AbstractValidator<ContractInput>
{
    public ContractInputValidator()
    {
        RuleFor(input => input.SortOrder)
            .InclusiveBetween(0, Contract.SortOrderMax).WithMessage(ContractRules.SortOrderMessage);
        RuleFor(input => input.Name)
            .NotEmpty().WithMessage(ContractRules.NameRequiredMessage)
            .MaximumLength(Contract.NameMaxLength);
        RuleFor(input => input.DepartmentId)
            .NotEqual(Guid.Empty).WithMessage(ContractRules.DepartmentInvalidMessage);

        RuleFor(input => input.Blocks)
            .Must(HaveDistinctIds).WithMessage(ContractRules.BlockDuplicateMessage);
        RuleForEach(input => input.Blocks).NotNull().ChildRules(block =>
        {
            block.RuleFor(entry => entry.SortOrder)
                .InclusiveBetween(0, Contract.SortOrderMax).WithMessage(ContractRules.SortOrderMessage);
            block.RuleFor(entry => entry.Texts)
                .Must(HaveDistinctLanguages).WithMessage(ContractRules.LanguageDuplicateMessage)
                .Must(HaveGermanTitle).WithMessage(ContractRules.TitleRequiredMessage);
            block.RuleForEach(entry => entry.Texts).ChildRules(text =>
            {
                text.RuleFor(entry => entry.Language)
                    .Must(LanguageCode.IsSupported).WithMessage(ContractRules.LanguageInvalidMessage);
                text.RuleFor(entry => entry.Title).MaximumLength(ContractBlock.TitleMaxLength);

                // Der Vertragstext ist formatierter Text: Begrenzt ist die gespeicherte Zeichenkette,
                // also das Ergebnis der Prüfung, nicht die Eingabe.
                text.RuleFor(entry => entry.Text)
                    .Must(FitsStoredLength).WithMessage(ContractRules.TextTooLongMessage);
            });
        });
    }

    private static bool FitsStoredLength(string? text) =>
        ContractBlock.NormalizeText(text).Length <= ContractBlock.TextMaxLength;

    private static bool HaveDistinctIds(IReadOnlyList<ContractBlockInput>? blocks)
    {
        var seen = new HashSet<Guid>();
        foreach (var block in blocks ?? [])
        {
            if (block?.Id is { } id && !seen.Add(id))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HaveDistinctLanguages(IReadOnlyList<ContractBlockTextInput>? texts)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in texts ?? [])
        {
            // Unbekannte Sprachen meldet die Regel je Eintrag.
            if (entry is not null && LanguageCode.TryParse(entry.Language, out var language) && !seen.Add(language.Value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Der deutsche Titel steht in den Auswahllisten und ist der Rückfall für die übrigen
    /// Sprachen; ohne ihn wäre der Textblock nicht wählbar.
    /// </summary>
    private static bool HaveGermanTitle(IReadOnlyList<ContractBlockTextInput>? texts) =>
        (texts ?? []).Any(entry =>
            entry is not null
            && LanguageCode.TryParse(entry.Language, out var language)
            && language.Value == LanguageCode.Default.Value
            && !string.IsNullOrWhiteSpace(entry.Title));
}

internal static class ContractSupport
{
    /// <summary>Name für Audit-Einträge, wenn kein Benutzer angemeldet ist (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static ConflictError ChangedByAnotherUser() =>
        new("Der Vertrag wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError ContractNotFound(Guid id) => new("Vertrag", id);

    /// <summary>
    /// Prüft, ob sich die Textblöcke der Eingabe auf den Vertrag anwenden lassen, ohne etwas zu
    /// ändern: Jede genannte Id muss ein nicht gelöschter Textblock des Vertrags sein, und wer
    /// Textblöcke weglässt (also löscht), braucht das Löschrecht.
    /// </summary>
    /// <returns>Der Fehler, oder <c>null</c>, wenn nichts dagegen spricht.</returns>
    public static IError? CheckBlocks(Contract contract, ContractInput input, ICurrentUser currentUser)
    {
        if (input.Blocks is not { } blocks)
        {
            return null;
        }

        var active = contract.ActiveBlocks.Select(block => block.Id.Value).ToHashSet();
        foreach (var id in blocks.Select(block => block.Id).OfType<Guid>())
        {
            if (!active.Remove(id))
            {
                return new NotFoundError("Textblock", id);
            }
        }

        return active.Count > 0 && !currentUser.HasPermission(ContractPermissions.Delete)
            ? ForbiddenError.MissingPermission(ContractPermissions.Delete)
            : null;
    }

    /// <summary>
    /// Bringt die Textblöcke auf den Stand der Eingabe: Einträge mit Id werden geändert, solche
    /// ohne Id angelegt, nicht mehr genannte gelöscht. Fehlt die Liste in der Eingabe ganz
    /// (<c>null</c>), bleiben die Textblöcke unverändert. Vorher <see cref="CheckBlocks"/> aufrufen.
    /// </summary>
    public static void ApplyBlocks(Contract contract, ContractInput input, DateTimeOffset now, string actor)
    {
        if (input.Blocks is not { } blocks)
        {
            return;
        }

        var kept = blocks.Select(block => block.Id).OfType<Guid>().ToHashSet();
        foreach (var removed in contract.ActiveBlocks.Where(block => !kept.Contains(block.Id.Value)).ToList())
        {
            contract.RemoveBlock(removed.Id, now, actor);
        }

        foreach (var block in blocks)
        {
            if (block.Id is { } id)
            {
                contract.ChangeBlock(ContractBlockId.From(id), block.SortOrder, block.ToTexts());
            }
            else
            {
                contract.AddBlock(ContractBlockId.New(), block.SortOrder, block.ToTexts());
            }
        }
    }
}
