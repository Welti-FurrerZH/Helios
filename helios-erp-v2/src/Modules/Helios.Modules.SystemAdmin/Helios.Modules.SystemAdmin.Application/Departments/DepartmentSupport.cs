using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.SystemAdmin.Application.Departments;

/// <summary>Meldungen der Maske «Bereich», die Validator und Tests gemeinsam verwenden.</summary>
public static class DepartmentRules
{
    public const string NameRequiredMessage = "Der Name ist erforderlich.";

    public const string NumberNotNegativeMessage = "Die Nummer muss eine ganze Zahl ab 0 sein.";

    public const string EmailInvalidMessage = "Die E-Mail-Adresse ist ungültig.";

    public const string LanguageInvalidMessage = "Die Sprache der Texte muss de, fr, it oder en sein.";

    public const string LanguageDuplicateMessage = "Für eine Sprache sind die Texte mehr als einmal angegeben.";

    public const string ChildDuplicateMessage = "Derselbe Eintrag ist mehr als einmal angegeben.";

    public const string PriceListInvalidMessage = "Die Preisliste ist keine gültige Id.";
}

/// <summary>
/// Prüft den Inhalt der Maske «Bereich». Die Feldnamen der Meldungen beginnen bei den Befehlen
/// mit «Data.», z. B. «Data.Name» oder «Data.Branches[0].Name».
/// </summary>
public sealed class DepartmentInputValidator : AbstractValidator<DepartmentInput>
{
    public DepartmentInputValidator()
    {
        RuleFor(input => input.Number)
            .GreaterThanOrEqualTo(0).WithMessage(DepartmentRules.NumberNotNegativeMessage);
        RuleFor(input => input.Name)
            .NotEmpty().WithMessage(DepartmentRules.NameRequiredMessage)
            .MaximumLength(Department.NameMaxLength);
        RuleFor(input => input.Abbreviation).MaximumLength(Department.AbbreviationMaxLength);
        RuleFor(input => input.Email)
            .MaximumLength(Department.EmailMaxLength)
            .Must(LooksLikeEmail).WithMessage(DepartmentRules.EmailInvalidMessage);
        RuleFor(input => input.PriceListLegacyId).GreaterThan(0);
        RuleFor(input => input.PriceListId)
            .Must(id => id != Guid.Empty).WithMessage(DepartmentRules.PriceListInvalidMessage);
        RuleFor(input => input.DocumentPath).MaximumLength(Department.PathMaxLength);
        RuleFor(input => input.TemplatePath).MaximumLength(Department.PathMaxLength);
        RuleFor(input => input.SavePath).MaximumLength(Department.PathMaxLength);
        RuleFor(input => input.FirstPageTray).MaximumLength(Department.TrayMaxLength);
        RuleFor(input => input.OtherPagesTray).MaximumLength(Department.TrayMaxLength);
        RuleFor(input => input.HighValueQuotationText).MaximumLength(Department.HighValueQuotationTextMaxLength);

        RuleFor(input => input.Texts)
            .Must(HaveDistinctLanguages).WithMessage(DepartmentRules.LanguageDuplicateMessage);
        RuleForEach(input => input.Texts).ChildRules(texts =>
        {
            texts.RuleFor(entry => entry.Language)
                .Must(LanguageCode.IsSupported).WithMessage(DepartmentRules.LanguageInvalidMessage);
            texts.RuleFor(entry => entry.DocumentHeader).MaximumLength(Department.DocumentHeaderMaxLength);
            texts.RuleFor(entry => entry.Terms).MaximumLength(Department.TermsMaxLength);
            texts.RuleFor(entry => entry.DocumentFooter).MaximumLength(Department.DocumentFooterMaxLength);
            texts.RuleFor(entry => entry.PrintName).MaximumLength(Department.PrintNameMaxLength);
            texts.RuleFor(entry => entry.City).MaximumLength(Department.CityMaxLength);
            texts.RuleFor(entry => entry.Remarks).MaximumLength(Department.RemarksMaxLength);
        });

        RuleFor(input => input.Branches)
            .Must(branches => HaveDistinctIds(branches?.Select(branch => branch.Id)))
            .WithMessage(DepartmentRules.ChildDuplicateMessage);
        RuleForEach(input => input.Branches).ChildRules(branch =>
        {
            branch.RuleFor(entry => entry.Number)
                .GreaterThanOrEqualTo(0).WithMessage(DepartmentRules.NumberNotNegativeMessage);
            branch.RuleFor(entry => entry.Name)
                .NotEmpty().WithMessage(DepartmentRules.NameRequiredMessage)
                .MaximumLength(DepartmentBranch.NameMaxLength);
            branch.RuleFor(entry => entry.Notes).MaximumLength(DepartmentBranch.NotesMaxLength);
        });

        RuleFor(input => input.Locations)
            .Must(locations => HaveDistinctIds(locations?.Select(location => location.Id)))
            .WithMessage(DepartmentRules.ChildDuplicateMessage);
        RuleForEach(input => input.Locations).ChildRules(location =>
        {
            location.RuleFor(entry => entry.Number)
                .GreaterThanOrEqualTo(0).WithMessage(DepartmentRules.NumberNotNegativeMessage);
            location.RuleFor(entry => entry.Abbreviation).MaximumLength(DepartmentLocation.AbbreviationMaxLength);
            location.RuleFor(entry => entry.Name)
                .NotEmpty().WithMessage(DepartmentRules.NameRequiredMessage)
                .MaximumLength(DepartmentLocation.NameMaxLength);
            location.RuleFor(entry => entry.Notes).MaximumLength(DepartmentLocation.NotesMaxLength);
        });
    }

    /// <summary>Leer ist erlaubt; sonst genügt hier ein «@» mit Text davor und danach und kein Leerraum.</summary>
    private static bool LooksLikeEmail(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return true;
        }

        var at = text.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at < text.Length - 1 && !text.Any(char.IsWhiteSpace);
    }

    private static bool HaveDistinctLanguages(IReadOnlyList<DepartmentTextsInput>? texts)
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

    private static bool HaveDistinctIds(IEnumerable<Guid?>? ids)
    {
        var seen = new HashSet<Guid>();
        foreach (var id in ids ?? [])
        {
            if (id is { } value && !seen.Add(value))
            {
                return false;
            }
        }

        return true;
    }
}

internal static class DepartmentSupport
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
        new("Der Bereich wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError DepartmentNotFound(Guid id) => new("Bereich", id);

    /// <summary>
    /// Prüft, ob sich die Sparten und Standorte der Eingabe auf den Bereich anwenden lassen,
    /// ohne etwas zu ändern: Jede genannte Id muss eine nicht gelöschte Zeile des Bereichs
    /// sein, und wer Zeilen weglässt (also löscht), braucht das Löschrecht.
    /// </summary>
    /// <returns>Der Fehler, oder <c>null</c>, wenn nichts dagegen spricht.</returns>
    public static IError? CheckChildren(Department department, DepartmentInput input, ICurrentUser currentUser)
    {
        var removes = false;

        if (input.Branches is { } branches)
        {
            var active = department.ActiveBranches.Select(branch => branch.Id.Value).ToHashSet();
            foreach (var id in branches.Select(branch => branch.Id).OfType<Guid>())
            {
                if (!active.Remove(id))
                {
                    return new NotFoundError("Sparte", id);
                }
            }

            removes |= active.Count > 0;
        }

        if (input.Locations is { } locations)
        {
            var active = department.ActiveLocations.Select(location => location.Id.Value).ToHashSet();
            foreach (var id in locations.Select(location => location.Id).OfType<Guid>())
            {
                if (!active.Remove(id))
                {
                    return new NotFoundError("Standort", id);
                }
            }

            removes |= active.Count > 0;
        }

        return removes && !currentUser.HasPermission(DepartmentPermissions.Delete)
            ? ForbiddenError.MissingPermission(DepartmentPermissions.Delete)
            : null;
    }

    /// <summary>
    /// Bringt Sparten und Standorte auf den Stand der Eingabe: Einträge mit Id werden geändert,
    /// solche ohne Id angelegt, nicht mehr genannte gelöscht. Eine Liste, die in der Eingabe
    /// ganz fehlt (<c>null</c>), bleibt unverändert. Vorher <see cref="CheckChildren"/> aufrufen.
    /// </summary>
    public static void ApplyChildren(Department department, DepartmentInput input, DateTimeOffset now, string actor)
    {
        if (input.Branches is { } branches)
        {
            var kept = branches.Select(branch => branch.Id).OfType<Guid>().ToHashSet();
            foreach (var removed in department.ActiveBranches.Where(branch => !kept.Contains(branch.Id.Value)).ToList())
            {
                department.RemoveBranch(removed.Id, now, actor);
            }

            foreach (var branch in branches)
            {
                if (branch.Id is { } id)
                {
                    department.ChangeBranch(DepartmentBranchId.From(id), branch.Number, branch.Name, branch.Notes);
                }
                else
                {
                    department.AddBranch(DepartmentBranchId.New(), branch.Number, branch.Name, branch.Notes);
                }
            }
        }

        if (input.Locations is { } locations)
        {
            var kept = locations.Select(location => location.Id).OfType<Guid>().ToHashSet();
            foreach (var removed in department.ActiveLocations.Where(location => !kept.Contains(location.Id.Value)).ToList())
            {
                department.RemoveLocation(removed.Id, now, actor);
            }

            foreach (var location in locations)
            {
                if (location.Id is { } id)
                {
                    department.ChangeLocation(DepartmentLocationId.From(id), location.Number, location.Abbreviation, location.Name, location.Notes);
                }
                else
                {
                    department.AddLocation(DepartmentLocationId.New(), location.Number, location.Abbreviation, location.Name, location.Notes);
                }
            }
        }
    }
}
