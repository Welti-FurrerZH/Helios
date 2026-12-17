using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;

/// <summary>Grenzen der Konten und Anfragen (Spalten 3.2; WR-P05, WR-P08).</summary>
public static class PortalAccountLimits
{
    public const int EmailMaxLength = 254;
    public const int PasswordMaxLength = 128;
    public const int NameMaxLength = 100;
    public const int StreetMaxLength = 200;
    public const int ZipMaxLength = 15;
    public const int CityMaxLength = 100;
    public const int StateMaxLength = 100;
    public const int PhoneMaxLength = 50;
    public const int TokenMaxLength = 100;
    public const int SearchMaxLength = 100;
    public const int DefaultPageSize = 100;
    public const int MaxPageSize = 200;
    public const int MaxPage = 10_000;
    public const int DefaultEventsTake = 100;
    public const int MaxEventsTake = 500;
    public const int MaxAccountsPerClient = 1_000;
    public const int MaxPendingInvitations = 2_000;
    public const int ClientAddressMaxLength = 64;
    public const int UserAgentMaxLength = 300;
    public const int ActorMaxLength = 100;
    public const int DetailMaxLength = 200;

    /// <summary>Höchstens so viele Anfragen «Passwort vergessen» je Konto und Stunde (WR-P08).</summary>
    public const int PasswordResetRequestsPerHour = 3;

    /// <summary>
    /// Höchstens so viele Einladungen je Konto und Stunde über «Einladung erneut senden» im Portal (WR-P08; gezählt
    /// werden alle Einladungen des Kontos, auch die erste und die internen).
    /// </summary>
    public const int InvitationsPerHour = 3;

    /// <summary>Sprachen der Konten (Oberfläche und Mails).</summary>
    public static readonly IReadOnlySet<string> Languages = new HashSet<string>(StringComparer.Ordinal) { "de", "fr", "it", "en" };

    /// <summary>Sprache ohne Angabe.</summary>
    public const string DefaultLanguage = "de";
}

/// <summary>
/// Fehler der Anmeldung und der Konten. Die Codes und HTTP-Status kommen aus <see cref="PortalErrors"/> (WP1, 8.2); hier
/// stehen nur die Meldungen der Konten und die Fälle ohne eigenen Code dort.
/// </summary>
public static class PortalAccountErrors
{
    /// <summary>Code des falschen bisherigen Passworts (Prüffehler am Feld).</summary>
    public const string CurrentPasswordCode = PortalErrors.CodePrefix + "current_password";

    /// <summary>
    /// Eine Antwort für jedes Scheitern der Anmeldung: sie verrät weder, ob es das Konto gibt, noch ob es gesperrt ist oder
    /// das Portal des Lagerkunden geschlossen ist (WR-P06, WF-P06).
    /// </summary>
    public static UnauthorizedError SignInFailed() => PortalErrors.SignInFailed();

    public static BusinessRuleError InvalidLink() => PortalErrors.InvalidLink();

    /// <summary>Passwortregel verletzt (WR-P05); die Meldung nennt nie das Passwort.</summary>
    public static BusinessRuleError PasswordRule(string message) => PortalErrors.PasswordRule(message);

    public static ValidationError CurrentPasswordWrong() =>
        new(nameof(ChangeMyPortalPassword.CurrentPassword), "Das bisherige Passwort stimmt nicht.", code: CurrentPasswordCode);

    /// <summary>Zeitlich gesperrt nach Fehlversuchen (WR-P06): das bisherige Passwort wird weder geprüft noch gezählt.</summary>
    public static ValidationError CurrentPasswordLockedOut() =>
        new(
            nameof(ChangeMyPortalPassword.CurrentPassword),
            "Zu viele Fehlversuche. Das Passwort lässt sich erst nach Ablauf der Sperre ändern.",
            code: CurrentPasswordCode);

    /// <summary>Die Rolle hat Funktionen, die das eigene Konto nicht hat (WR-P03).</summary>
    public static ForbiddenError RoleNotAssignable() => PortalErrors.RoleNotAssignable();

    /// <summary>
    /// Das Zielkonto hat eine Rolle mit Funktionen, die das handelnde Konto nicht hat (WR-P03, WR-P09): im Portal weder
    /// ändern noch sperren, entsperren oder neu einladen (403 mit dem Code von <see cref="RoleNotAssignable"/>).
    /// </summary>
    public static Error AccountNotManageable() =>
        PortalErrors.From(PortalResult.Fail(
            PortalResultCodes.RoleNotAssignable,
            "WR-P03",
            "Dieses Konto hat mehr Funktionen als Ihr eigenes und lässt sich im Portal nicht ändern."));

    /// <summary>Zu viele Einladungen an dasselbe Konto in der letzten Stunde (WR-P08; 409).</summary>
    public static Error InvitationLimitReached() =>
        PortalErrors.From(PortalResult.Fail(
            PortalResultCodes.StatusInvalid,
            "WR-P08",
            "Die Einladung wurde in der letzten Stunde schon mehrmals gesendet. Bitte später erneut versuchen."));

    /// <summary>Die gewählte Rolle ist deaktiviert (WR-P20).</summary>
    public static Error RoleInactive() =>
        PortalErrors.From(PortalResult.Fail(PortalResultCodes.RoleNotAssignable, "WR-P20", "Die Rolle ist deaktiviert und kann nicht vergeben werden."));

    public static ConflictError MainAccountProtected() => PortalErrors.MainAccountProtected();

    public static ConflictError OwnAccount() => PortalErrors.OwnAccount();

    public static ConflictError EmailTaken() => PortalErrors.EmailTaken();

    /// <summary>Unzulässiger Zustand eines Kontos (WR-P13; 409 wie die übrigen Regeln, WR-P58).</summary>
    public static Error StatusInvalid(string message) =>
        PortalErrors.From(PortalResult.Fail(PortalResultCodes.StatusInvalid, "WR-P13", message));

    public static ConflictError VersionConflict() => PortalErrors.VersionConflict();

    public static NotFoundError AccountNotFound(Guid id) => PortalErrors.NotFound("Portalkonto", id);

    public static NotFoundError RoleNotFound(Guid id) => PortalErrors.NotFound("Portalrolle", id);

    public static NotFoundError ClientNotFound(Guid id) => new("Lagerkunde", id);
}

/// <summary>Gemeinsame Schritte der Handler von Anmeldung, Konten und Rechten.</summary>
public static class PortalAccountSupport
{
    /// <summary>Höchstens so oft schreibt eine Sitzung ihre letzte Aktivität (wie die interne Sitzung).</summary>
    public static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(1);

    public static TimeSpan IdleTimeout(PortalSettings settings) => TimeSpan.FromMinutes(Math.Max(1, settings.SessionIdleMinutes));

    public static TimeSpan AbsoluteLifetime(PortalSettings settings) => TimeSpan.FromHours(Math.Max(1, settings.SessionAbsoluteHours));

    public static TimeSpan LockoutDuration(PortalSettings settings) => TimeSpan.FromMinutes(Math.Max(1, settings.LockoutMinutes));

    public static int MaxFailedSignIns(PortalSettings settings) => Math.Max(1, settings.MaxFailedSignIns);

    public static PortalTokenLifetimes TokenLifetimes(PortalSettings settings) => new(
        TimeSpan.FromHours(Math.Max(1, settings.InvitationHours)),
        TimeSpan.FromMinutes(Math.Max(1, settings.PasswordResetMinutes)));

    /// <summary>Ergebnis einer Regel der Domäne als Ergebnis der Anwendung.</summary>
    public static Result ToResult(PortalResult result) => result.IsSuccess ? Result.Ok() : Result.Fail(PortalErrors.From(result));

    /// <summary>Kürzt einen Text auf die Länge der Spalte; leer bleibt leer.</summary>
    public static string Clip(string? value, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    /// <summary>Vor- und Nachname, ersatzweise die E-Mail.</summary>
    public static string DisplayName(PortalContactData contact, string email)
    {
        var name = string.Join(' ', new[] { contact.FirstName, contact.LastName }.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part.Trim()));
        return name.Length > 0 ? name : email;
    }

    /// <summary>
    /// Verdeckt eine E-Mail für die Seite «Passwort festlegen»: die ersten zwei Zeichen vor dem «@», das erste Zeichen
    /// der Domain und die Endung bleiben sichtbar.
    /// </summary>
    public static string MaskEmail(string email)
    {
        var text = (email ?? string.Empty).Trim();
        var at = text.LastIndexOf('@');
        if (at <= 0 || at == text.Length - 1)
        {
            return "***";
        }

        var local = text[..at];
        var domain = text[(at + 1)..];
        var dot = domain.LastIndexOf('.');
        var maskedLocal = local[..Math.Min(2, local.Length)] + "***";
        var maskedDomain = dot > 0
            ? domain[..1] + "***" + domain[dot..]
            : domain[..1] + "***";
        return maskedLocal + "@" + maskedDomain;
    }

    /// <summary>Sortierte Liste der Funktionen.</summary>
    public static IReadOnlyList<string> Sorted(IEnumerable<string> functions) =>
        functions.OrderBy(function => function, StringComparer.Ordinal).ToList();

    /// <summary>Ein Ereignis des Protokolls (nur Codes und Nummern im Detail, WR-P61).</summary>
    public static PortalEvent Event(
        Guid tenantId,
        Guid? wmsClientId,
        PortalAccountId? accountId,
        string kind,
        DateTimeOffset at,
        string actor,
        Guid? subjectId = null,
        string? detail = null) =>
        PortalEvent.Create(tenantId, wmsClientId, accountId, kind, at, actor, subjectId, detail);

    /// <summary>Beendet alle offenen Sitzungen eines Kontos, auf Wunsch ausser einer (WR-P07).</summary>
    public static async Task<int> EndSessionsAsync(
        IPortalAccountStore store,
        Guid tenantId,
        PortalAccountId accountId,
        DateTimeOffset now,
        string reason,
        CancellationToken ct,
        PortalSessionId? keep = null)
    {
        var sessions = await store.ListOpenSessionsAsync(tenantId, accountId, ct).ConfigureAwait(false);
        var ended = 0;
        foreach (var session in sessions.Where(session => keep is null || session.Id != keep.Value))
        {
            session.End(now, reason);
            ended++;
        }

        return ended;
    }

    /// <summary>Widerruft die offenen Einmal-Links eines Kontos; ohne Zweck alle (WR-P04, WR-P09).</summary>
    public static async Task RevokeTokensAsync(
        IPortalAccountStore store,
        Guid tenantId,
        PortalAccountId accountId,
        PortalTokenPurpose? purpose,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var tokens = await store.ListOpenTokensAsync(tenantId, accountId, purpose, ct).ConfigureAwait(false);

        // Ein eben benutzter Link steht in der Datenbank noch offen; er bleibt «benutzt».
        foreach (var token in tokens.Where(token => token.UsedAt is null && token.RevokedAt is null))
        {
            token.Revoke(now);
        }
    }

    /// <summary>Bricht noch nicht gesendete Mails «Einladung» und «Passwort» eines Kontos oder Lagerkunden ab (3.6).</summary>
    public static async Task CancelAccountNotificationsAsync(
        IPortalAccountStore store,
        Guid tenantId,
        Guid wmsClientId,
        PortalAccountId? accountId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var notifications = await store.ListOpenAccountNotificationsAsync(tenantId, wmsClientId, accountId, ct).ConfigureAwait(false);
        foreach (var notification in notifications)
        {
            notification.Cancel(now);
        }
    }

    /// <summary>Konto mit Rollenname für Portal und interne Maske.</summary>
    public static PortalUserDto ToUserDto(PortalAccount account, string roleName) => new(
        account.Id.Value,
        account.Version,
        account.Email,
        account.Contact,
        account.RoleId.Value,
        roleName,
        account.Status,
        account.LastSignInAt,
        account.IsMainAccount);

    /// <summary>Rolle für Listen und Auswahl.</summary>
    public static PortalRoleDto ToRoleDto(PortalRole role) => new(role.Id.Value, role.Number, role.Name, role.Description, role.IsActive, role.Version);

    /// <summary>Kontaktdaten bereinigt: getrimmt, Sprache klein, ohne Angabe Deutsch.</summary>
    public static PortalContactData Clean(PortalContactData? contact)
    {
        var data = contact ?? new PortalContactData(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, PortalAccountLimits.DefaultLanguage);
        var language = (data.Language ?? string.Empty).Trim().ToLowerInvariant();
        return new PortalContactData(
            (data.FirstName ?? string.Empty).Trim(),
            (data.LastName ?? string.Empty).Trim(),
            (data.Street ?? string.Empty).Trim(),
            (data.Zip ?? string.Empty).Trim(),
            (data.City ?? string.Empty).Trim(),
            (data.State ?? string.Empty).Trim(),
            (data.Phone ?? string.Empty).Trim(),
            (data.Mobile ?? string.Empty).Trim(),
            language.Length == 0 ? PortalAccountLimits.DefaultLanguage : language);
    }
}
