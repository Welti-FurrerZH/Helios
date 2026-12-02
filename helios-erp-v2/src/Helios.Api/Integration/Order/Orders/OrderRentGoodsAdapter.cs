using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using MediatR;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Order.Orders;

/// <summary>
/// Adapter des Ports <see cref="IOrderRentGoods"/> (Auftrag → Mietkonto; Entwurf Mietkonto VM-5, R-44,
/// AE R-39): fragt nur das Angebot <see cref="GetOrderRentGoods"/>. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Scheitert die Abfrage, meldet der Adapter «unbekannt» (<c>null</c>) und schreibt eine Warnung ins
/// Protokoll (nur die Fehlercodes): Der Debitor bleibt dann änderbar wie ohne Mietkonto.
/// </remarks>
internal sealed class OrderRentGoodsAdapter(ISender sender, ILogger<OrderRentGoodsAdapter> logger) : IOrderRentGoods
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<bool?> HasOpenGoodsAsync(Guid orderId, CancellationToken cancellationToken)
    {
        if (orderId == Guid.Empty)
        {
            return false;
        }

        var goods = await sender.Send(new GetOrderRentGoods(orderId), cancellationToken);
        if (goods.IsSuccess)
        {
            return goods.Value;
        }

        var codes = string.Join(", ", goods.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name));
        logger.LogWarning(
            "Die Abfrage {Query} ist gescheitert ({Codes}); offene Güter des Auftrags gelten als unbekannt.",
            nameof(GetOrderRentGoods),
            codes);
        return null;
    }
}
