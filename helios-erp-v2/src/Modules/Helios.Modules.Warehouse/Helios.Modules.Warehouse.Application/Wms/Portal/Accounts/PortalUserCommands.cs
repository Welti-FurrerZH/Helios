using FluentValidation;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;

// ---------------------------------------------------------------------------
// «Mein Konto» und Benutzerverwaltung im Portal (Entwurf «WMS-Portal» 5.5, Routen 6.4)
// ---------------------------------------------------------------------------
//
// Ersatz der Aktionen 5 bis 10 des Originals (2.3): `Register` (AC:203-259), `UpdateUser` (AC:261-290),
// `GetUser` (AC:292-360), `GetUserList` (AC:362-430), `GetRole` (AC:432-490), `GetRolePermissionList` (AC:492-544).
// Jede Abfrage und jeder Befehl wirkt nur auf Konten des Lagerkunden des angemeldeten Kontos (WR-P23).

/// <summary>Felder eines Kontos beim Einladen und Ändern.</summary>
/// <param name="Email">Anmeldename und Mailadresse.</param>
/// <param name="Contact">Name, Adresse, Telefon, Mobile, Sprache (WR-P10, WR-P11).</param>
/// <param name="RoleId">Die Portalrolle.</param>
public sealed record PortalUserInput(string Email, PortalContactData Contact, Guid RoleId);

/// <summary>Ein Portalkonto.</summary>
public sealed record PortalUserDto(
    Guid Id,
    uint Version,
    string Email,
    PortalContactData Contact,
    Guid RoleId,
    string RoleName,
    PortalAccountStatus Status,
    DateTimeOffset? LastSignInAt,
    bool IsMainAccount);

/// <summary>Das eigene Konto («Mein Konto»).</summary>
public sealed record GetMyPortalAccount : IQuery<PortalUserDto>;

/// <summary>Ändert die eigenen Kontaktdaten (WR-P10); E-Mail und Rolle bleiben.</summary>
public sealed record UpdateMyPortalAccount(uint Version, PortalContactData Contact) : ICommand;

/// <summary>Die eigenen Funktionen für die Oberfläche (WR-P18).</summary>
public sealed record GetMyPortalPermissions : IQuery<IReadOnlyList<string>>;

/// <summary>Konten des eigenen Lagerkunden ohne Hauptkonto und ohne deaktivierte (WR-P12), geblättert.</summary>
public sealed record ListPortalUsers(int Page = 1, int PageSize = PortalAccountLimits.DefaultPageSize, string? Search = null)
    : IQuery<PagedResult<PortalUserDto>>;

/// <summary>Genau ein Konto des eigenen Lagerkunden (WR-P12, WF-P12).</summary>
public sealed record GetPortalUser(Guid Id) : IQuery<PortalUserDto>;

/// <summary>Lädt einen Benutzer ein (WR-P02, WR-P03); liefert die Id des neuen Kontos.</summary>
public sealed record InvitePortalUser(PortalUserInput Input) : ICommand<Guid>;

/// <summary>Ändert ein Konto des eigenen Lagerkunden (WR-P03, WR-P10).</summary>
public sealed record UpdatePortalUser(Guid Id, uint Version, PortalUserInput Input) : ICommand;

/// <summary>Sperrt ein Konto des eigenen Lagerkunden, nie das eigene und nie das Hauptkonto (WR-P09).</summary>
public sealed record LockPortalUser(Guid Id, uint Version) : ICommand;

/// <summary>Entsperrt ein Konto (WR-P09).</summary>
public sealed record UnlockPortalUser(Guid Id, uint Version) : ICommand;

/// <summary>Sendet die Einladung eines Kontos «eingeladen» erneut (5.5).</summary>
public sealed record ResendPortalInvitation(Guid Id) : ICommand;

/// <summary>Eine Portalrolle.</summary>
/// <param name="Id">Die Rolle.</param>
/// <param name="Number">Nummer, eindeutig im Mandanten.</param>
/// <param name="Name">Name.</param>
/// <param name="Description">Beschreibung.</param>
/// <param name="IsActive">Aktiv (WR-P20).</param>
/// <param name="Version">Versionsmarke für «Umbenennen» und «Deaktivieren» in der internen Maske.</param>
public sealed record PortalRoleDto(Guid Id, int Number, string Name, string Description, bool IsActive, uint Version = 0);

/// <summary>Die aktiven Portalrollen (Portal: Auswahl beim Einladen und Ändern).</summary>
public sealed record ListPortalRoles : IQuery<IReadOnlyList<PortalRoleDto>>;

/// <summary>Kontaktdaten eines Kontos (Spalten 3.2).</summary>
public sealed class PortalContactValidator : AbstractValidator<PortalContactData>
{
    public PortalContactValidator()
    {
        RuleFor(contact => contact.FirstName).MaximumLength(PortalAccountLimits.NameMaxLength)
            .WithMessage($"Der Vorname darf höchstens {PortalAccountLimits.NameMaxLength} Zeichen lang sein.");
        RuleFor(contact => contact.LastName).MaximumLength(PortalAccountLimits.NameMaxLength)
            .WithMessage($"Der Nachname darf höchstens {PortalAccountLimits.NameMaxLength} Zeichen lang sein.");
        RuleFor(contact => contact.Street).MaximumLength(PortalAccountLimits.StreetMaxLength)
            .WithMessage($"Die Adresse darf höchstens {PortalAccountLimits.StreetMaxLength} Zeichen lang sein.");
        RuleFor(contact => contact.Zip).MaximumLength(PortalAccountLimits.ZipMaxLength)
            .WithMessage($"Die PLZ darf höchstens {PortalAccountLimits.ZipMaxLength} Zeichen lang sein.");
        RuleFor(contact => contact.City).MaximumLength(PortalAccountLimits.CityMaxLength)
            .WithMessage($"Der Ort darf höchstens {PortalAccountLimits.CityMaxLength} Zeichen lang sein.");
        RuleFor(contact => contact.State).MaximumLength(PortalAccountLimits.StateMaxLength)
            .WithMessage($"Der Kanton darf höchstens {PortalAccountLimits.StateMaxLength} Zeichen lang sein.");
        RuleFor(contact => contact.Phone).MaximumLength(PortalAccountLimits.PhoneMaxLength)
            .WithMessage($"Das Telefon darf höchstens {PortalAccountLimits.PhoneMaxLength} Zeichen lang sein.");
        RuleFor(contact => contact.Mobile).MaximumLength(PortalAccountLimits.PhoneMaxLength)
            .WithMessage($"Das Mobile darf höchstens {PortalAccountLimits.PhoneMaxLength} Zeichen lang sein.");
        RuleFor(contact => contact.Language)
            .Must(language => string.IsNullOrWhiteSpace(language) || PortalAccountLimits.Languages.Contains(language.Trim().ToLowerInvariant()))
            .WithMessage("Die Sprache muss de, fr, it oder en sein.");
    }
}

/// <summary>Felder beim Einladen und Ändern.</summary>
public sealed class PortalUserInputValidator : AbstractValidator<PortalUserInput>
{
    public PortalUserInputValidator()
    {
        RuleFor(input => input.Email)
            .NotEmpty().WithMessage("Die E-Mail ist erforderlich.")
            .MaximumLength(PortalAccountLimits.EmailMaxLength).WithMessage($"Die E-Mail darf höchstens {PortalAccountLimits.EmailMaxLength} Zeichen lang sein.")
            .EmailAddress().WithMessage("Die E-Mail ist ungültig.");
        RuleFor(input => input.RoleId).NotEmpty().WithMessage("Die Rolle ist erforderlich.");
        RuleFor(input => input.Contact).NotNull().WithMessage("Die Kontaktdaten fehlen.").SetValidator(new PortalContactValidator());
    }
}

public sealed class UpdateMyPortalAccountValidator : AbstractValidator<UpdateMyPortalAccount>
{
    public UpdateMyPortalAccountValidator()
    {
        RuleFor(command => command.Contact).NotNull().WithMessage("Die Kontaktdaten fehlen.").SetValidator(new PortalContactValidator());
    }
}

public sealed class ListPortalUsersValidator : AbstractValidator<ListPortalUsers>
{
    public ListPortalUsersValidator()
    {
        RuleFor(query => query.Page).InclusiveBetween(1, PortalAccountLimits.MaxPage)
            .WithMessage($"Die Seite muss zwischen 1 und {PortalAccountLimits.MaxPage} liegen.");
        RuleFor(query => query.PageSize).InclusiveBetween(1, PortalAccountLimits.MaxPageSize)
            .WithMessage($"Die Seitengrösse muss zwischen 1 und {PortalAccountLimits.MaxPageSize} liegen.");
        RuleFor(query => query.Search).MaximumLength(PortalAccountLimits.SearchMaxLength)
            .WithMessage($"Der Suchtext darf höchstens {PortalAccountLimits.SearchMaxLength} Zeichen lang sein.");
    }
}

public sealed class GetPortalUserValidator : AbstractValidator<GetPortalUser>
{
    public GetPortalUserValidator()
    {
        RuleFor(query => query.Id).NotEmpty().WithMessage("Das Konto ist erforderlich.");
    }
}

public sealed class InvitePortalUserValidator : AbstractValidator<InvitePortalUser>
{
    public InvitePortalUserValidator()
    {
        RuleFor(command => command.Input).NotNull().WithMessage("Die Felder fehlen.").SetValidator(new PortalUserInputValidator());
    }
}

public sealed class UpdatePortalUserValidator : AbstractValidator<UpdatePortalUser>
{
    public UpdatePortalUserValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Das Konto ist erforderlich.");
        RuleFor(command => command.Input).NotNull().WithMessage("Die Felder fehlen.").SetValidator(new PortalUserInputValidator());
    }
}

public sealed class LockPortalUserValidator : AbstractValidator<LockPortalUser>
{
    public LockPortalUserValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Das Konto ist erforderlich.");
    }
}

public sealed class UnlockPortalUserValidator : AbstractValidator<UnlockPortalUser>
{
    public UnlockPortalUserValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Das Konto ist erforderlich.");
    }
}

public sealed class ResendPortalInvitationValidator : AbstractValidator<ResendPortalInvitation>
{
    public ResendPortalInvitationValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Das Konto ist erforderlich.");
    }
}
