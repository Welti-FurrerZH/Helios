namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>
/// Regelnamen der Datenprüfungen der Portal-Domäne (<c>BusinessRuleViolationException</c>, wie <c>WmsRuleNames</c>). Eine
/// falsche Eingabe fängt schon die Prüfung des Befehls ab (400); die Domäne sichert nur nach.
/// </summary>
public static class PortalRuleNames
{
    public const string TextTooLong = "wms.portal.text_too_long";
    public const string ValueRequired = "wms.portal.value_required";
    public const string ValueInvalid = "wms.portal.value_invalid";
    public const string EmailInvalid = "wms.portal.email_invalid";
    public const string LanguageInvalid = "wms.portal.language_invalid";
    public const string RecipientsInvalid = "wms.portal.recipients_invalid";
}

/// <summary>
/// Kurze Codes der Ablehnungen (Entwurf «Kundenportal» 8.2, <c>PortalErrors</c>); der volle Code lautet
/// <c>warehouse.wms.portal.&lt;Code&gt;</c>.
/// </summary>
public static class PortalResultCodes
{
    public const string SignInFailed = "sign_in_failed";
    public const string AccountLocked = "account_locked";
    public const string InvalidLink = "invalid_link";
    public const string PasswordRule = "password_rule";
    public const string FunctionMissing = "function_missing";
    public const string NotFound = "not_found";
    public const string RoleNotAssignable = "role_not_assignable";
    public const string MainAccountProtected = "main_account_protected";
    public const string OwnAccount = "own_account";
    public const string EmailTaken = "email_taken";
    public const string StatusInvalid = "status_invalid";
    public const string ItemNotFound = "item_not_found";
    public const string UploadTooLarge = "upload_too_large";
    public const string UploadType = "upload_type";
    public const string VersionConflict = "version_conflict";

    /// <summary>Eine Rolle mit aktiven Konten wird nicht deaktiviert (WR-P20; nicht in der Liste des Entwurfs).</summary>
    public const string RoleInUse = "role_in_use";

    /// <summary>Die Funktion steht nicht im Katalog 3.5 (nicht in der Liste des Entwurfs).</summary>
    public const string FunctionUnknown = "function_unknown";
}

/// <summary>
/// Ergebnis einer Regel des Portals ohne Wert: Erfolg oder Code, Regel und Meldung der Ablehnung. Die Domäne kennt
/// <c>FluentResults</c> nicht (Projekt ohne Paketverweis; Muster <c>WmsTrackingResult</c>); <c>PortalErrors.From</c> macht
/// daraus den Fehler der Anwendung.
/// </summary>
public readonly record struct PortalResult
{
    private readonly string? _code;
    private readonly string? _rule;
    private readonly string? _message;

    private PortalResult(string? code, string? rule, string? message)
    {
        _code = code;
        _rule = rule;
        _message = message;
    }

    /// <summary><c>true</c> ohne Ablehnung.</summary>
    public bool IsSuccess => _code is null;

    /// <summary><c>true</c> bei einer Ablehnung.</summary>
    public bool IsFailed => _code is not null;

    /// <summary>Kurzer Code der Ablehnung (<see cref="PortalResultCodes"/>); leer bei Erfolg.</summary>
    public string Code => _code ?? string.Empty;

    /// <summary>Regel des Entwurfs (z. B. <c>WR-P40</c>); leer bei Erfolg.</summary>
    public string Rule => _rule ?? string.Empty;

    /// <summary>Meldung der Ablehnung; leer bei Erfolg.</summary>
    public string Message => _message ?? string.Empty;

    /// <summary>Erfolg.</summary>
    public static PortalResult Ok() => default;

    /// <summary>Ablehnung.</summary>
    /// <param name="code">Kurzer Code (<see cref="PortalResultCodes"/>).</param>
    /// <param name="rule">Regel des Entwurfs.</param>
    /// <param name="message">Meldung.</param>
    public static PortalResult Fail(string code, string rule, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new PortalResult(code, rule, message);
    }
}
