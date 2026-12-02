using Helios.Modules.Warehouse.Application.Rental.Ledger;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Rental.Ledger;

/// <summary>
/// Projektbuchungen aus dem Mietverlauf für die Schnittstelle zu Abacus (Entwurf Mietkonto 4.10, R-55,
/// R-56): die Sätze und die Bestätigung der Übergabe. Nur für Administratoren; die Rechte prüfen die Handler.
/// </summary>
[Route("api/v1/warehouse/rent-project-bookings")]
public sealed class RentProjectBookingsController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Die Sätze, älteste zuerst; ohne Angabe von <paramref name="onlyPending"/> nur unbestätigte, nur Schlüssel
    /// nach <paramref name="afterKey"/>. Bei «nur offene» immer Seite 1 holen, bestätigen, wieder Seite 1
    /// (Ablauf im Kopf von <c>RentProjectBookingRequests.cs</c>).
    /// </summary>
    [HttpGet(Name = "RentProjectBookings.List")]
    [ProducesResponseType<PagedResult<RentProjectBookingDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] bool? onlyPending,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromQuery] long? afterKey,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListRentProjectBookings(onlyPending ?? true, page ?? 1, pageSize ?? ListRentProjectBookings.DefaultPageSize, afterKey ?? 0L),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Bestätigt die Übergabe der Sätze mit diesen Schlüsseln (wiederholbar).</summary>
    [HttpPost("confirm", Name = "RentProjectBookings.Confirm")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Confirm([FromBody] ConfirmRentProjectBookingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new ConfirmRentProjectBookings(request.ExportKeys ?? [], request.ExternalReference ?? string.Empty),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}

/// <summary>Körper von «bestätigen».</summary>
/// <param name="ExportKeys">Schlüssel der Sätze.</param>
/// <param name="ExternalReference">Bezug der Übergabe in der Zwischendatenbank.</param>
public sealed record ConfirmRentProjectBookingsRequest(IReadOnlyList<long>? ExportKeys, string? ExternalReference);
