using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;

/// <summary>
/// Preisberechnung im Portal (WR-P36; Original <c>api/Item/GetItemPrice</c>, <c>IT:819-890</c>). Funktion <c>prices.calculate</c>;
/// rechnet nur, speichert nichts (POST, weil die Positionen im Körper stehen).
/// </summary>
[Route(PortalCatalogHttp.RoutePrefix + "/prices")]
[Authorize(AuthenticationSchemes = PortalCatalogHttp.SchemeName)]
[RequestSizeLimit(PortalCatalogHttp.MaxJsonRequestBytes)]
public sealed class PortalPricesController(ISender sender) : ApiController(sender)
{
    /// <summary>Preis und Betrag je Position.</summary>
    [HttpPost("calculate", Name = "PortalPrices.Calculate")]
    [ProducesResponseType<IReadOnlyList<WmsPriceLine>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Calculate([FromBody] WmsPriceRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new CalculatePortalPrices(body), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
