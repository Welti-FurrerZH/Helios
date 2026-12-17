using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;

/// <summary>
/// Typen einer freigegebenen Gruppe (WR-P29; Original <c>api/Type/GetType</c>, <c>TY:22-99</c>). Funktion <c>types.read</c>;
/// eine nicht freigegebene Gruppe ergibt 404.
/// </summary>
[Route(PortalCatalogHttp.RoutePrefix + "/types")]
[Authorize(AuthenticationSchemes = PortalCatalogHttp.SchemeName)]
public sealed class PortalTypesController(ISender sender) : ApiController(sender)
{
    /// <summary>Werte der Gruppe in der Sprache des Kontos, nach Nummer.</summary>
    [HttpGet("{group:int}", Name = "PortalTypes.List")]
    [ProducesResponseType<IReadOnlyList<PortalTypeValue>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(int group, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalTypes(group), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
