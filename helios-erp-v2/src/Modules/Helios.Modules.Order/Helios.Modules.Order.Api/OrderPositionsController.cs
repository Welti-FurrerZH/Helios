using Helios.Modules.Order.Application.Tasks;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Order.Api;

/// <summary>Gewählte Artikel für die Positionen einer Etappe (Knopf «Auswahl»).</summary>
/// <param name="Positions">Je Artikel: Id, Menge und Preis nach Wunsch, Angaben des Artikels nur ohne Artikelkatalog.</param>
public sealed record AddOrderPositionsRequest(IReadOnlyList<NewPosition>? Positions);

/// <summary>Eingaben einer Position mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Version">Versionsmarke der Position.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="Factor">Stunden bzw. Periode.</param>
/// <param name="UnitPrice">Preis.</param>
/// <param name="UnitPriceForeign">Preis in Fremdwährung, nur wenn er eingegeben wurde.</param>
/// <param name="DiscountPercent">Rabatt der Zeile.</param>
public sealed record UpdateOrderPositionRequest(uint Version, decimal Quantity, decimal Factor, decimal UnitPrice, decimal? UnitPriceForeign, decimal DiscountPercent);

/// <summary>Rabatt für alle Positionen einer Art der Etappe (Leiste «Rabatt» mit «berechnen»).</summary>
/// <param name="GroupTypeNumber">Art der Liste: 1 Verkauf, 2 Dienstleistung, 3 Miete, 6/7 Pauschal (nicht 4 Gebühren).</param>
/// <param name="Percent">Rabatt in Prozent.</param>
public sealed record ApplyGroupDiscountRequest(int GroupTypeNumber, decimal Percent);

/// <summary>Antwort auf «berechnen».</summary>
/// <param name="AffectedCount">Anzahl der geänderten Positionen.</param>
public sealed record ApplyGroupDiscountResponse(int AffectedCount);

/// <summary>
/// Positionen der Etappen eines Auftrags (Entwurf Auftrag 8.3, Paket 4). Jeder schreibende Aufruf
/// rechnet den Auftrag neu; die Oberfläche liest Zeilen und Summen (<c>GET …/totals</c>) danach neu.
/// </summary>
[Route("api/v1/order/orders/{orderId:guid}")]
public sealed class OrderPositionsController(ISender sender) : ApiController(sender)
{
    private const string ListRoute = "OrderPositions.List";

    /// <summary>Die Positionen der Etappe in der Reihenfolge der Erfassung.</summary>
    [HttpGet("tasks/{taskId:guid}/positions", Name = ListRoute)]
    [ProducesResponseType<IReadOnlyList<OrderPositionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid orderId, Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOrderPositions(orderId, taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Fügt der Etappe die gewählten Artikel als Positionen hinzu.</summary>
    [HttpPost("tasks/{taskId:guid}/positions", Name = "OrderPositions.Add")]
    [ProducesResponseType<OrderPositionsAdded>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Add(Guid orderId, Guid taskId, [FromBody] AddOrderPositionsRequest body, CancellationToken cancellationToken)
    {
        var added = await Sender.Send(new AddOrderPositions(orderId, taskId, body.Positions ?? []), cancellationToken);
        return added.IsSuccess ? Ok(added.Value) : Failure(added);
    }

    /// <summary>«berechnen»: setzt den Rabatt aller Positionen einer Art der Etappe.</summary>
    [HttpPost("tasks/{taskId:guid}/positions/discount", Name = "OrderPositions.ApplyDiscount")]
    [ProducesResponseType<ApplyGroupDiscountResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApplyDiscount(Guid orderId, Guid taskId, [FromBody] ApplyGroupDiscountRequest body, CancellationToken cancellationToken)
    {
        var applied = await Sender.Send(new ApplyGroupDiscount(orderId, taskId, body.GroupTypeNumber, body.Percent), cancellationToken);
        return applied.IsSuccess ? Ok(new ApplyGroupDiscountResponse(applied.Value)) : Failure(applied);
    }

    /// <summary>Ändert eine Position.</summary>
    [HttpPut("positions/{positionId:guid}", Name = "OrderPositions.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid orderId, Guid positionId, [FromBody] UpdateOrderPositionRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateOrderPosition(orderId, positionId, body.Version, body.Quantity, body.Factor, body.UnitPrice, body.UnitPriceForeign, body.DiscountPercent),
            cancellationToken);
        return updated.IsSuccess ? NoContent() : Failure(updated);
    }

    /// <summary>Löscht eine Position.</summary>
    [HttpDelete("positions/{positionId:guid}", Name = "OrderPositions.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid orderId, Guid positionId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteOrderPosition(orderId, positionId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
