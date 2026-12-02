using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Common;

/// <summary>Rechte des Lagers (Entwurf «Lager» 8.3); geprüft im Handler über <see cref="ICurrentUser.HasPermission"/>.</summary>
public static class WarehousePermissions
{
    /// <summary>Maske «Lager» ansehen: Baum, Inhalt, Listen, Journal.</summary>
    public const string StockView = "warehouse.stock.view";

    /// <summary>Orte anlegen und ändern, buchen.</summary>
    public const string StockEdit = "warehouse.stock.edit";

    /// <summary>Orte löschen.</summary>
    public const string StockDelete = "warehouse.stock.delete";

    /// <summary>Maske «Lager Inventur» ansehen.</summary>
    public const string InventoryView = "warehouse.inventory.view";

    /// <summary>Inventur anlegen, zählen, komprimieren, verbuchen.</summary>
    public const string InventoryEdit = "warehouse.inventory.edit";

    /// <summary>Administrator: sieht alle Lagerhäuser, ändert Bereich und Freigaben (R-L05).</summary>
    public const string Administrator = "system.administrator";

    /// <summary>Verlangt das Recht.</summary>
    public static Result EnsurePermission(ICurrentUser currentUser, string permission)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));
    }

    /// <summary>Verlangt nur eine Anmeldung (Auswahllisten anderer Masken).</summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());
    }

    /// <summary>Der Benutzer ist Administrator.</summary>
    public static bool IsAdministrator(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(Administrator);
    }
}
