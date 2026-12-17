using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Common;

/// <summary>
/// Fehler des Kundenportals mit Codes <c>warehouse.wms.portal.&lt;…&gt;</c> (Entwurf «Kundenportal» 8.2). Der HTTP-Status folgt
/// dem Fehlertyp (WR-P58): 401 nicht angemeldet, 403 Funktion fehlt, 404 unbekannt oder fremd, 409 Regel oder
/// Versionskonflikt, 422 Prüffehler. Wo der Typ keinen eigenen Code zulässt (401, 403, 404), steht der Portal-Code im
/// Metadatum <c>code</c>; bei allen steht er im Metadatum <c>rule</c>, das die Antwort weitergibt.
/// </summary>
public static class PortalErrors
{
    /// <summary>Anfang aller Codes.</summary>
    public const string CodePrefix = "warehouse.wms.portal.";

    /// <summary>Kurzname des Ports der Typen.</summary>
    public const string TypeDirectoryPort = "portal_type_directory";

    /// <summary>Kurzname des Ports der Mitarbeitenden.</summary>
    public const string StaffDirectoryPort = "portal_staff_directory";

    /// <summary>Kurzname des Ports der Länder.</summary>
    public const string CountryDirectoryPort = "portal_country_directory";

    /// <summary>Regel der Grösse des ganzen Anfragekörpers (WR-P60); Datei zu gross ist WR-P45.</summary>
    public const string RequestSizeRule = "WR-P60";

    /// <summary>Voller Code zum kurzen Code (<see cref="PortalResultCodes"/>).</summary>
    public static string Code(string shortCode) => CodePrefix + shortCode;

    /// <summary>Anmeldung abgelehnt; verrät nicht, ob es das Konto gibt (WR-P06).</summary>
    public static UnauthorizedError SignInFailed() =>
        Tag(new UnauthorizedError("Anmeldung fehlgeschlagen. Bitte E-Mail und Passwort prüfen."), PortalResultCodes.SignInFailed);

    /// <summary>Zeitlich gesperrt nach Fehlversuchen (WR-P06).</summary>
    public static UnauthorizedError AccountLocked() =>
        Tag(new UnauthorizedError("Die Anmeldung ist vorübergehend gesperrt. Bitte später erneut versuchen."), PortalResultCodes.AccountLocked);

    /// <summary>Keine gültige Portalsitzung.</summary>
    public static UnauthorizedError NotSignedIn() =>
        Tag(new UnauthorizedError("Bitte im Portal anmelden."), PortalResultCodes.SignInFailed);

    /// <summary>Einmal-Link ungültig, benutzt, widerrufen oder abgelaufen (WR-P04).</summary>
    public static BusinessRuleError InvalidLink() =>
        Rule(PortalResultCodes.InvalidLink, "WR-P04", "Der Link ist ungültig oder abgelaufen. Bitte einen neuen Link anfordern.");

    /// <summary>Passwortregel verletzt (WR-P05); die Meldung nennt nie das Passwort.</summary>
    public static BusinessRuleError PasswordRule(string message) =>
        Rule(PortalResultCodes.PasswordRule, "WR-P05", message);

    /// <summary>Funktion für Lagerkunde und Rolle nicht freigegeben (WR-P14).</summary>
    public static ForbiddenError FunctionMissing(string function)
    {
        var error = new ForbiddenError("Diese Funktion ist für Ihr Konto nicht freigegeben.");
        error.WithMetadata("function", function ?? string.Empty);
        return Tag(error, PortalResultCodes.FunctionMissing);
    }

    /// <summary>Unbekannt oder fremd, ohne Unterschied (WR-P23).</summary>
    public static NotFoundError NotFound(string entity, Guid id) =>
        Tag(new NotFoundError(entity, id), PortalResultCodes.NotFound);

    /// <summary>Die Rolle hat Funktionen, die das handelnde Konto nicht hat (WR-P03).</summary>
    public static ForbiddenError RoleNotAssignable() =>
        Tag(new ForbiddenError("Diese Rolle kann nicht vergeben werden."), PortalResultCodes.RoleNotAssignable);

    /// <summary>Das Hauptkonto ist im Portal nicht sperr- oder änderbar (WR-P09, WR-P12).</summary>
    public static ConflictError MainAccountProtected() =>
        Conflict(PortalResultCodes.MainAccountProtected, "WR-P09", "Das Hauptkonto lässt sich im Portal nicht ändern.");

    /// <summary>Das eigene Konto ist für diese Aktion ausgeschlossen (WR-P03, WR-P09).</summary>
    public static ConflictError OwnAccount() =>
        Conflict(PortalResultCodes.OwnAccount, "WR-P09", "Diese Aktion ist für das eigene Konto nicht möglich.");

    /// <summary>Die E-Mail gehört schon einem Konto (WR-P01).</summary>
    public static ConflictError EmailTaken() =>
        Conflict(PortalResultCodes.EmailTaken, "WR-P01", "Für diese E-Mail-Adresse besteht bereits ein Konto.");

    /// <summary>Unzulässiger Auftragsstatus (WR-P40, 422).</summary>
    public static BusinessRuleError StatusInvalid(string message) =>
        Rule(PortalResultCodes.StatusInvalid, "WR-P40", message);

    /// <summary>Artikel einer Position unbekannt oder fremd (WR-P44).</summary>
    public static BusinessRuleError ItemNotFound(string message) =>
        Rule(PortalResultCodes.ItemNotFound, "WR-P44", message);

    /// <summary>Datei zu gross (WR-P32, WR-P45).</summary>
    public static BusinessRuleError UploadTooLarge(string message) =>
        Rule(PortalResultCodes.UploadTooLarge, "WR-P45", message);

    /// <summary>
    /// Ganze Anfrage zu gross (WR-P58, WR-P60), auch ohne jede Datei. Derselbe Code wie «Datei zu gross», damit die Antwort
    /// 413 ist; die Regel <see cref="RequestSizeRule"/> unterscheidet die beiden.
    /// </summary>
    public static BusinessRuleError RequestTooLarge(string message) =>
        Rule(PortalResultCodes.UploadTooLarge, RequestSizeRule, message);

    /// <summary>Dateiart nicht erlaubt (WR-P32, WR-P45).</summary>
    public static BusinessRuleError UploadType(string message) =>
        Rule(PortalResultCodes.UploadType, "WR-P45", message);

    /// <summary>Gleichzeitige Änderung (WR-P16).</summary>
    public static ConflictError VersionConflict() =>
        Conflict(PortalResultCodes.VersionConflict, "WR-P16", "Der Eintrag wurde gleichzeitig geändert. Bitte neu laden und wiederholen.");

    /// <summary>
    /// Eine Ablehnung der Domäne als Fehler der Anwendung: Passwort, Auftragsstatus und Link als Prüffehler (422), alle
    /// übrigen Regeln als Konflikt (409, WR-P58).
    /// </summary>
    /// <exception cref="ArgumentException">Das Ergebnis ist ein Erfolg.</exception>
    public static Error From(PortalResult result)
    {
        if (result.IsSuccess)
        {
            throw new ArgumentException("Ein Erfolg ist kein Fehler.", nameof(result));
        }

        return result.Code switch
        {
            PortalResultCodes.StatusInvalid when result.Rule == "WR-P40" => Rule(result.Code, result.Rule, result.Message),
            PortalResultCodes.PasswordRule or PortalResultCodes.InvalidLink or PortalResultCodes.ItemNotFound
                or PortalResultCodes.UploadTooLarge or PortalResultCodes.UploadType =>
                Rule(result.Code, result.Rule, result.Message),
            PortalResultCodes.FunctionMissing or PortalResultCodes.RoleNotAssignable =>
                Tag(new ForbiddenError(result.Message), result.Code),
            PortalResultCodes.SignInFailed or PortalResultCodes.AccountLocked =>
                Tag(new UnauthorizedError(result.Message), result.Code),
            PortalResultCodes.NotFound => Tag(new NotFoundError(result.Message), result.Code),
            _ => Conflict(result.Code, result.Rule, result.Message),
        };
    }

    private static BusinessRuleError Rule(string shortCode, string rule, string message)
    {
        var error = new BusinessRuleError(Code(shortCode), message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    private static ConflictError Conflict(string shortCode, string rule, string message)
    {
        var error = new ConflictError(Code(shortCode), message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    private static TError Tag<TError>(TError error, string shortCode)
        where TError : Error
    {
        error.WithMetadata(Error.CodeMetadataKey, Code(shortCode));
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, Code(shortCode));
        return error;
    }
}
