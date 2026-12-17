using Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Notifications;

/// <summary>
/// Ausgangsliste der Portal-Mails für Helios-Benutzer (Entwurf «WMS-Portal» 6.5, Paket WP4): Liste je Lagerkunde,
/// «Erneut senden», «Abbrechen». Angezeigt im Bereich «Portal» der Maske «Lagerkunde» (WP5). Rechte
/// <c>warehouse.wms.portalaccess.view</c> bzw. <c>.edit</c> prüft jede Abfrage und jeder Befehl.
/// </summary>
[Route("api/v1/warehouse/wms/portal")]
public sealed class PortalNotificationsController(ISender sender) : ApiController(sender)
{
    /// <summary>Benachrichtigungen des Lagerkunden, neueste zuerst (höchstens 200).</summary>
    [HttpGet("notifications", Name = "PortalNotifications.List")]
    [ProducesResponseType<IReadOnlyList<PortalNotificationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid clientId, [FromQuery] PortalNotificationStatus? status, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalNotifications(clientId, status), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Sendet eine fehlgeschlagene Mail erneut (WR-P55).</summary>
    [HttpPost("notifications/{id:guid}/resend", Name = "PortalNotifications.Resend")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Resend(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ResendPortalNotification(id), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Bricht eine offene oder fehlgeschlagene Mail ab.</summary>
    [HttpPost("notifications/{id:guid}/cancel", Name = "PortalNotifications.Cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CancelPortalNotification(id), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
