using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Orders;

/// <summary>
/// Lageraufträge (Entwurf «WMS-Kern» 8.7, Paket WA): anlegen, ändern, löschen, Etappe mit Zeilen, Zeilen ändern,
/// abschliessen, Lieferschein, Schrittkosten, Abgleich. Rechte prüft jeder Befehl bzw. jede Abfrage (4.9). Gerät und
/// Handbuchung nutzen keine Route, sondern <see cref="IWmsDeviceOrders"/> (Abgleich 26.11.2026).
/// </summary>
[Route("api/v1/warehouse/wms")]
public sealed class WmsOrdersController(ISender sender) : ApiController(sender)
{
    /// <summary>Legt einen Lagerauftrag an (WR-55, WR-56); dieselbe <c>requestId</c> liefert denselben Auftrag.</summary>
    [HttpPost("orders", Name = "WmsOrders.Create")]
    [ProducesResponseType<WmsOrderCreatedDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] CreateWmsOrderRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(
            new CreateWmsOrder(body.RequestId, body.ClientId, body.ClientBranchId, body.DossierId, body.ChecklistId, body.Order, body.Lines ?? [], body.Source),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ändert Kopf, Etappe 1, Adressen und Leistungspositionen (WR-57).</summary>
    [HttpPut("orders/{orderId:guid}", Name = "WmsOrders.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid orderId, [FromBody] UpdateWmsOrderRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new UpdateWmsOrder(orderId, body.Order, body.Source), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Löscht den Lagerauftrag (WR-58).</summary>
    [HttpDelete("orders/{orderId:guid}", Name = "WmsOrders.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new DeleteWmsOrder(orderId), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Etappe mit Kopf, Lagerkunde, Sperre und Zeilen samt Seriennummern.</summary>
    [HttpGet("tasks/{taskId:guid}", Name = "WmsOrders.Task")]
    [ProducesResponseType<WmsTaskDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTask(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsTask(taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ändert die Kundenartikel-Zeilen der Etappe (WR-50).</summary>
    [HttpPut("tasks/{taskId:guid}/lines", Name = "WmsOrders.SaveLines")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SaveLines(Guid taskId, [FromBody] SaveWmsOrderLinesRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new SaveWmsOrderLines(taskId, body.Changes ?? []), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Schliesst den Lagerauftrag ab (WR-59); mit <c>dryRun</c> nur die Anzahl für die Rückfrage.</summary>
    [HttpPost("tasks/{taskId:guid}/close", Name = "WmsOrders.Close")]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Close(Guid taskId, [FromQuery] bool dryRun, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CloseWmsTask(taskId, dryRun), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Daten des Lieferscheins WMS (WR-60).</summary>
    [HttpGet("tasks/{taskId:guid}/delivery-note", Name = "WmsOrders.DeliveryNote")]
    [ProducesResponseType<WmsDeliveryNoteData>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeliveryNote(Guid taskId, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetDeliveryNoteData(taskId, language), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt den Lieferschein ab (WR-60); liefert die Id des Dokuments.</summary>
    [HttpPost("tasks/{taskId:guid}/delivery-note", Name = "WmsOrders.ArchiveDeliveryNote")]
    [ProducesResponseType<Guid>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ArchiveDeliveryNote(Guid taskId, [FromBody] ArchiveDeliveryNoteRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new ArchiveDeliveryNote(taskId, body.FileName, body.Content ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Schrittkosten des Lagerkunden im Zeitraum (WR-72; höchstens 366 Tage).</summary>
    [HttpGet("step-costs", Name = "WmsOrders.StepCosts")]
    [ProducesResponseType<IReadOnlyList<WmsStepCostRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StepCosts([FromQuery] Guid clientId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListStepCosts(clientId, from, to), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Holt offene Nachmeldungen an den Auftrag nach (WR-61; Administrator).</summary>
    [HttpPost("tasks/sync", Name = "WmsOrders.Sync")]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Sync([FromQuery] int take = 200, CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new SyncWmsTaskStatuses(take), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>Körper von <c>POST orders</c>.</summary>
public sealed record CreateWmsOrderRequest(
    Guid RequestId,
    Guid ClientId,
    Guid? ClientBranchId,
    Guid? DossierId,
    Guid? ChecklistId,
    WmsOrderInput Order,
    IReadOnlyList<WmsLineInputDto>? Lines,
    WmsOrderSource Source);

/// <summary>Körper von <c>PUT orders/{id}</c>.</summary>
public sealed record UpdateWmsOrderRequest(WmsOrderInput Order, WmsOrderSource Source);

/// <summary>Körper von <c>PUT tasks/{id}/lines</c>.</summary>
public sealed record SaveWmsOrderLinesRequest(IReadOnlyList<WmsLineChangeDto>? Changes);

/// <summary>Körper von <c>POST tasks/{id}/delivery-note</c> (Inhalt als Base64 in JSON).</summary>
public sealed record ArchiveDeliveryNoteRequest(string FileName, byte[]? Content);
