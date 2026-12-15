using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Angaben eines Handgeräts beim Anlegen und Ändern.</summary>
public sealed record SignInDeviceRequest(string? Name, string? Model, string? SerialNumber, string? Note);

/// <summary>Id eines neu angelegten Geräts.</summary>
public sealed record CreatedSignInDeviceResponse(Guid Id);

/// <summary>
/// Maske «Handgeräte»: Geräte der eigenen Firma, an denen sich Benutzer mit Personal-Nr. und PIN
/// anmelden. Rechte <c>systemadmin.devices.view/.edit/.delete</c>; der Befehl prüft sie.
/// </summary>
[Route("api/v1/system/devices")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DevicesController(ISender sender) : ApiController(sender)
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SignInDeviceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListSignInDevices(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<CreatedSignInDeviceResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] SignInDeviceRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new CreateSignInDevice(request.Name, request.Model, request.SerialNumber, request.Note),
            cancellationToken);
        return result.IsSuccess ? Ok(new CreatedSignInDeviceResponse(result.Value)) : Failure(result);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid id, [FromBody] SignInDeviceRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new UpdateSignInDevice(id, request.Name, request.Model, request.SerialNumber, request.Note),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Erzeugt einen Einmalcode (15 Minuten gültig); er wird genau einmal gezeigt.</summary>
    [HttpPost("{id:guid}/enrollment-code")]
    [ProducesResponseType<EnrollmentCodeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> IssueEnrollmentCode(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new IssueDeviceEnrollmentCode(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Sperrt das Gerät; die Sitzungen daran enden sofort.</summary>
    [HttpPost("{id:guid}/block")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Block(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new BlockSignInDevice(id), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    [HttpPost("{id:guid}/unblock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new UnblockSignInDevice(id), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
