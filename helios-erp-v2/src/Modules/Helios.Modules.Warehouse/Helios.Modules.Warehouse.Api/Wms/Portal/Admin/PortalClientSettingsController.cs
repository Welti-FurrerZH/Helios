using Helios.Modules.Warehouse.Application.Wms.Portal.Access;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Admin;

/// <summary>Portal-Einstellungen eines Lagerkunden mit Versionsmarke.</summary>
public sealed record PortalClientSettingsRequest(
    uint? Version,
    bool IsEnabled,
    IReadOnlyList<string>? ConfirmationRecipients,
    string? ConfirmationText,
    bool ShowItemPrices);

/// <summary>
/// Bereich «Portal» der Maske «Lagerkunde» (Entwurf «Kundenportal» 5.12, 6.5; Original <c>WCTX/CompanyDepartment:258-262</c>):
/// «Portal freigegeben», «E-Mail für Bestätigung», «Text für E-Mail Bestätigung», «Preise anzeigen».
/// </summary>
[Route("api/v1/warehouse/wms/portal/clients/{clientId:guid}/settings")]
public sealed class PortalClientSettingsController(ISender sender) : ApiController(sender)
{
    [HttpGet("", Name = "PortalClientSettings.Get")]
    [ProducesResponseType<PortalClientSettingsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPortalClientSettings(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Speichert die Einstellungen; das Sperren des Portals beendet alle Sitzungen des Lagerkunden (WR-P07).</summary>
    [HttpPut("", Name = "PortalClientSettings.Save")]
    [ProducesResponseType<PortalClientSettingsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Save(Guid clientId, [FromBody] PortalClientSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var saved = await Sender.Send(
            new SavePortalClientSettings(
                clientId,
                request.Version,
                request.IsEnabled,
                request.ConfirmationRecipients ?? [],
                request.ConfirmationText,
                request.ShowItemPrices),
            cancellationToken);
        if (saved.IsFailed)
        {
            return Failure(saved);
        }

        var current = await Sender.Send(new GetPortalClientSettings(clientId), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
