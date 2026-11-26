using Helios.Modules.Order.Application.Claims;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Order.Api;

/// <summary>Antwort auf das Anlegen eines Schadenfalls: seine Id.</summary>
public sealed record OrderClaimCreatedResponse(Guid Id);

/// <summary>Angaben eines Schadenfalls mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateOrderClaimRequest(uint Version, OrderClaimData? Data);

/// <summary>
/// Reiter «Schadenfall» des Auftrags (Entwurf Auftrag 8.3, Paket 7): Schadenfälle mit Journal (das
/// Journal nur lesend; es entsteht nach R-40). Rechte prüft der Server (<c>order.orders.*</c>).
/// </summary>
[Route("api/v1/order/orders/{orderId:guid}")]
public sealed class OrderClaimsController(ISender sender) : ApiController(sender)
{
    private const string ListRoute = "OrderClaims.List";

    /// <summary>Die Schadenfälle des Auftrags samt Journal.</summary>
    [HttpGet("claims", Name = ListRoute)]
    [ProducesResponseType<OrderClaimListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOrderClaims(orderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Neuer Schadenfall; ohne Angaben leer.</summary>
    [HttpPost("claims", Name = "OrderClaims.Add")]
    [ProducesResponseType<OrderClaimCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Add(Guid orderId, [FromBody] OrderClaimData? body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new AddOrderClaim(orderId, body), cancellationToken);
        return created.IsSuccess
            ? CreatedAtRoute(ListRoute, new { orderId }, new OrderClaimCreatedResponse(created.Value))
            : Failure(created);
    }

    /// <summary>Ändert einen Schadenfall; das Journal führt der Server.</summary>
    [HttpPut("claims/{claimId:guid}", Name = "OrderClaims.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid orderId, Guid claimId, [FromBody] UpdateOrderClaimRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateOrderClaim(orderId, claimId, body.Version, body.Data!), cancellationToken);
        return updated.IsSuccess ? NoContent() : Failure(updated);
    }

    /// <summary>Löscht einen Schadenfall (weich, mit Journal).</summary>
    [HttpDelete("claims/{claimId:guid}", Name = "OrderClaims.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid orderId, Guid claimId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteOrderClaim(orderId, claimId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
