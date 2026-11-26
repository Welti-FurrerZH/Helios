using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.Common;

/// <summary>
/// Berechtigungen der Masken «Disposition», «Planung» und «Agentur Bestellung» (Entwurf Disposition
/// 8.2). Die Präfixe stehen im Menükatalog bei den Schlüsseln <c>Scheduling</c>, <c>Planning</c> und
/// <c>TmpResourceGroupSendOrder</c>. Geprüft wird in den Handlern auf dem Server.
/// </summary>
public static class DispositionPermissions
{
    /// <summary>Präfix der Maske «Disposition» (Menüschlüssel <c>Scheduling</c>).</summary>
    public const string BoardPrefix = "disposition.board";

    /// <summary>Tafel sehen, Konflikte prüfen, Listen drucken; auch: Art einer Absenz sehen (Reg. C-053).</summary>
    public const string BoardView = BoardPrefix + ".view";

    /// <summary>Zuteilen, sperren, «Tmp», freigeben, Zeit und Tag ändern.</summary>
    public const string BoardEdit = BoardPrefix + ".edit";

    /// <summary>Präfix der Maske «Planung» (Menüschlüssel <c>Planning</c>).</summary>
    public const string PlanningPrefix = "disposition.planning";

    /// <summary>Planung sehen.</summary>
    public const string PlanningView = PlanningPrefix + ".view";

    /// <summary>Präfix der Maske «Agentur Bestellung» (Menüschlüssel <c>TmpResourceGroupSendOrder</c>).</summary>
    public const string AgencyOrdersPrefix = "disposition.agencyorders";

    /// <summary>Agentur-Bestellungen sehen, Bestell-PDF ansehen.</summary>
    public const string AgencyOrdersView = AgencyOrdersPrefix + ".view";

    /// <summary>Agentur-Bestellungen speichern und senden.</summary>
    public const string AgencyOrdersEdit = AgencyOrdersPrefix + ".edit";

    /// <summary>
    /// Kennzeichen «Administrator»: «alle Bereiche» (R-09). Das Modul verweist nicht auf die
    /// Systemverwaltung; die Berechtigung ist dort mit demselben Text definiert.
    /// </summary>
    public const string Administrator = "system.administrator";

    /// <summary>Regelname: Der Benutzer darf diesen Bereich nicht disponieren (R-09).</summary>
    public const string DepartmentNotAllowedRule = "disposition.board.department_not_allowed";

    public const string DepartmentNotAllowedMessage = "Dieser Bereich ist nicht Ihr Bereich. Andere Bereiche sieht nur ein Administrator.";

    /// <summary>Erfolg, wenn der Benutzer die Berechtigung hat; sonst «verboten» mit dem Namen der Berechtigung.</summary>
    public static Result EnsurePermission(ICurrentUser currentUser, string permission)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));
    }

    /// <summary>Erfolg, wenn jemand angemeldet ist.</summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());
    }

    /// <summary>Der Benutzer trägt das Kennzeichen «Administrator» und sieht damit alle Bereiche.</summary>
    public static bool IsAdministrator(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.IsAuthenticated && currentUser.HasPermission(Administrator);
    }

    /// <summary>
    /// Der Benutzer sieht die Art einer Absenz (R-31; Entscheid C-053 vom 26.11.2026): wer die Tafel
    /// sehen darf, und jeder Administrator. Alle anderen sehen «Ausfall» ohne Art.
    /// </summary>
    public static bool CanSeeLeaveTypes(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.IsAuthenticated && (currentUser.HasPermission(BoardView) || currentUser.HasPermission(Administrator));
    }

    /// <summary>
    /// Bereichsregel der Tafel (R-09): Wer nicht Administrator ist, arbeitet nur in seinem eigenen
    /// Bereich. In «Planung» gilt die Regel nicht.
    /// </summary>
    /// <param name="currentUser">Der angemeldete Benutzer.</param>
    /// <param name="requestedDepartmentId">Der gewählte Bereich.</param>
    /// <param name="userDepartmentId">Bereich des Benutzers (<c>DispoUser.DepartmentId</c>); leer ohne.</param>
    public static Result EnsureDepartment(ICurrentUser currentUser, Guid requestedDepartmentId, Guid? userDepartmentId)
    {
        if (IsAdministrator(currentUser) || (userDepartmentId is { } own && own == requestedDepartmentId))
        {
            return Result.Ok();
        }

        var error = new ForbiddenError(DepartmentNotAllowedMessage);
        error.WithMetadata("rule", DepartmentNotAllowedRule);
        return Result.Fail(error);
    }
}
