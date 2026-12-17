using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.DeskBookings;

/// <summary>
/// Handbuchung der Kundenartikel im Reiter «Artikel-Lagerung» der Maske «Lager» (Entwurf «WMS-Kern» 4.12, 8.9): Buchen,
/// Lagerkunden, Kundenartikel, Quellen, Ziele, Seriennummern, Vorprüfung, Etappen und Vorschlag «aus Auftrag
/// übernehmen». Elf Routen (mit den Gruppen, Nachzug W6); jede prüft im Befehl bzw. in der Abfrage beide Rechte ihrer
/// Zeile (WR-99).
/// </summary>
[Route("api/v1/warehouse/wms/desk-bookings")]
public sealed class WmsDeskBookingsController(ISender sender) : ApiController(sender)
{
    /// <summary>Bucht alle Zeilen oder keine (WR-41); Fehler je Zeile stehen in <c>issues</c>.</summary>
    [HttpPost(Name = "WmsDeskBookings.Book")]
    [ProducesResponseType<WmsBookingResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Book([FromBody] BookWmsDeskRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(
            new BookWmsDesk(body.BookingId, body.ClientId, body.Mode, body.TaskId, body.RegisterNewSerials, body.Lines ?? []),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Lagerkunden der Zeile «Lagerkunde» (aktiv, nicht gelöscht, im Sichtbereich).</summary>
    [HttpGet("clients", Name = "WmsDeskBookings.Clients")]
    [ProducesResponseType<IReadOnlyList<WmsDeskClientDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Clients(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsDeskClients(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Gruppen der Kundenartikel des Lagerkunden (Auswahl «Artikelgruppe»), nach Reihenfolge und Name.</summary>
    [HttpGet("groups", Name = "WmsDeskBookings.Groups")]
    [ProducesResponseType<IReadOnlyList<WmsDeskGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Groups([FromQuery] Guid clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsDeskGroups(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Kundenartikel des Lagerkunden mit Bestand und reservierter Menge.</summary>
    [HttpGet("items", Name = "WmsDeskBookings.Items")]
    [ProducesResponseType<PagedResult<WmsDeskItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Items(
        [FromQuery] Guid clientId,
        [FromQuery] string? search,
        [FromQuery] Guid? groupId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListWmsDeskItems(clientId, search, groupId, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Ein Kundenartikel (für einen gezogenen Bestandsknoten); 204 ohne Inhalt, wenn der Artikel kein Kundenartikel ist
    /// oder sein Lagerkunde nicht sichtbar ist.
    /// </summary>
    [HttpGet("items/{itemId:guid}", Name = "WmsDeskBookings.Item")]
    [ProducesResponseType<WmsDeskItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Item(Guid itemId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsDeskItem(itemId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Quellfächer mit Bestand des Kundenartikels, nach Platzcode.</summary>
    [HttpGet("sources", Name = "WmsDeskBookings.Sources")]
    [ProducesResponseType<IReadOnlyList<WmsDeskSourceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Sources(
        [FromQuery] Guid itemId,
        [FromQuery] string? search,
        [FromQuery] int take = WmsDeskLimits.MaxTake,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListWmsDeskSources(itemId, search, take), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Zielfächer unter WMS-Lagerhäusern im Sichtbereich, nach Platzcode.</summary>
    [HttpGet("targets", Name = "WmsDeskBookings.Targets")]
    [ProducesResponseType<IReadOnlyList<WmsDeskTargetDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Targets(
        [FromQuery] string? search,
        [FromQuery] int take = 100,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListWmsDeskTargets(search, take), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Seriennummern des Kundenartikels an Lager im Fach.</summary>
    [HttpGet("serials", Name = "WmsDeskBookings.Serials")]
    [ProducesResponseType<IReadOnlyList<WmsDeskSerialDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Serials([FromQuery] Guid itemId, [FromQuery] Guid locationId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsDeskSerials(itemId, locationId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Vorprüfung der Seriennummern im Dialog (ändert nichts).</summary>
    [HttpPost("serials/check", Name = "WmsDeskBookings.CheckSerials")]
    [ProducesResponseType<IReadOnlyList<WmsDeskSerialCheckDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CheckSerials([FromBody] CheckWmsDeskSerialsRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(
            new CheckWmsDeskSerials(
                body.ClientId,
                body.ItemId,
                body.Mode,
                body.SourceLocationId,
                body.ForTask,
                body.RegisterNewSerials,
                body.Numbers ?? []),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Etappen des Lagerkunden mit offenen Kundenartikel-Zeilen der Richtung (Dialog «aus Auftrag übernehmen»).</summary>
    [HttpGet("tasks", Name = "WmsDeskBookings.Tasks")]
    [ProducesResponseType<PagedResult<WmsDeskTaskDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Tasks(
        [FromQuery] Guid clientId,
        [FromQuery] WmsDirection direction,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListWmsDeskTasks(clientId, direction, search, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Vorschlag der Zeilen einer Etappe: offene Menge je Kundenartikel-Zeile (höchstens 200).</summary>
    [HttpGet("tasks/{taskId:guid}/lines", Name = "WmsDeskBookings.TaskLines")]
    [ProducesResponseType<IReadOnlyList<WmsDeskLineProposalDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TaskLines(Guid taskId, [FromQuery] WmsDirection direction, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ProposeWmsDeskLines(taskId, direction), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>Körper von <c>POST api/v1/warehouse/wms/desk-bookings</c>.</summary>
/// <param name="BookingId">Id des Vorgangs.</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="Mode">Unterreiter (1 Einlagern, 2 Auslagern, 3 Umlagern).</param>
/// <param name="TaskId">Etappe aus «aus Auftrag übernehmen».</param>
/// <param name="RegisterNewSerials">«neue Seriennummern erfassen».</param>
/// <param name="Lines">Die Zeilen.</param>
public sealed record BookWmsDeskRequest(
    Guid BookingId,
    Guid ClientId,
    BookingMode Mode,
    Guid? TaskId,
    bool RegisterNewSerials,
    IReadOnlyList<WmsDeskLineInput>? Lines);

/// <summary>Körper von <c>POST api/v1/warehouse/wms/desk-bookings/serials/check</c>.</summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="Mode">Unterreiter.</param>
/// <param name="SourceLocationId">Quellfach.</param>
/// <param name="ForTask">Zeile einer Buchung «aus Auftrag».</param>
/// <param name="RegisterNewSerials">«neue Seriennummern erfassen».</param>
/// <param name="Numbers">Die Nummern.</param>
public sealed record CheckWmsDeskSerialsRequest(
    Guid ClientId,
    Guid ItemId,
    BookingMode Mode,
    Guid? SourceLocationId,
    bool ForTask,
    bool RegisterNewSerials,
    IReadOnlyList<string>? Numbers);
