using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>Zustand eines Portalkontos (Entwurf «Kundenportal» 3.6).</summary>
public enum PortalAccountStatus
{
    /// <summary>Angelegt, noch kein Passwort; wartet auf die Einladung (WR-P02).</summary>
    Invited = 1,

    /// <summary>Passwort über den Einladungslink gesetzt.</summary>
    Active = 2,

    /// <summary>Von Hand gesperrt (WR-P09); die zeitliche Sperre nach Fehlversuchen ist kein Zustand (WR-P06).</summary>
    Locked = 3,

    /// <summary>Endgültig ausser Betrieb; nur intern wieder aktivierbar (WR-P13).</summary>
    Deactivated = 4,
}

/// <summary>Zweck eines Einmal-Links (WR-P04).</summary>
public enum PortalTokenPurpose
{
    Invitation = 1,
    PasswordReset = 2,
}

/// <summary>Art einer Benachrichtigung der Ausgangsliste (3.2, E-P5).</summary>
public enum PortalNotificationKind
{
    /// <summary>Bestätigung mit PDF an den Lagerkunden (WR-P50 a).</summary>
    Confirmation = 1,

    /// <summary>Hinweis an die Disposition (WR-P50 b).</summary>
    DispositionNotice = 2,

    /// <summary>Löschmeldung (WR-P51).</summary>
    DeletionNotice = 3,

    /// <summary>Einladung mit Einmal-Link (WR-P57).</summary>
    Invitation = 4,

    /// <summary>Passwort zurücksetzen mit Einmal-Link (WR-P08, WR-P57).</summary>
    PasswordReset = 5,

    /// <summary>Hinweis «Passwort geändert» an das Konto (WR-P57).</summary>
    PasswordChanged = 6,
}

/// <summary>
/// Variante der Auftragsmails (WR-P52); nur für die Arten 1 bis 3. Die Wahl nach Status und «neu» trifft
/// <c>PortalNotificationVariants.For</c>.
/// </summary>
public enum PortalNotificationVariant
{
    New = 1,
    Change = 2,

    /// <summary>Auftragsstatus 14 beim Erfassen (WF-P05 berichtigt).</summary>
    Reservation = 3,

    /// <summary>
    /// Auftragsstatus 14 beim Ändern: Hinweis wie «Reservation», Bestätigung «Anpassung Reservation Bestätigung …» mit
    /// Datei «Aenderungsbestaetigung» (im Original <c>blnUpd</c> und Status 14 zugleich, BL:1103-1111, :1172-1180).
    /// </summary>
    ReservationChange = 4,
}

/// <summary>Stand einer Benachrichtigung (3.6).</summary>
public enum PortalNotificationStatus
{
    Pending = 1,
    Sent = 2,
    Failed = 3,
    Cancelled = 4,
}

/// <summary>Gültigkeit der Einmal-Links (WR-P04; Einstellungen <c>InvitationHours</c>, <c>PasswordResetMinutes</c>).</summary>
/// <param name="Invitation">Gültigkeit einer Einladung (Vorgabe 72 Stunden).</param>
/// <param name="PasswordReset">Gültigkeit eines Links «Passwort zurücksetzen» (Vorgabe 60 Minuten).</param>
public sealed record PortalTokenLifetimes(TimeSpan Invitation, TimeSpan PasswordReset)
{
    /// <summary>Die Vorgaben des Entwurfs (72 Stunden, 60 Minuten).</summary>
    public static PortalTokenLifetimes Default { get; } = new(TimeSpan.FromHours(72), TimeSpan.FromMinutes(60));
}

/// <summary>Spaltenlängen und Grenzen des Kundenportals (Entwurf «Kundenportal» 3.2).</summary>
public static class PortalLimits
{
    public const int EmailMaxLength = 254;
    public const int PersonNameMaxLength = 100;
    public const int StreetMaxLength = 200;
    public const int ZipMaxLength = 15;
    public const int CityMaxLength = 100;
    public const int StateMaxLength = 100;
    public const int PhoneMaxLength = 50;
    public const int LanguageLength = 2;
    public const int PasswordHashMaxLength = 400;
    public const int ActorMaxLength = 100;
    public const int LegacyIdentityIdMaxLength = 128;
    public const int RoleNameMaxLength = 50;
    public const int FunctionMaxLength = 40;

    /// <summary>SHA-256 in Hexadezimalschreibweise (<c>SessionTokens.Hash</c>).</summary>
    public const int TokenHashLength = 64;

    public const int EndReasonMaxLength = 50;
    public const int ClientAddressMaxLength = 64;
    public const int UserAgentMaxLength = 300;
    public const int EventKindMaxLength = 40;
    public const int EventDetailMaxLength = 200;
    public const int AddressShortNameMaxLength = 100;
    public const int AddressNameMaxLength = 200;
    public const int AddressFirstNameMaxLength = 100;
    public const int AddressLineMaxLength = 200;
    public const int BuildingCodeMaxLength = 100;
    public const int WebMaxLength = 200;
    public const int RecipientsMaxLength = 1000;

    /// <summary>Höchstens so viele Adressen für die Bestätigung (3.2, <c>strOtherPagesTray</c>).</summary>
    public const int MaxRecipients = 5;

    public const int LastErrorMaxLength = 100;

    /// <summary>Kürzestes Passwort, das die Einstellung zulässt (WR-P05).</summary>
    public const int PasswordMinLength = 12;

    /// <summary>Längstes Passwort (WR-P05).</summary>
    public const int PasswordMaxLength = 128;

    /// <summary>Höchstens so viele Versand-Versuche, danach «fehlgeschlagen» (WR-P55: sofort und fünf Wiederholungen).</summary>
    public const int MaxNotificationAttempts = 6;
}

/// <summary>Arten der Einträge in <c>wms_portal_events</c> (3.2, WR-P61).</summary>
public static class PortalEventKinds
{
    public const string SignIn = "sign_in";
    public const string SignInFailed = "sign_in_failed";
    public const string LockedOut = "locked_out";
    public const string Invited = "invited";
    public const string PasswordSet = "password_set";
    public const string PasswordResetRequested = "password_reset_requested";
    public const string AccountChanged = "account_changed";
    public const string AccountLocked = "account_locked";
    public const string AccountUnlocked = "account_unlocked";
    public const string AccountDeactivated = "account_deactivated";
    public const string PermissionsChanged = "permissions_changed";
    public const string OrderCreated = "order_created";
    public const string OrderChanged = "order_changed";
    public const string OrderDeleted = "order_deleted";
    public const string NotificationFailed = "notification_failed";

    /// <summary>Die Arten des Entwurfs (3.2).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        SignIn, SignInFailed, LockedOut, Invited, PasswordSet, PasswordResetRequested, AccountChanged, AccountLocked,
        AccountUnlocked, AccountDeactivated, PermissionsChanged, OrderCreated, OrderChanged, OrderDeleted, NotificationFailed,
    ];

    /// <summary>Form einer Art: Kleinbuchstaben, Ziffern und «_», höchstens 40 Zeichen.</summary>
    public static bool HasValidFormat(string? kind) =>
        kind is { Length: > 0 and <= PortalLimits.EventKindMaxLength }
        && kind.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_');
}

/// <summary>Gründe, aus denen eine Portalsitzung endet (3.2, WR-P07).</summary>
public static class PortalSessionEndReasons
{
    public const string SignedOut = "signed_out";
    public const string Expired = "expired";
    public const string PasswordChanged = "password_changed";
    public const string AccessRevoked = "access_revoked";
    public const string AccountChanged = "account_changed";
}

/// <summary>Namen der Handelnden in Protokoll und Links (3.2: Benutzername, <c>portal:&lt;Konto-Id&gt;</c>, <c>system:&lt;Dienst&gt;</c>).</summary>
public static class PortalActors
{
    public const string PortalPrefix = "portal:";
    public const string SystemPrefix = "system:";

    /// <summary>Ein Portalkonto als Handelnder.</summary>
    public static string ForAccount(PortalAccountId accountId) => PortalPrefix + accountId.Value.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>Ein Hintergrunddienst als Handelnder.</summary>
    public static string ForService(string service) => SystemPrefix + PortalText.Clean(service);
}

/// <summary>Kurze Texthilfen der Portal-Domäne (wie <see cref="WmsValues"/>, mit eigenen Regelnamen).</summary>
public static class PortalText
{
    /// <summary>Getrimmter Text; <c>null</c> wird leer.</summary>
    public static string Clean(string? value) => (value ?? string.Empty).Trim();

    /// <summary>Getrimmter Text, gekürzt auf <paramref name="maxLength"/> Zeichen (Protokoll, Herkunft einer Sitzung).</summary>
    public static string Shorten(string? value, int maxLength)
    {
        var text = Clean(value);
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    /// <summary>Getrimmter Text; zu lang ergibt die Regel <see cref="PortalRuleNames.TextTooLong"/>.</summary>
    public static string Limit(string? value, int maxLength, string field)
    {
        var text = Clean(value);
        if (text.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                PortalRuleNames.TextTooLong,
                string.Create(CultureInfo.InvariantCulture, $"«{field}» darf höchstens {maxLength} Zeichen lang sein."));
        }

        return text;
    }

    /// <summary>Getrimmter Pflichttext.</summary>
    public static string Required(string? value, int maxLength, string field)
    {
        var text = Limit(value, maxLength, field);
        return text.Length > 0
            ? text
            : throw new BusinessRuleViolationException(PortalRuleNames.ValueRequired, $"Bitte «{field}» eingeben.");
    }

    /// <summary>
    /// Prüft eine E-Mail-Adresse in der einfachen Form <c>lokal@domäne.tld</c>: kein Leerraum, genau ein «@», Domäne mit
    /// Punkt, höchstens 254 Zeichen. Keine Anzeigenamen (<c>Name &lt;…&gt;</c>), keine Liste.
    /// </summary>
    public static bool IsEmail(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > PortalLimits.EmailMaxLength)
        {
            return false;
        }

        var at = value.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at != value.LastIndexOf('@') || at > 64)
        {
            return false;
        }

        var domain = value[(at + 1)..];
        return domain.Length >= 3
            && domain.Contains('.', StringComparison.Ordinal)
            && !domain.StartsWith('.')
            && !domain.EndsWith('.')
            && !domain.Contains("..", StringComparison.Ordinal)
            && !value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || character is '<' or '>' or ',' or ';' or '"');
    }

    /// <summary>Getrimmte, geprüfte E-Mail-Adresse (Pflicht).</summary>
    public static string Email(string? value, string field)
    {
        var text = Required(value, PortalLimits.EmailMaxLength, field);
        return IsEmail(text)
            ? text
            : throw new BusinessRuleViolationException(PortalRuleNames.EmailInvalid, $"«{field}» ist keine gültige E-Mail-Adresse.");
    }

    /// <summary>Getrimmte, geprüfte E-Mail-Adresse; leer bleibt leer.</summary>
    public static string OptionalEmail(string? value, string field)
    {
        var text = Limit(value, PortalLimits.EmailMaxLength, field);
        return text.Length == 0 || IsEmail(text)
            ? text
            : throw new BusinessRuleViolationException(PortalRuleNames.EmailInvalid, $"«{field}» ist keine gültige E-Mail-Adresse.");
    }

    /// <summary>Sprache des Kontos (<see cref="WmsValues.Languages"/>); leer ergibt Deutsch.</summary>
    public static string Language(string? value)
    {
        var text = Clean(value).ToLowerInvariant();
        if (text.Length == 0)
        {
            return WmsValues.DefaultLanguage;
        }

        return WmsValues.Languages.Contains(text)
            ? text
            : throw new BusinessRuleViolationException(PortalRuleNames.LanguageInvalid, "Die Sprache ist nicht bekannt (de, fr, it, en).");
    }
}
