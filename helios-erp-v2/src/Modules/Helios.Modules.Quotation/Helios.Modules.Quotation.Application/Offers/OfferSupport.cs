using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.Offers;

/// <summary>
/// Vorgaben für neue Offerten aus den Einstellungen <c>Helios:Quotation:DefaultConsultantUserLegacyId</c>
/// und <c>…:DefaultSalesUserLegacyId</c> (Entwurf 5.1; Register C-041 «einstellbare Vorgabe, leer = keine»).
/// </summary>
/// <remarks>
/// Das Modul trägt <see cref="None"/> ein; der Host ersetzt den Eintrag mit den Werten aus der
/// Konfiguration. Die Werte sind alte Benutzernummern; die Offerte ordnet sie über
/// <c>IOfferUserContext</c> einem Benutzer zu.
/// </remarks>
/// <param name="ConsultantUserLegacyId">Berater/Vermittler einer neuen Offerte; <c>null</c> = keiner.</param>
/// <param name="SalesUserLegacyId">Verkäufer einer neuen Offerte; <c>null</c> = keiner.</param>
public sealed record OfferCreationDefaults(int? ConsultantUserLegacyId, int? SalesUserLegacyId)
{
    /// <summary>Abschnitt der Konfiguration.</summary>
    public const string SectionName = "Helios:Quotation";

    /// <summary>Keine Vorgaben.</summary>
    public static OfferCreationDefaults None { get; } = new(null, null);
}

/// <summary>Meldungen der Maske «Offerte», die Validatoren und Tests gemeinsam verwenden.</summary>
public static class OfferMessages
{
    public const string ConsultantRequired = "Bitte einen Berater/Vermittler wählen.";
    public const string ClerkRequired = "Bitte einen Sachbearbeiter wählen.";
    public const string DepartmentRequired = "Bitte einen Bereich wählen.";
    public const string DateRequired = "Bitte das Datum der Offerte eingeben.";
    public const string EditionInvalid = "Die Version muss eine ganze Zahl ab 1 sein.";
    public const string LanguageInvalid = "Die Sprache muss Deutsch, Französisch, Italienisch oder Englisch sein.";
    public const string TypeInvalid = "Der Wert ist ungültig.";
    public const string StageDateOrder = "Das Datum bis darf nicht vor dem Datum von liegen.";
    public const string NoDepartment = "Ihrem Benutzer ist in dieser Firma kein Bereich zugeordnet. Eine Offerte legt dann ein Administrator an.";
    public const string DepartmentAdminOnly = "Den Bereich einer Offerte wählt nur ein Administrator.";
}

/// <summary>Prüft Kopf und Texte beim «Speichern». Die Feldnamen beginnen mit «Data.», z. B. «Data.Title».</summary>
public sealed class OfferDataValidator : AbstractValidator<OfferData>
{
    public OfferDataValidator()
    {
        RuleFor(data => data.EditionNumber).GreaterThanOrEqualTo(1).WithMessage(OfferMessages.EditionInvalid);
        RuleFor(data => data.OfferDate).NotEqual(default(DateOnly)).WithMessage(OfferMessages.DateRequired);
        RuleFor(data => data.DepartmentId).NotEqual(Guid.Empty).WithMessage(OfferMessages.DepartmentRequired);

        // «Sachbearbeiter» und «Berater/Vermittler» sind in der Maske Pflicht (Quotation.resolved.xml:1495-1497).
        RuleFor(data => data.ClerkUserId).Must(id => id is { } value && value != Guid.Empty).WithMessage(OfferMessages.ClerkRequired);
        RuleFor(data => data.ConsultantUserId).Must(id => id is { } value && value != Guid.Empty).WithMessage(OfferMessages.ConsultantRequired);
        RuleFor(data => data.Language).Must(language => Offer.NormalizeLanguage(language) is not null).WithMessage(OfferMessages.LanguageInvalid);

        RuleFor(data => data.Title).MaximumLength(Offer.TitleMaxLength);
        RuleFor(data => data.DeclineText).MaximumLength(Offer.DeclineTextMaxLength);
        RuleFor(data => data.ContactPerson1).MaximumLength(Offer.ContactPersonMaxLength);
        RuleFor(data => data.ContactPerson2).MaximumLength(Offer.ContactPersonMaxLength);
        RuleFor(data => data.ContactPhone1).MaximumLength(Offer.ContactPhoneMaxLength);
        RuleFor(data => data.ContactPhone2).MaximumLength(Offer.ContactPhoneMaxLength);
        RuleFor(data => data.ContactMobile).MaximumLength(Offer.ContactPhoneMaxLength);
        RuleFor(data => data.ContactFax).MaximumLength(Offer.ContactPhoneMaxLength);
        RuleFor(data => data.ContactEmail).MaximumLength(Offer.ContactEmailMaxLength);
        RuleFor(data => data.Reference).MaximumLength(Offer.ReferenceMaxLength);
        RuleFor(data => data.VolumeText).MaximumLength(Offer.LongTextMaxLength);
        RuleFor(data => data.ObjectText).MaximumLength(Offer.LongTextMaxLength);
        RuleFor(data => data.InternalNotes).MaximumLength(Offer.InternalNotesMaxLength);

        RuleFor(data => data.ContactTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OfferMessages.TypeInvalid);
        RuleFor(data => data.DeliveryTypeNumber).GreaterThanOrEqualTo(0).WithMessage(OfferMessages.TypeInvalid);
        RuleFor(data => data.PaymentTermNumber).GreaterThanOrEqualTo(0).WithMessage(OfferMessages.TypeInvalid);
        RuleFor(data => data.CleaningStatusNumber).GreaterThanOrEqualTo(0).WithMessage(OfferMessages.TypeInvalid);
        RuleFor(data => data.StatusNumber).GreaterThan(0).WithMessage(OfferMessages.TypeInvalid);
    }
}

/// <summary>Prüft die Angaben einer Etappe. Die Feldnamen beginnen mit «Data.».</summary>
public sealed class OfferStageDataValidator : AbstractValidator<OfferStageData>
{
    public OfferStageDataValidator()
    {
        RuleFor(data => data.Name).MaximumLength(OfferStage.NameMaxLength);
        RuleFor(data => data.DateTimeText).MaximumLength(OfferStage.DateTimeTextMaxLength);
        RuleFor(data => data.DateTo)
            .Must((data, to) => data.DateFrom is not { } from || to is not { } until || until >= from)
            .WithMessage(OfferMessages.StageDateOrder);
    }
}

/// <summary>Prüft die Angaben einer Etappenadresse. Die Feldnamen beginnen mit «Data.».</summary>
public sealed class OfferStageAddressDataValidator : AbstractValidator<OfferStageAddressData>
{
    public OfferStageAddressDataValidator()
    {
        RuleFor(data => data.TypeNumber).GreaterThanOrEqualTo(0).WithMessage(OfferMessages.TypeInvalid);
        RuleFor(data => data.CompanyName).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.Name).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.FirstName).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.Street1).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.Street2).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.Zip).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.City).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.Phone1).MaximumLength(OfferStageAddress.PhoneMaxLength);
        RuleFor(data => data.Phone2).MaximumLength(OfferStageAddress.PhoneMaxLength);
        RuleFor(data => data.Mobile).MaximumLength(OfferStageAddress.PhoneMaxLength);
        RuleFor(data => data.Floor).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.Distance).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.Elevator).MaximumLength(OfferStageAddress.TextMaxLength);
        RuleFor(data => data.Remarks).MaximumLength(OfferStageAddress.RemarksMaxLength);
    }
}

internal static class OfferSupport
{
    /// <summary>Name für Einträge, wenn kein Benutzer angemeldet ist (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static bool IsAdministrator(ICurrentUser currentUser) => currentUser.HasPermission(OfferPermissions.Administrator);

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static NotFoundError OfferNotFound(Guid id) => new("Offerte", id);

    public static NotFoundError StageNotFound(Guid id) => new("Etappe der Offerte", id);

    public static NotFoundError AddressNotFound(Guid id) => new("Adresse der Etappe", id);

    public static ConflictError OfferChanged() =>
        new("Die Offerte wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static ConflictError StageChanged() =>
        new("Die Etappe wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static ConflictError AddressChanged() =>
        new("Die Adresse wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>Ruft alle eingetragenen Neuberechnungen (Paket 2) auf; ohne Eintrag geschieht nichts.</summary>
    public static async Task RecalculateAsync(IEnumerable<IOfferRecalculator> recalculators, OfferId id, CancellationToken ct)
    {
        foreach (var recalculator in recalculators)
        {
            await recalculator.RecalculateAsync(id, ct).ConfigureAwait(false);
        }
    }
}
