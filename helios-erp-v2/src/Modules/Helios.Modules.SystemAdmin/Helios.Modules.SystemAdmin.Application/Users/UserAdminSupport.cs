using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Users;

/// <summary>Gemeinsame Validierungsregeln der Anwendungsfälle der Maske «Benutzer».</summary>
public static class UserRules
{
    public const string UserNameRequiredMessage = "Der Benutzername ist erforderlich.";
    public const string EmailMessage = "Die E-Mail-Adresse ist ungültig.";
    public const string AbacusNumberMessage = "Die Mitarbeiter-Nummer darf nicht negativ sein.";
    public const string LanguageMessage = "Diese Sprache wird nicht unterstützt.";
    public const string ReservedUserNameMessage = "Benutzernamen, die mit «system:» oder «portal:» beginnen, sind für Hintergrunddienste und das Kundenportal reserviert.";

    /// <summary>Vorsilbe der Systembenutzer der Hintergrunddienste (<c>system:&lt;job&gt;</c>); kein echter Benutzer darf so heissen.</summary>
    public const string ReservedUserNamePrefix = "system:";

    /// <summary>Vorsilbe des Portal-Systembenutzers (<c>portal:&lt;Lagerkunden-Nr.&gt;</c>, WMS-Kundenportal V-P2).</summary>
    public const string ReservedPortalUserNamePrefix = "portal:";

    /// <summary>Ob ein Benutzername einer der Vorsilben der Systembenutzer entspricht (Gross-/Kleinschreibung egal).</summary>
    public static bool IsReservedUserName(string? userName) =>
        userName is not null
        && (userName.TrimStart().StartsWith(ReservedUserNamePrefix, StringComparison.OrdinalIgnoreCase)
            || userName.TrimStart().StartsWith(ReservedPortalUserNamePrefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>Lehnt Benutzernamen ab, die den Systembenutzern vorbehalten sind.</summary>
    public static IRuleBuilderOptions<T, string?> NotReservedUserName<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(name => !IsReservedUserName(name)).WithMessage(ReservedUserNameMessage);

    /// <summary>
    /// Sprachen, die sich einem Benutzer zuweisen lassen. Das Altsystem führt vier Sprachen
    /// (<c>xst_Language</c>); für Deutsch, Französisch und Italienisch gelten hier die
    /// Schweizer Varianten.
    /// </summary>
    public static IReadOnlyList<string> SupportedLanguages { get; } = ["de-CH", "fr-CH", "it-CH", "en-US"];

    /// <summary>Höchstlänge eines Textfelds mit einer Meldung, die das Feld beim Namen nennt.</summary>
    public static IRuleBuilderOptions<T, string?> MaxLength<T>(this IRuleBuilder<T, string?> rule, int maxLength, string what) =>
        rule.MaximumLength(maxLength).WithMessage($"{what} darf höchstens {maxLength} Zeichen lang sein.");

    /// <summary>
    /// Leer oder eine Adresse der Form «name@domäne» ohne Leerraum. Das Altsystem prüfte nichts;
    /// die Adresse erscheint aber auf Offerten und Aufträgen.
    /// </summary>
    public static IRuleBuilderOptions<T, string?> ValidEmail<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(IsEmailOrEmpty).WithMessage(EmailMessage);

    /// <summary>Leer (dann gilt die Standardsprache) oder eine der unterstützten Sprachen.</summary>
    public static IRuleBuilderOptions<T, string?> SupportedLanguage<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(IsSupportedLanguageOrEmpty).WithMessage(LanguageMessage);

    public static bool IsEmailOrEmpty(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return true;
        }

        var at = text.IndexOf('@', StringComparison.Ordinal);
        return at > 0
            && at < text.Length - 1
            && at == text.LastIndexOf('@')
            && !text.Any(char.IsWhiteSpace);
    }

    public static bool IsSupportedLanguageOrEmpty(string? value)
    {
        var code = (value ?? string.Empty).Trim();
        return code.Length == 0 || SupportedLanguages.Contains(code, StringComparer.Ordinal);
    }
}

/// <summary>Die Felder der Maske «Benutzer», wie Anlegen und Ändern sie gemeinsam tragen.</summary>
internal interface IUserFields
{
    string UserName { get; }

    string? FirstName { get; }

    string? LastName { get; }

    string? Initials { get; }

    int? AbacusNumber { get; }

    string? Email { get; }

    string? Phone { get; }

    string? Fax { get; }

    string? Website { get; }

    string? Street { get; }

    string? PostalCode { get; }

    string? City { get; }

    string? JobFunction { get; }

    string? ManagementLevel { get; }

    string? LanguageCode { get; }

    string? WorkLanguageCode { get; }

    bool IsLocked { get; }

    bool IsFieldStaff { get; }

    bool CanTransferOrders { get; }

    bool IsMiddleman { get; }

    bool CanLockCustomers { get; }

    bool CanEditInvoiceValueDate { get; }
}

internal static class UserAdminSupport
{
    public const string OtherCompanyMessage =
        "Der Benutzer gehört auch einer anderen Firma an und kann hier weder geändert noch gelöscht werden.";

    public const string AdministratorMessage =
        "Einen Benutzer mit dem Kennzeichen «Administrator» darf nur ein Administrator ändern oder löschen.";

    public const string OwnLockMessage = "Der eigene Benutzer lässt sich nicht sperren.";

    public const string OwnDeleteMessage = "Der eigene Benutzer lässt sich nicht löschen.";

    /// <summary>
    /// Prüft die Berechtigung und liefert die Firma des Aufrufers. Ohne Firma der Anfrage
    /// gibt es keine Benutzer zu verwalten; das gilt wie eine fehlende Berechtigung.
    /// </summary>
    public static Result Authorize(ICurrentUser currentUser, string permission, out TenantId companyId)
    {
        if (currentUser.HasPermission(permission) && currentUser.TenantId is { IsEmpty: false } tenantId)
        {
            companyId = tenantId;
            return Result.Ok();
        }

        companyId = TenantId.Empty;
        return Result.Fail(ForbiddenError.MissingPermission(permission));
    }

    /// <summary>Es ist der angemeldete Benutzer selbst.</summary>
    public static bool IsSelf(ICurrentUser currentUser, UserId userId) =>
        currentUser.Id is { } own && own == userId;

    /// <summary>
    /// Grund, aus dem der Aufrufer diesen Benutzer weder ändern noch löschen darf, oder
    /// <c>null</c>, wenn nichts dagegen spricht.
    /// </summary>
    /// <remarks>
    /// Die Angaben eines Benutzers gelten in allen seinen Firmen. Gehört er auch einer anderen
    /// Firma an, würde eine Änderung dort mitwirken; deshalb ist er hier nur lesbar. Ein Konto
    /// mit dem Kennzeichen «Administrator» ändert nur, wer es selbst trägt (wie beim Setzen
    /// des Passworts).
    /// </remarks>
    public static ForbiddenError? ChangeDenied(UserAdminRow row, ICurrentUser currentUser)
    {
        if (row.Scope.BelongsToOtherCompany)
        {
            return new ForbiddenError(OtherCompanyMessage);
        }

        if (row.Scope.IsAdministrator && !currentUser.HasPermission(SystemAdminPermissions.Administrator))
        {
            var error = new ForbiddenError(AdministratorMessage);
            error.WithMetadata("permission", SystemAdminPermissions.Administrator);
            return error;
        }

        return null;
    }

    public static ConflictError ChangedByAnotherUser() =>
        new("Der Benutzer wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError UserNotFound(Guid id) => new("Benutzer", id);

    /// <summary>
    /// Verhindert zwei nicht gelöschte Benutzer mit demselben Anmeldenamen; Gross- und
    /// Kleinschreibung zählen nicht. Das Altsystem liess gleiche Namen zu (Abweichung A-014).
    /// </summary>
    public static async Task<ConflictError?> FindUserNameConflictAsync(
        IUserAdminRepository repository,
        string? userName,
        UserId? except,
        CancellationToken cancellationToken)
    {
        var normalized = User.Normalize(userName);
        if (normalized.Length == 0)
        {
            return null;
        }

        return await repository.IsUserNameTakenAsync(normalized, except, cancellationToken)
            ? ConflictError.AlreadyExists("Benutzer", (userName ?? string.Empty).Trim())
            : null;
    }

    /// <summary>Überträgt die Felder der Maske ausser Anmeldename und «Gesperrt» auf den Benutzer.</summary>
    public static void Apply(User user, IUserFields fields)
    {
        user.ChangeProfile(fields.FirstName, fields.LastName, fields.Email, fields.LanguageCode, fields.WorkLanguageCode);
        user.ChangeEmployment(fields.AbacusNumber, fields.Initials, fields.JobFunction, fields.ManagementLevel);
        user.ChangeContact(fields.Phone, fields.Fax, fields.Website, fields.Street, fields.PostalCode, fields.City);
        user.ChangeFlags(new UserFlags(
            fields.IsFieldStaff,
            fields.CanTransferOrders,
            fields.IsMiddleman,
            fields.CanLockCustomers,
            fields.CanEditInvoiceValueDate));
    }

    /// <summary>Beendet alle offenen Sitzungen des Benutzers, in allen Firmen.</summary>
    public static async Task EndSessionsAsync(
        IUserAdminRepository repository,
        UserId userId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var session in await repository.ListOpenSessionsAsync(userId, cancellationToken))
        {
            session.End(now, SessionEndReason.AccessRevoked);
        }
    }
}
