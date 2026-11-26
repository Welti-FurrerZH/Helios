using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Application.Addresses;

/// <summary>Angaben einer Kontaktperson beim Anlegen und Ändern einer Adresse.</summary>
public sealed record AddressContactInput
{
    /// <summary>Id einer bestehenden Kontaktperson; leer für eine neue.</summary>
    public Guid? Id { get; init; }

    public Guid? SalutationId { get; init; }

    public string? Title { get; init; }

    public string? Name { get; init; }

    public string? FirstName { get; init; }

    public string? Phone { get; init; }

    public string? Mobile { get; init; }

    public string? Fax { get; init; }

    public string? Email { get; init; }

    public string? Department { get; init; }

    public string? Function { get; init; }

    public IReadOnlyList<Guid> CategoryTermIds { get; init; } = [];

    public bool IsActive { get; init; }

    public bool IsMainContact { get; init; }
}

/// <summary>
/// Angaben einer Adresse beim Anlegen und Ändern. Die Kontaktpersonen werden als Ganzes
/// übergeben: Eine bestehende Kontaktperson, die fehlt, wird gelöscht.
/// </summary>
public sealed record AddressInput
{
    public Guid? SalutationId { get; init; }

    public string? Title { get; init; }

    public string? Name { get; init; }

    public string? FirstName { get; init; }

    public string? ShortName { get; init; }

    public string? AddressLine1 { get; init; }

    public string? AddressLine2 { get; init; }

    public string? Street { get; init; }

    public string? HouseNumber { get; init; }

    public string? PostBox { get; init; }

    public string? AddressLine5 { get; init; }

    public string? Zip { get; init; }

    public string? City { get; init; }

    public Guid? CountryId { get; init; }

    /// <summary><c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>; leer gilt als Deutsch.</summary>
    public string? Language { get; init; }

    public string? Phone1 { get; init; }

    public string? Phone2 { get; init; }

    public string? Fax { get; init; }

    public string? Mobile { get; init; }

    public string? Email { get; init; }

    public string? Web { get; init; }

    public string? Remarks { get; init; }

    public bool IsActive { get; init; }

    public bool IsBusiness { get; init; }

    public bool IsCreditor { get; init; }

    public bool IsAgent { get; init; }

    public bool IsCleaningCompany { get; init; }

    public bool IsShippingCompany { get; init; }

    public bool IsAirline { get; init; }

    public bool IsExcludedFromTransfer { get; init; }

    public bool IsAddressCorrected { get; init; }

    // Die Listen dürfen in der Anfrage fehlen; ein ausdrückliches «null» gilt als leere Liste.
    public IReadOnlyList<Guid> CategoryTermIds { get; init; } = [];

    public IReadOnlyList<Guid> LineOfBusinessTermIds { get; init; } = [];

    public Guid? ResponsibleUserId { get; init; }

    public Guid? DepartmentId { get; init; }

    public IReadOnlyList<AddressContactInput> Contacts { get; init; } = [];
}

/// <summary>Meldungen, die Validierung und Oberfläche gemeinsam kennen.</summary>
public static class AddressRules
{
    public const string NameRequiredMessage = "Der Name ist erforderlich.";

    public const string ContactNameRequiredMessage = "Der Name der Kontaktperson ist erforderlich.";

    public const string LanguageMessage = "Die Sprache muss de, fr, it oder en sein.";

    public const string MainContactMessage = "Nur eine Kontaktperson kann «Hauptperson» sein.";

    public const string ActiveOnlyByAdministratorMessage =
        "Das Kennzeichen «Aktiv» einer Adresse darf nur ein Administrator ändern.";

    public const string ContactActiveOnlyByAdministratorMessage =
        "Das Kennzeichen «Aktiv» einer Kontaktperson darf nur ein Administrator ändern.";

    /// <summary>Vorgabe für «Aktiv» bei einer neuen Adresse und einer neuen Kontaktperson.</summary>
    public const bool DefaultIsActive = true;
}

/// <summary>Validierung der Kontaktperson.</summary>
public sealed class AddressContactInputValidator : AbstractValidator<AddressContactInput>
{
    public AddressContactInputValidator()
    {
        // Das Altsystem bezeichnet den Namen als Pflichtfeld, prüft ihn aber nicht.
        RuleFor(contact => contact.Name)
            .NotEmpty().WithMessage(AddressRules.ContactNameRequiredMessage)
            .MaximumLength(AddressContact.NameMaxLength);
        RuleFor(contact => contact.FirstName).MaximumLength(AddressContact.FirstNameMaxLength);
        RuleFor(contact => contact.Title).MaximumLength(AddressContact.TitleMaxLength);
        RuleFor(contact => contact.Phone).MaximumLength(AddressContact.PhoneMaxLength);
        RuleFor(contact => contact.Mobile).MaximumLength(AddressContact.PhoneMaxLength);
        RuleFor(contact => contact.Fax).MaximumLength(AddressContact.PhoneMaxLength);
        RuleFor(contact => contact.Email).MaximumLength(AddressContact.EmailMaxLength);
        RuleFor(contact => contact.Department).MaximumLength(AddressContact.DepartmentMaxLength);
        RuleFor(contact => contact.Function).MaximumLength(AddressContact.FunctionMaxLength);
    }
}

/// <summary>Validierung der Angaben, die Anlegen und Ändern gemeinsam haben.</summary>
public sealed class AddressInputValidator : AbstractValidator<AddressInput>
{
    public AddressInputValidator()
    {
        // Das Altsystem bezeichnet Name, Ort, Land und E-Mail als Pflichtfelder, prüft aber
        // keines. Verlangt wird hier der Name; die übrigen bleiben frei, weil viele bestehende
        // Adressen sie nicht tragen.
        RuleFor(input => input.Name)
            .NotEmpty().WithMessage(AddressRules.NameRequiredMessage)
            .MaximumLength(AddressEntry.NameMaxLength);
        RuleFor(input => input.FirstName).MaximumLength(AddressEntry.FirstNameMaxLength);
        RuleFor(input => input.Title).MaximumLength(AddressEntry.TitleMaxLength);
        RuleFor(input => input.ShortName).MaximumLength(AddressEntry.ShortNameMaxLength);
        RuleFor(input => input.AddressLine1).MaximumLength(AddressEntry.LineMaxLength);
        RuleFor(input => input.AddressLine2).MaximumLength(AddressEntry.LineMaxLength);
        RuleFor(input => input.Street).MaximumLength(AddressEntry.LineMaxLength);
        RuleFor(input => input.HouseNumber).MaximumLength(AddressEntry.HouseNumberMaxLength);
        RuleFor(input => input.PostBox).MaximumLength(AddressEntry.LineMaxLength);
        RuleFor(input => input.AddressLine5).MaximumLength(AddressEntry.LineMaxLength);
        RuleFor(input => input.Zip).MaximumLength(AddressEntry.ZipMaxLength);
        RuleFor(input => input.City).MaximumLength(AddressEntry.CityMaxLength);
        RuleFor(input => input.Phone1).MaximumLength(AddressEntry.PhoneMaxLength);
        RuleFor(input => input.Phone2).MaximumLength(AddressEntry.PhoneMaxLength);
        RuleFor(input => input.Fax).MaximumLength(AddressEntry.PhoneMaxLength);
        RuleFor(input => input.Mobile).MaximumLength(AddressEntry.PhoneMaxLength);
        RuleFor(input => input.Email).MaximumLength(AddressEntry.EmailMaxLength);
        RuleFor(input => input.Web).MaximumLength(AddressEntry.WebMaxLength);
        RuleFor(input => input.Remarks).MaximumLength(AddressEntry.RemarksMaxLength);

        RuleFor(input => input.Language)
            .Must(language => string.IsNullOrWhiteSpace(language) || LanguageCode.IsSupported(language))
            .WithMessage(AddressRules.LanguageMessage);

        RuleFor(input => input.Contacts)
            .Must(contacts => contacts is null || contacts.Count(contact => contact is { IsMainContact: true }) <= 1)
            .WithMessage(AddressRules.MainContactMessage);

        RuleForEach(input => input.Contacts).NotNull().SetValidator(new AddressContactInputValidator());
    }
}

internal static class AddressSupport
{
    /// <summary>Name für Audit-Einträge, wenn kein Benutzer angemeldet ist (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Die Suche und Auswahl von Adressen gehört zu den Masken, die auf Adressen verweisen
    /// (Kunde, Mitarbeiter, Offerte, Auftrag, Rechnung). Sie verlangt deshalb kein Recht auf die
    /// Maske «Adresse», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    /// <summary>Ob der Benutzer das Kennzeichen «Aktiv» ändern darf: nur ein Administrator.</summary>
    public static bool MayChangeActive(ICurrentUser currentUser) =>
        currentUser.HasPermission(AddressPermissions.Administrator);

    /// <summary>
    /// Die Angaben einer neuen Adresse für einen Benutzer, der kein Administrator ist: Für «Aktiv»
    /// der Adresse und aller Kontaktpersonen gilt die Vorgabe, gleichgültig, was die Eingabe mitbringt.
    /// </summary>
    public static AddressInput WithDefaultActive(AddressInput input) =>
        input with
        {
            IsActive = AddressRules.DefaultIsActive,
            Contacts = (input.Contacts ?? [])
                .Select(contact => contact is null ? contact! : contact with { IsActive = AddressRules.DefaultIsActive })
                .ToList(),
        };

    /// <summary>
    /// Prüft für einen Benutzer, der kein Administrator ist, dass die Eingabe «Aktiv» weder an der
    /// Adresse noch an einer bestehenden Kontaktperson ändert. Neue Kontaktpersonen erhalten die
    /// Vorgabe. Liefert die Angaben, die gespeichert werden dürfen.
    /// </summary>
    public static Result<AddressInput> KeepActive(AddressInput input, AddressEntry address)
    {
        if (input.IsActive != address.IsActive)
        {
            return Result.Fail<AddressInput>(new ForbiddenError(AddressRules.ActiveOnlyByAdministratorMessage));
        }

        var contacts = (input.Contacts ?? []).ToList();
        for (var index = 0; index < contacts.Count; index++)
        {
            var contact = contacts[index];
            if (contact is null)
            {
                continue;
            }

            if (contact.Id is { } id && id != Guid.Empty)
            {
                // Eine unbekannte Id lehnt danach die Domäne ab.
                var existing = address.ActiveContacts.FirstOrDefault(entry => entry.Id.Value == id);
                if (existing is not null && existing.IsActive != contact.IsActive)
                {
                    return Result.Fail<AddressInput>(new ForbiddenError(AddressRules.ContactActiveOnlyByAdministratorMessage));
                }
            }
            else
            {
                contacts[index] = contact with { IsActive = AddressRules.DefaultIsActive };
            }
        }

        return Result.Ok(input with { Contacts = contacts });
    }

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Adresse wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError AddressNotFound(Guid id) => new("Adresse", id);

    public static AddressData ToData(this AddressInput input) =>
        new()
        {
            SalutationId = ToSalutationId(input.SalutationId),
            Title = input.Title,
            Name = input.Name,
            FirstName = input.FirstName,
            ShortName = input.ShortName,
            AddressLine1 = input.AddressLine1,
            AddressLine2 = input.AddressLine2,
            Street = input.Street,
            HouseNumber = input.HouseNumber,
            PostBox = input.PostBox,
            AddressLine5 = input.AddressLine5,
            Zip = input.Zip,
            City = input.City,
            CountryId = input.CountryId is { } countryId && countryId != Guid.Empty ? CountryId.From(countryId) : null,
            Language = input.Language,
            Phone1 = input.Phone1,
            Phone2 = input.Phone2,
            Fax = input.Fax,
            Mobile = input.Mobile,
            Email = input.Email,
            Web = input.Web,
            Remarks = input.Remarks,
            IsActive = input.IsActive,
            IsBusiness = input.IsBusiness,
            IsCreditor = input.IsCreditor,
            IsAgent = input.IsAgent,
            IsCleaningCompany = input.IsCleaningCompany,
            IsShippingCompany = input.IsShippingCompany,
            IsAirline = input.IsAirline,
            IsExcludedFromTransfer = input.IsExcludedFromTransfer,
            IsAddressCorrected = input.IsAddressCorrected,
            CategoryTermIds = input.CategoryTermIds ?? [],
            LineOfBusinessTermIds = input.LineOfBusinessTermIds ?? [],
            ResponsibleUserId = input.ResponsibleUserId,
            DepartmentId = input.DepartmentId,
        };

    public static IReadOnlyList<AddressContactChange> ToContactChanges(this AddressInput input) =>
        (input.Contacts ?? [])
            .Select(contact => new AddressContactChange(
                contact.Id is { } id && id != Guid.Empty ? AddressContactId.From(id) : null,
                new AddressContactData
                {
                    SalutationId = ToSalutationId(contact.SalutationId),
                    Title = contact.Title,
                    Name = contact.Name,
                    FirstName = contact.FirstName,
                    Phone = contact.Phone,
                    Mobile = contact.Mobile,
                    Fax = contact.Fax,
                    Email = contact.Email,
                    Department = contact.Department,
                    Function = contact.Function,
                    CategoryTermIds = contact.CategoryTermIds ?? [],
                    IsActive = contact.IsActive,
                    IsMainContact = contact.IsMainContact,
                }))
            .ToList();

    /// <summary>
    /// Prüft, dass es Anrede, Land und Filterbegriffe gibt, auf die die Angaben verweisen, und
    /// dass jeder Begriff zur richtigen Gruppe gehört. Gelöschte Einträge sind zulässig: Eine
    /// bestehende Adresse behält ihren Verweis.
    /// </summary>
    public static async Task<Result> CheckReferencesAsync(
        AddressInput input,
        ISalutationRepository salutations,
        ICountryRepository countries,
        IFilterTermGroupRepository filterTerms,
        CancellationToken cancellationToken)
    {
        var contacts = input.Contacts ?? [];
        var errors = new List<IError>();

        // ---- Anrede -------------------------------------------------------------------
        if (HasValue(input.SalutationId) || contacts.Any(contact => HasValue(contact.SalutationId)))
        {
            var known = (await salutations.ListIncludingDeletedAsync(cancellationToken))
                .Select(salutation => salutation.Id.Value)
                .ToHashSet();

            if (HasValue(input.SalutationId) && !known.Contains(input.SalutationId!.Value))
            {
                errors.Add(new ValidationError("Data.SalutationId", "Die Anrede gibt es nicht."));
            }

            for (var index = 0; index < contacts.Count; index++)
            {
                if (HasValue(contacts[index].SalutationId) && !known.Contains(contacts[index].SalutationId!.Value))
                {
                    errors.Add(new ValidationError(ContactProperty(index, "SalutationId"), "Die Anrede der Kontaktperson gibt es nicht."));
                }
            }
        }

        // ---- Land ---------------------------------------------------------------------
        if (HasValue(input.CountryId)
            && await countries.FindIncludingDeletedAsync(CountryId.From(input.CountryId!.Value), cancellationToken) is null)
        {
            errors.Add(new ValidationError("Data.CountryId", "Das Land gibt es nicht."));
        }

        // ---- Filterbegriffe -----------------------------------------------------------
        var categoryIds = input.CategoryTermIds ?? [];
        var lineOfBusinessIds = input.LineOfBusinessTermIds ?? [];
        if (categoryIds.Count > 0 || lineOfBusinessIds.Count > 0 || contacts.Any(contact => contact.CategoryTermIds is { Count: > 0 }))
        {
            var groups = await filterTerms.ListIncludingDeletedAsync(cancellationToken);
            var knownCategories = TermIdsOf(groups, FilterTermGroup.CategoryNumber);
            var knownLinesOfBusiness = TermIdsOf(groups, FilterTermGroup.LineOfBusinessNumber);

            if (categoryIds.Any(id => !knownCategories.Contains(id)))
            {
                errors.Add(new ValidationError("Data.CategoryTermIds", "Eine Kategorie gibt es nicht."));
            }

            if (lineOfBusinessIds.Any(id => !knownLinesOfBusiness.Contains(id)))
            {
                errors.Add(new ValidationError("Data.LineOfBusinessTermIds", "Eine Branche gibt es nicht."));
            }

            for (var index = 0; index < contacts.Count; index++)
            {
                if ((contacts[index].CategoryTermIds ?? []).Any(id => !knownCategories.Contains(id)))
                {
                    errors.Add(new ValidationError(ContactProperty(index, "CategoryTermIds"), "Eine Kategorie der Kontaktperson gibt es nicht."));
                }
            }
        }

        return errors.Count == 0 ? Result.Ok() : Result.Fail(errors);
    }

    private static bool HasValue(Guid? id) => id is { } value && value != Guid.Empty;

    private static SalutationId? ToSalutationId(Guid? id) => HasValue(id) ? SalutationId.From(id!.Value) : null;

    private static string ContactProperty(int index, string name) =>
        $"Data.Contacts[{index.ToString(CultureInfo.InvariantCulture)}].{name}";

    private static HashSet<Guid> TermIdsOf(IReadOnlyList<FilterTermGroup> groups, int groupNumber) =>
        groups
            .Where(group => group.Number == groupNumber)
            .SelectMany(group => group.Terms)
            .Select(term => term.Id.Value)
            .ToHashSet();
}
