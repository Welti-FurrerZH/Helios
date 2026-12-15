using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <param name="NewPin">Start-PIN; der Benutzer muss sie bei der ersten Anmeldung am Gerät ersetzen.</param>
public sealed record SetDevicePinRequest(string? NewPin);

/// <summary>
/// PIN eines Benutzers für die Anmeldung an Handgeräten (Maske «Benutzer», Schaltflächen «PIN setzen» und
/// «PIN löschen»). Setzen und Löschen verlangen das Kennzeichen «Administrator».
/// </summary>
[Route("api/v1/system/users")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UserDevicePinController(ISender sender) : ApiController(sender)
{
    /// <summary>Stand der PIN (gesetzt, Start-PIN, abgelaufen); nie die PIN selbst.</summary>
    [HttpGet("{id:guid}/device-pin")]
    [ProducesResponseType<DevicePinStatusDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Status(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetDevicePinStatus(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPut("{id:guid}/device-pin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Set(Guid id, [FromBody] SetDevicePinRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SetStartDevicePin(id, request.NewPin ?? string.Empty), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    [HttpDelete("{id:guid}/device-pin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Clear(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ClearDevicePin(id), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
