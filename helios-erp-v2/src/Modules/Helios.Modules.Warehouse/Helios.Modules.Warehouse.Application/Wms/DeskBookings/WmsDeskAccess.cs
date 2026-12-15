using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Rechte der Handbuchung (WR-99): Buchen verlangt <c>warehouse.stock.edit</c> und <c>warehouse.wms.deskbookings.edit</c>,
/// Lagerkunden, Auswahllisten und Vorprüfung <c>warehouse.stock.view</c> und <c>warehouse.wms.deskbookings.view</c>.
/// </summary>
public static class WmsDeskAccess
{
    /// <summary>Buchen: beide Rechte.</summary>
    public static Result EnsureEdit(ICurrentUser currentUser) =>
        Both(currentUser, WarehousePermissions.StockEdit, WmsPermissions.DeskBookingsEdit);

    /// <summary>Auswahllisten und Vorprüfung: beide Rechte.</summary>
    public static Result EnsureView(ICurrentUser currentUser) =>
        Both(currentUser, WarehousePermissions.StockView, WmsPermissions.DeskBookingsView);

    /// <summary>
    /// Der Lagerkunde besteht, ist nicht gelöscht und im Sichtbereich des Benutzers (WR-94); sonst «nicht gefunden»,
    /// wie ein Lagerkunde, den es nicht gibt.
    /// </summary>
    public static async Task<Result<WmsClientInfo>> GetVisibleClientAsync(
        IWmsClientDirectory clients,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clients);
        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        if (visible is not null && !visible.Contains(clientId))
        {
            return Result.Fail(ClientNotFound(clientId));
        }

        var client = await clients.GetAsync(clientId, cancellationToken).ConfigureAwait(false);
        return client is null || client.IsDeleted
            ? Result.Fail(ClientNotFound(clientId))
            : Result.Ok(client);
    }

    /// <summary>Der Lagerkunde fehlt, ist gelöscht oder nicht sichtbar.</summary>
    public static NotFoundError ClientNotFound(Guid clientId)
    {
        var error = new NotFoundError("Lagerkunde", clientId);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, WmsRuleNames.ClientNotFound);
        return error;
    }

    private static Result Both(ICurrentUser currentUser, string first, string second)
    {
        var allowed = WarehousePermissions.EnsurePermission(currentUser, first);
        return allowed.IsFailed ? allowed : WarehousePermissions.EnsurePermission(currentUser, second);
    }
}

/// <summary>Texte der Handbuchung.</summary>
internal static class WmsDeskTexts
{
    /// <summary>Etappe als «‹Nr›-M‹n›» («150-00123-M2»).</summary>
    public static string TaskLabel(int orderNumber, int taskNumber) =>
        BookingFormat.OrderTask(orderNumber, taskNumber);

    /// <summary>«Auslagerung» bzw. «Einlagerung».</summary>
    public static string DirectionText(WmsDirection direction) =>
        direction == WmsDirection.Issue ? "Auslagerung" : "Einlagerung";

    /// <summary>Meldung zu <see cref="WmsDeskRuleNames.TaskTooLarge"/>.</summary>
    public static string TaskTooLarge(string taskLabel) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Die Etappe {taskLabel} hat mehr als {WmsDeskLimits.MaxTaskLines} Zeilen: Schliessen Sie sie am Gerät ab.");
}
