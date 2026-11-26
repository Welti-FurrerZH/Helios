using Helios.Modules.Order.Application.Carriers;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Order.Api;

/// <summary>Antwort auf das Anlegen eines Verkehrsträgers: seine Id.</summary>
public sealed record OrderCarrierCreatedResponse(Guid Id);

/// <summary>Angaben eines Verkehrsträgers mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateOrderCarrierRequest(uint Version, OrderCarrierData? Data);

/// <summary>Die Agenten mit der Versionsmarke des gelesenen Kopfs.</summary>
public sealed record UpdateOrderAgentsRequest(uint Version, OrderAgentsData? Data);

/// <summary>
/// Reiter «International» und «International Kalkulation» des Auftrags (Entwurf Auftrag 8.3,
/// Paket 7): Verkehrsträger, ihre Kalkulationszeilen (nur lesend) und die Agenten des Kopfs.
/// Schreibende Aufrufe geben nur die Id zurück bzw. nichts; die Oberfläche liest danach neu
/// (Entwurf 5.3). Rechte prüft der Server (<c>order.orders.*</c>).
/// </summary>
[Route("api/v1/order/orders/{orderId:guid}")]
public sealed class OrderCarriersController(ISender sender) : ApiController(sender)
{
    private const string ListRoute = "OrderCarriers.List";

    /// <summary>Die Verkehrsträger des Auftrags nach Reihenfolge.</summary>
    [HttpGet("carriers", Name = ListRoute)]
    [ProducesResponseType<OrderCarrierListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOrderCarriers(orderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Neuer Verkehrsträger am Ende der Liste; ohne Angaben leer.</summary>
    [HttpPost("carriers", Name = "OrderCarriers.Add")]
    [ProducesResponseType<OrderCarrierCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Add(Guid orderId, [FromBody] OrderCarrierData? body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new AddOrderCarrier(orderId, body), cancellationToken);
        return created.IsSuccess
            ? CreatedAtRoute(ListRoute, new { orderId }, new OrderCarrierCreatedResponse(created.Value))
            : Failure(created);
    }

    /// <summary>Ändert die Angaben eines Verkehrsträgers (nicht die Werte aus der Offerte).</summary>
    [HttpPut("carriers/{carrierId:guid}", Name = "OrderCarriers.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid orderId, Guid carrierId, [FromBody] UpdateOrderCarrierRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateOrderCarrier(orderId, carrierId, body.Version, body.Data!), cancellationToken);
        return updated.IsSuccess ? NoContent() : Failure(updated);
    }

    /// <summary>Löscht einen Verkehrsträger samt Kalkulationszeilen.</summary>
    [HttpDelete("carriers/{carrierId:guid}", Name = "OrderCarriers.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid orderId, Guid carrierId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteOrderCarrier(orderId, carrierId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>Die Kalkulationszeilen eines Verkehrsträgers, nur lesbar.</summary>
    [HttpGet("carriers/{carrierId:guid}/calculation", Name = "OrderCarriers.Calculation")]
    [ProducesResponseType<OrderCarrierCalculationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Calculation(Guid orderId, Guid carrierId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrderCarrierCalculation(orderId, carrierId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Speichert die drei Agenten (Buchungs-, Absender-, Empfänger-Agent) des Kopfs.</summary>
    [HttpPut("agents", Name = "OrderCarriers.Agents")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Agents(Guid orderId, [FromBody] UpdateOrderAgentsRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateOrderAgents(orderId, body.Version, body.Data!), cancellationToken);
        return updated.IsSuccess ? NoContent() : Failure(updated);
    }
}
