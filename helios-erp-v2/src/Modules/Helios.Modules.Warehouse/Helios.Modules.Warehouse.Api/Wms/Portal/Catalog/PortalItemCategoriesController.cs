using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;

/// <summary>
/// Kategorien des Lagerkunden im Portal (WR-P35; Original <c>api/Item/EditItemCategory</c>, <c>GetItemCategory</c>,
/// <c>IT:580-701</c>). Funktionen <c>itemcategories.read</c> und <c>itemcategories.edit</c>.
/// </summary>
[Route(PortalCatalogHttp.RoutePrefix + "/item-categories")]
[Authorize(AuthenticationSchemes = PortalCatalogHttp.SchemeName)]
[RequestSizeLimit(PortalCatalogHttp.MaxJsonRequestBytes)]
public sealed class PortalItemCategoriesController(ISender sender) : ApiController(sender)
{
    /// <summary>Kategorien nach Name, gefiltert nach Nummer oder Name.</summary>
    [HttpGet("", Name = "PortalItemCategories.List")]
    [ProducesResponseType<IReadOnlyList<WmsNamedEntry>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] string? search, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalItemCategories(search), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt eine Kategorie an (201 mit der Id).</summary>
    [HttpPost("", Name = "PortalItemCategories.Create")]
    [ProducesResponseType<PortalCreated>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] WmsNamedEntryInput body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new SavePortalItemCategory(null, body), cancellationToken);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, new PortalCreated(result.Value)) : Failure(result);
    }

    /// <summary>Ändert eine Kategorie; fremd oder unbekannt: 404.</summary>
    [HttpPut("{id:guid}", Name = "PortalItemCategories.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid id, [FromBody] WmsNamedEntryInput body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new SavePortalItemCategory(id, body), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
