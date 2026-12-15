using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Bookings;

/// <summary>
/// Abfragen des Buchungsdienstes (Entwurf «WMS-Kern» 8.6, Paket WB): Beleg eines Vorgangs, offene Umlagerungen,
/// Bestand und Reservierung je Lagerkunde. Gebucht wird über den Buchungsdienst aus dem Gerät (Teil 3) und der
/// Handbuchung (WH); WB hat keine Buchungsrouten. Rechte prüfen die Abfragen («Kundenartikel ansehen»).
/// </summary>
[Route("api/v1/warehouse/wms")]
public sealed class WmsBookingsController(ISender sender) : ApiController(sender)
{
    /// <summary>Beleg eines Vorgangs (WR-48).</summary>
    [HttpGet("bookings/{bookingId:guid}", Name = "WmsBookings.Get")]
    [ProducesResponseType<WmsBookingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid bookingId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsBooking(bookingId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Offene Umlagerungen, älteste zuerst; mit <c>olderThanDays</c> die «Fehlumlagerungen» (WR-46).</summary>
    [HttpGet("relocations", Name = "WmsBookings.OpenRelocations")]
    [ProducesResponseType<PagedResult<WmsRelocationRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OpenRelocations(
        [FromQuery] Guid? clientId,
        [FromQuery] int? olderThanDays,
        [FromQuery] Guid? startedByUserId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListOpenRelocations(clientId, olderThanDays, page, pageSize, startedByUserId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Bestand je Kundenartikel und Ort eines Lagerkunden mit der Zahl der Seriennummern (WR-23).</summary>
    [HttpGet("stock", Name = "WmsBookings.Stock")]
    [ProducesResponseType<PagedResult<WmsStockRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Stock(
        [FromQuery] Guid clientId,
        [FromQuery] Guid? itemId,
        [FromQuery] Guid? locationId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListWmsStock(clientId, itemId, locationId, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Reservierte Kundenartikel eines Lagerkunden mit Bestand und verfügbarer Menge (WR-62).</summary>
    [HttpGet("stock/reserved", Name = "WmsBookings.Reserved")]
    [ProducesResponseType<IReadOnlyList<WmsReservedItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reserved([FromQuery] Guid clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListReservedItems(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
