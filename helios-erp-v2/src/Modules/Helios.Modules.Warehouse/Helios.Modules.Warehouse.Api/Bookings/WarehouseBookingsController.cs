using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Structure;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Bookings;

/// <summary>
/// Reiter «Artikel-Lagerung» der Maske «Lager» (Entwurf «Lager» 8.4 «L3»): Buchen, Quellen, «aus Auftrag
/// übernehmen», «Artikel einlagern» und der Abgleich. Rechte prüfen die Befehle und Abfragen.
/// </summary>
[Route("api/v1/warehouse/bookings")]
public sealed class WarehouseBookingsController(ISender sender) : ApiController(sender)
{
    /// <summary>Bucht alle Zeilen oder keine (R-L20); Fehler je Zeile stehen in <c>issues</c>.</summary>
    [HttpPost(Name = "WarehouseBookings.Book")]
    [ProducesResponseType<StockBookingResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Book([FromBody] BookStockRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(
            new BookStock(body.BookingId, body.Mode, body.ValueDate, body.IsReturn, body.Lines ?? []),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Orte mit Bestand des Artikels im Sichtbereich (Quelle).</summary>
    [HttpGet("item-sources", Name = "WarehouseBookings.ItemSources")]
    [ProducesResponseType<IReadOnlyList<LocationOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ItemSources([FromQuery] Guid itemId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListItemSources(itemId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Etappen zum Auslagern (Dialog «aus Auftrag übernehmen», R-L27).</summary>
    [HttpGet("issue-tasks", Name = "WarehouseBookings.IssueTasks")]
    [ProducesResponseType<PagedResult<IssueTaskDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> IssueTasks(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListIssueTasks(search, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Zeilen einer Etappe zum Auslagern (R-L27, Quelle nach R-L32).</summary>
    [HttpGet("issue-tasks/{taskId:guid}/lines", Name = "WarehouseBookings.IssueLines")]
    [ProducesResponseType<IReadOnlyList<BookingLineProposalDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> IssueLines(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ProposeIssueLines(taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Zeilen der Rücknahme zu Auftrags- und Arbeitsschrittnummer (Dialog «Artikel einlagern», R-L31).</summary>
    [HttpGet("return-lines", Name = "WarehouseBookings.ReturnLines")]
    [ProducesResponseType<ReturnProposalDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReturnLines([FromQuery] int orderNumber, [FromQuery] int taskNumber, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ProposeReturnLines(orderNumber, taskNumber), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Abgleich von Hand (Administrator): meldet offene Bewegungen dem Auftrag erneut.</summary>
    [HttpPost("sync", Name = "WarehouseBookings.Sync")]
    [ProducesResponseType<SyncResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Sync([FromQuery] int take = BookingLimits.MaxSyncTake, CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new SyncWarehouseMovements(take), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Stand des Abgleichs (Administrator): wartende und stehen gebliebene Nachmeldungen mit Grund.</summary>
    [HttpGet("sync/backlog", Name = "WarehouseBookings.SyncBacklog")]
    [ProducesResponseType<SyncBacklog>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SyncBacklog(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWarehouseSyncBacklog(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>Körper von «Buchen».</summary>
/// <param name="BookingId">Id des Vorgangs (R-L35).</param>
/// <param name="Mode">1 einlagern, 2 auslagern, 3 umlagern.</param>
/// <param name="ValueDate">Valuta; leer = heute.</param>
/// <param name="IsReturn">«Mietartikel Rücknahme».</param>
/// <param name="Lines">Die Zeilen.</param>
public sealed record BookStockRequest(
    Guid BookingId,
    BookingMode Mode,
    DateOnly? ValueDate,
    bool IsReturn,
    IReadOnlyList<StockBookingLineInput>? Lines);
