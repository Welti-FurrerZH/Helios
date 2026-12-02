using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Rental.Common;

/// <summary>
/// Rechte des Mietkontos (Entwurf Mietkonto 3.8); geprüft auf dem Server mit
/// <see cref="ICurrentUser.HasPermission"/>. Angebote an andere Module ohne Route verlangen nur eine
/// Anmeldung (V M-9).
/// </summary>
public static class RentalPermissions
{
    /// <summary>Maske «Mietkonto» öffnen, suchen, laden, Journal, drucken.</summary>
    public const string View = "warehouse.rentaccounts.view";

    /// <summary>«Offener Saldo Verkauf» (R-19).</summary>
    public const string Edit = "warehouse.rentaccounts.edit";

    /// <summary>Zusatzrecht: «Buchung», «Konto schliessen», «Konto öffnen» (R-10, R-13).</summary>
    public const string Manage = "warehouse.rentaccounts.manage";

    /// <summary>Maske «Transfer Mietartikel» öffnen.</summary>
    public const string TransferView = "warehouse.renttransfer.view";

    /// <summary>Transfer ausführen; verlangt zusätzlich <see cref="OrderEdit"/> und <see cref="DossierEdit"/>.</summary>
    public const string TransferEdit = "warehouse.renttransfer.edit";

    /// <summary>Administrator: Bereich in der Suche frei wählen, Projektbuchungen bereitstellen (G-W10).</summary>
    public const string Administrator = "system.administrator";

    /// <summary>Recht des Auftrags, das der Transfer zusätzlich verlangt.</summary>
    public const string OrderEdit = "order.orders.edit";

    /// <summary>Recht des Dossiers, das der Transfer zusätzlich verlangt.</summary>
    public const string DossierEdit = "project.dossiers.edit";

    /// <summary>Nachtlauf «Mietkonto automatisch schliessen» (Systembenutzer <c>system:rent-auto-close</c>).</summary>
    public const string AutoCloseJob = "rent-auto-close";

    /// <summary>Nachtlauf «Mietverlauf sichern» (Systembenutzer <c>system:rent-history</c>).</summary>
    public const string HistoryJob = "rent-history";

    /// <summary>Nachtlauf «Anzeigekopien nachführen» (Systembenutzer <c>system:rent-refresh</c>).</summary>
    public const string RefreshJob = "rent-refresh";

    /// <summary>Das Recht fehlt: <see cref="ForbiddenError"/>.</summary>
    public static Result EnsurePermission(ICurrentUser currentUser, string permission)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));
    }

    /// <summary>Alle Rechte nötig; meldet das erste fehlende.</summary>
    public static Result EnsurePermissions(ICurrentUser currentUser, params string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        foreach (var permission in permissions)
        {
            var result = EnsurePermission(currentUser, permission);
            if (result.IsFailed)
            {
                return result;
            }
        }

        return Result.Ok();
    }

    /// <summary>Nur eine Anmeldung (Angebote ohne Route, V M-9).</summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.IsAuthenticated ? Result.Ok() : Result.Fail(new UnauthorizedError());
    }

    /// <summary>Der Benutzer ist Administrator (G-W10).</summary>
    public static bool IsAdministrator(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(Administrator);
    }
}
