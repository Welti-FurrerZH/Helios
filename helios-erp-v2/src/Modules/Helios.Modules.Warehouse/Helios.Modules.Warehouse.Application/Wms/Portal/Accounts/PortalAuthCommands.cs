using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;

// ---------------------------------------------------------------------------
// Anmeldung, Sitzung, Passwort und Einladung des Portals (Entwurf «WMS-Portal» 5.2 bis 5.4, Routen 6.4)
// ---------------------------------------------------------------------------
//
// Ersatz der Aktionen 1, 3 und 4 des Originals (2.3): `api/Authentication/Login` (AU:58-126),
// `api/Account/ForgotPassword` (AC:134-162), `api/Account/ResetPassword` (AC:164-201). Die Einladung ersetzt das
// Setzen des Passworts durch den Anlegenden (`api/Account/Register`, AC:203-259; WR-P02).

/// <summary>Angaben der laufenden Portal-Sitzung für die Oberfläche (ohne Token).</summary>
/// <param name="AccountId">Das Konto.</param>
/// <param name="Email">Anmeldename und Mailadresse.</param>
/// <param name="DisplayName">Vor- und Nachname, ersatzweise die E-Mail.</param>
/// <param name="Language">Sprache der Oberfläche (<c>de</c>, <c>fr</c>, <c>it</c>, <c>en</c>).</param>
/// <param name="ClientNumber">Nummer des Lagerkunden.</param>
/// <param name="ClientName">Name des Lagerkunden.</param>
/// <param name="Functions">Die freigegebenen Funktionen des Kontos (WR-P14), sortiert.</param>
/// <param name="ExpiresAt">Spätestes Ende der Sitzung ohne weitere Aktivität (WR-P07).</param>
public sealed record PortalSessionDto(
    Guid AccountId,
    string Email,
    string DisplayName,
    string Language,
    int ClientNumber,
    string ClientName,
    IReadOnlyList<string> Functions,
    DateTimeOffset ExpiresAt);

/// <summary>Ergebnis einer Anmeldung.</summary>
/// <param name="SessionToken">Das Sitzungs-Token. Geht ausschliesslich als Cookie an den Browser.</param>
/// <param name="Session">Angaben für die Oberfläche.</param>
public sealed record PortalSignInResult(string SessionToken, PortalSessionDto Session);

/// <summary>Anmelden mit E-Mail und Passwort (WR-P06; ersetzt <c>Login</c>, <c>LoginPost</c> und <c>/Token</c>).</summary>
public sealed record SignInPortal(string Email, string Password, string ClientAddress, string UserAgent) : ICommand<PortalSignInResult>;

/// <summary>Beendet die laufende Sitzung; gelingt auch ohne Sitzung.</summary>
public sealed record SignOutPortal : ICommand;

/// <summary>Angaben der laufenden Sitzung; zählt nicht als Aktivität.</summary>
public sealed record GetPortalSession : IQuery<PortalSessionDto>;

/// <summary>«Passwort vergessen»: antwortet immer gleich (WR-P08); eine Mail geht nur an ein passendes Konto.</summary>
public sealed record RequestPortalPasswordReset(string Email) : ICommand;

/// <summary>Setzt das Passwort mit dem Einmal-Link aus der Mail (WR-P04, WR-P05).</summary>
public sealed record ConfirmPortalPasswordReset(string Token, string NewPassword) : ICommand;

/// <summary>Angaben eines gültigen Einladungslinks für die Maske «Passwort festlegen».</summary>
/// <param name="MaskedEmail">Die E-Mail des Kontos, teilweise verdeckt.</param>
/// <param name="ExpiresAt">Ende der Gültigkeit des Links.</param>
/// <param name="PasswordMinLength">Mindestlänge des Passworts (WR-P05).</param>
public sealed record PortalInvitationDto(string MaskedEmail, DateTimeOffset ExpiresAt, int PasswordMinLength);

/// <summary>Prüft einen Einladungslink, ohne ihn zu verbrauchen.</summary>
public sealed record CheckPortalInvitation(string Token) : IQuery<PortalInvitationDto>;

/// <summary>Nimmt die Einladung an: Passwort setzen, Konto «aktiv», danach angemeldet (5.2).</summary>
public sealed record AcceptPortalInvitation(string Token, string NewPassword, string ClientAddress, string UserAgent)
    : ICommand<PortalSignInResult>;

/// <summary>Ändert das eigene Passwort; die laufende Sitzung bleibt, alle übrigen enden (5.4).</summary>
public sealed record ChangeMyPortalPassword(string CurrentPassword, string NewPassword) : ICommand;

/// <summary>
/// Prüft das Sitzungs-Token einer Anfrage (WR-P07): Sitzung, Konto, Lagerkunde und Rolle werden bei jeder Anfrage neu
/// gelesen (WR-P19). Gerufen vom Anmeldeschema «HeliosPortal», nicht über MediatR.
/// </summary>
public interface IPortalSessionAuthenticator
{
    /// <summary>Das angemeldete Konto oder <c>null</c> (Token ungültig, Sitzung abgelaufen oder Zugang entzogen).</summary>
    /// <param name="token">Das Token aus dem Cookie.</param>
    /// <param name="countAsActivity"><c>false</c> für die Abfrage der Sitzung durch die Oberfläche.</param>
    /// <param name="ct">Abbruchsignal.</param>
    Task<PortalPrincipal?> AuthenticateAsync(string token, bool countAsActivity, CancellationToken ct);
}

public sealed class SignInPortalValidator : AbstractValidator<SignInPortal>
{
    public SignInPortalValidator()
    {
        RuleFor(command => command.Email)
            .NotEmpty().WithMessage("Die E-Mail ist erforderlich.")
            .MaximumLength(PortalAccountLimits.EmailMaxLength).WithMessage($"Die E-Mail darf höchstens {PortalAccountLimits.EmailMaxLength} Zeichen lang sein.");
        RuleFor(command => command.Password)
            .NotEmpty().WithMessage("Das Passwort ist erforderlich.")
            .MaximumLength(PortalAccountLimits.PasswordMaxLength).WithMessage($"Das Passwort darf höchstens {PortalAccountLimits.PasswordMaxLength} Zeichen lang sein.");
    }
}

public sealed class RequestPortalPasswordResetValidator : AbstractValidator<RequestPortalPasswordReset>
{
    public RequestPortalPasswordResetValidator()
    {
        RuleFor(command => command.Email)
            .NotEmpty().WithMessage("Die E-Mail ist erforderlich.")
            .MaximumLength(PortalAccountLimits.EmailMaxLength).WithMessage($"Die E-Mail darf höchstens {PortalAccountLimits.EmailMaxLength} Zeichen lang sein.");
    }
}

public sealed class ConfirmPortalPasswordResetValidator : AbstractValidator<ConfirmPortalPasswordReset>
{
    public ConfirmPortalPasswordResetValidator()
    {
        RuleFor(command => command.Token)
            .NotEmpty().WithMessage("Der Link ist ungültig.")
            .MaximumLength(PortalAccountLimits.TokenMaxLength).WithMessage("Der Link ist ungültig.");
        RuleFor(command => command.NewPassword)
            .NotEmpty().WithMessage("Das neue Passwort ist erforderlich.")
            .MaximumLength(PortalAccountLimits.PasswordMaxLength).WithMessage($"Das Passwort darf höchstens {PortalAccountLimits.PasswordMaxLength} Zeichen lang sein.");
    }
}

public sealed class CheckPortalInvitationValidator : AbstractValidator<CheckPortalInvitation>
{
    public CheckPortalInvitationValidator()
    {
        RuleFor(query => query.Token)
            .NotEmpty().WithMessage("Der Link ist ungültig.")
            .MaximumLength(PortalAccountLimits.TokenMaxLength).WithMessage("Der Link ist ungültig.");
    }
}

public sealed class AcceptPortalInvitationValidator : AbstractValidator<AcceptPortalInvitation>
{
    public AcceptPortalInvitationValidator()
    {
        RuleFor(command => command.Token)
            .NotEmpty().WithMessage("Der Link ist ungültig.")
            .MaximumLength(PortalAccountLimits.TokenMaxLength).WithMessage("Der Link ist ungültig.");
        RuleFor(command => command.NewPassword)
            .NotEmpty().WithMessage("Das Passwort ist erforderlich.")
            .MaximumLength(PortalAccountLimits.PasswordMaxLength).WithMessage($"Das Passwort darf höchstens {PortalAccountLimits.PasswordMaxLength} Zeichen lang sein.");
    }
}

public sealed class ChangeMyPortalPasswordValidator : AbstractValidator<ChangeMyPortalPassword>
{
    public ChangeMyPortalPasswordValidator()
    {
        RuleFor(command => command.CurrentPassword)
            .NotEmpty().WithMessage("Das bisherige Passwort ist erforderlich.")
            .MaximumLength(PortalAccountLimits.PasswordMaxLength).WithMessage($"Das Passwort darf höchstens {PortalAccountLimits.PasswordMaxLength} Zeichen lang sein.");
        RuleFor(command => command.NewPassword)
            .NotEmpty().WithMessage("Das neue Passwort ist erforderlich.")
            .MaximumLength(PortalAccountLimits.PasswordMaxLength).WithMessage($"Das Passwort darf höchstens {PortalAccountLimits.PasswordMaxLength} Zeichen lang sein.");
    }
}
