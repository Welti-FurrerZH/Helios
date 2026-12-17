using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;

/// <summary>
/// Gruppen des Lagerkunden im Portal (WR-P35; Original <c>api/Item/EditItemGroup</c>, <c>GetItemGroup</c>, <c>IT:456-578</c>).
/// Funktionen <c>itemgroups.read</c> und <c>itemgroups.edit</c>.
/// </summary>
[Route(PortalCatalogHttp.RoutePrefix + "/item-groups")]
[Authorize(AuthenticationSchemes = PortalCatalogHttp.SchemeName)]
[RequestSizeLimit(PortalCatalogHttp.MaxJsonRequestBytes)]
public sealed class PortalItemGroupsController(ISender sender) : ApiController(sender)
{
    /// <summary>Gruppen nach Reihenfolge und Name, gefiltert nach Nummer oder Name.</summary>
    [HttpGet("", Name = "PortalItemGroups.List")]
    [ProducesResponseType<IReadOnlyList<WmsNamedEntry>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] string? search, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalItemGroups(search), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt eine Gruppe an (201 mit der Id).</summary>
    [HttpPost("", Name = "PortalItemGroups.Create")]
    [ProducesResponseType<PortalCreated>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] WmsNamedEntryInput body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new SavePortalItemGroup(null, body), cancellationToken);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, new PortalCreated(result.Value)) : Failure(result);
    }

    /// <summary>Ändert eine Gruppe; fremd oder unbekannt: 404.</summary>
    [HttpPut("{id:guid}", Name = "PortalItemGroups.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid id, [FromBody] WmsNamedEntryInput body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new SavePortalItemGroup(id, body), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
