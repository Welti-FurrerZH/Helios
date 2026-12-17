using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;

/// <summary>
/// Hersteller des Lagerkunden im Portal (WR-P35; Original <c>api/Item/EditManufacturer</c>, <c>GetManufacturer</c>,
/// <c>IT:703-817</c>; nur das Portal pflegt Hersteller, F-WM-9). Lesen mit eigener Funktion <c>manufacturers.read</c> (WR-P17),
/// Ändern mit <c>manufacturers.edit</c>.
/// </summary>
[Route(PortalCatalogHttp.RoutePrefix + "/manufacturers")]
[Authorize(AuthenticationSchemes = PortalCatalogHttp.SchemeName)]
[RequestSizeLimit(PortalCatalogHttp.MaxJsonRequestBytes)]
public sealed class PortalManufacturersController(ISender sender) : ApiController(sender)
{
    /// <summary>Hersteller nach Firma und Name, gefiltert nach Firma («enthält»).</summary>
    [HttpGet("", Name = "PortalManufacturers.List")]
    [ProducesResponseType<IReadOnlyList<WmsManufacturerView>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] string? company, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalManufacturers(company), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Hersteller an (201 mit der Id).</summary>
    [HttpPost("", Name = "PortalManufacturers.Create")]
    [ProducesResponseType<PortalCreated>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] WmsManufacturerInput body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new SavePortalManufacturer(null, body), cancellationToken);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, new PortalCreated(result.Value)) : Failure(result);
    }

    /// <summary>Ändert einen Hersteller; fremd oder unbekannt: 404.</summary>
    [HttpPut("{id:guid}", Name = "PortalManufacturers.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid id, [FromBody] WmsManufacturerInput body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new SavePortalManufacturer(id, body), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
