using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Companies;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Application.Companies;

// Hinweis zum Rückgabewert: Die Versionsmarke ändert sich erst beim Speichern, das nach dem
// Handler geschieht. Der Befehl gibt deshalb nichts zurück; der Aufrufer lädt die Firma danach
// neu (GetCompany) und erhält die gültige Marke.

/// <summary>
/// Ändert die Firma des angemeldeten Benutzers (Altsystem: Menü Speichern der Maske «Firma»).
/// </summary>
/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Eingaben beruhen.</param>
/// <param name="IsLoginAllowed">
/// «Anmeldung erlaubt». Eine Änderung dieses Werts verlangt das Kennzeichen «Administrator»:
/// ohne die Markierung kann sich in der Firma niemand mehr anmelden, auch der Aufrufer nicht.
/// </param>
/// <param name="Profile">Alle übrigen Angaben der Maske.</param>
public sealed record UpdateCompany(uint ExpectedVersion, bool IsLoginAllowed, CompanyProfile Profile) : ICommand;

public sealed class UpdateCompanyValidator : AbstractValidator<UpdateCompany>
{
    public UpdateCompanyValidator()
    {
        RuleFor(command => command.Profile).NotNull();

        // Die Feldnamen entsprechen denen der Anfrage, damit die Oberfläche die Meldung dem Feld zuordnen kann.
        When(command => command.Profile is not null, () =>
        {
            RuleFor(command => command.Profile.Name)
                .NotEmpty().WithMessage(CompanyRules.NameRequiredMessage)
                .MaximumLength(Company.NameMaxLength)
                .OverridePropertyName(nameof(CompanyProfile.Name));
            RuleFor(command => command.Profile.PostAccountNumber)
                .InclusiveBetween(0, Company.PostAccountNumberMax)
                .OverridePropertyName(nameof(CompanyProfile.PostAccountNumber));
            RuleFor(command => command.Profile.EsrRecordType)
                .InclusiveBetween(0, Company.EsrRecordTypeMax)
                .OverridePropertyName(nameof(CompanyProfile.EsrRecordType));

            MaxLength(command => command.Profile.Business, Company.BusinessMaxLength, nameof(CompanyProfile.Business));
            MaxLength(command => command.Profile.VatNumber, Company.VatNumberMaxLength, nameof(CompanyProfile.VatNumber));
            MaxLength(command => command.Profile.PostAccountDisplay, Company.PostAccountDisplayMaxLength, nameof(CompanyProfile.PostAccountDisplay));
            MaxLength(command => command.Profile.AdvertisementText, Company.AdvertisementTextMaxLength, nameof(CompanyProfile.AdvertisementText));
            MaxLength(command => command.Profile.RedPaperPrinter, Company.PrinterMaxLength, nameof(CompanyProfile.RedPaperPrinter));
            MaxLength(command => command.Profile.BluePaperPrinter, Company.PrinterMaxLength, nameof(CompanyProfile.BluePaperPrinter));
            MaxLength(command => command.Profile.InvoicePrinter, Company.PrinterMaxLength, nameof(CompanyProfile.InvoicePrinter));
            MaxLength(command => command.Profile.DocumentPath, Company.PathMaxLength, nameof(CompanyProfile.DocumentPath));
            MaxLength(command => command.Profile.TemplatePath, Company.PathMaxLength, nameof(CompanyProfile.TemplatePath));
            MaxLength(command => command.Profile.SavePath, Company.PathMaxLength, nameof(CompanyProfile.SavePath));
            MaxLength(command => command.Profile.ContactPerson, Company.ContactPersonMaxLength, nameof(CompanyProfile.ContactPerson));
            MaxLength(command => command.Profile.Street, Company.StreetMaxLength, nameof(CompanyProfile.Street));
            MaxLength(command => command.Profile.HouseNumber, Company.HouseNumberMaxLength, nameof(CompanyProfile.HouseNumber));
            MaxLength(command => command.Profile.PostalCode, Company.PostalCodeMaxLength, nameof(CompanyProfile.PostalCode));
            MaxLength(command => command.Profile.City, Company.CityMaxLength, nameof(CompanyProfile.City));
            MaxLength(command => command.Profile.State, Company.StateMaxLength, nameof(CompanyProfile.State));
            MaxLength(command => command.Profile.Phone, Company.PhoneMaxLength, nameof(CompanyProfile.Phone));
            MaxLength(command => command.Profile.Phone2, Company.PhoneMaxLength, nameof(CompanyProfile.Phone2));
            MaxLength(command => command.Profile.Mobile, Company.PhoneMaxLength, nameof(CompanyProfile.Mobile));
            MaxLength(command => command.Profile.Fax, Company.PhoneMaxLength, nameof(CompanyProfile.Fax));
            MaxLength(command => command.Profile.Email, Company.EmailMaxLength, nameof(CompanyProfile.Email));
            MaxLength(command => command.Profile.Website, Company.WebsiteMaxLength, nameof(CompanyProfile.Website));
        });
    }

    private void MaxLength(
        System.Linq.Expressions.Expression<Func<UpdateCompany, string?>> field,
        int maxLength,
        string propertyName) =>
        RuleFor(field).MaximumLength(maxLength).OverridePropertyName(propertyName);
}

public sealed class UpdateCompanyHandler(
    ICompanyRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateCompany>
{
    public async Task<Result> Handle(UpdateCompany command, CancellationToken cancellationToken)
    {
        var permission = CompanySupport.EnsurePermission(currentUser, CompanyPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (currentUser.TenantId is not { } companyId)
        {
            return Result.Fail(new UnauthorizedError());
        }

        var company = await repository.GetAsync(companyId, cancellationToken);
        if (company is null)
        {
            return Result.Fail(CompanySupport.CompanyNotFound(companyId.Value));
        }

        if (company.Version != command.ExpectedVersion)
        {
            return Result.Fail(CompanySupport.ChangedByAnotherUser());
        }

        // Wer die Markierung nicht ändert, braucht das Kennzeichen «Administrator» nicht.
        var loginAllowedChanges = company.IsLoginAllowed != command.IsLoginAllowed;
        if (loginAllowedChanges && !currentUser.HasPermission(SystemAdminPermissions.Administrator))
        {
            return Result.Fail(CompanySupport.LoginAllowedNeedsAdministrator());
        }

        try
        {
            // Prüft alle Angaben, bevor es etwas ändert; danach kann nichts mehr scheitern.
            company.ChangeProfile(command.Profile);
            company.SetLoginAllowed(command.IsLoginAllowed);

            repository.Update(company);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}
