using Helios.Modules.Warehouse.Application.Structure;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Structure;

/// <summary>
/// Angebote des Lagers an andere Masken (Entwurf «Lager» 6.5): Bestand je Artikel und die Fähigkeiten.
/// Verlangen nur eine Anmeldung.
/// </summary>
[Route("api/v1/warehouse")]
public sealed class WarehouseStockController(ISender sender) : ApiController(sender)
{
    /// <summary>Bestand und Verfügbarkeit im Bereich je Artikel (R-L51); höchstens 500 Artikel.</summary>
    [HttpPost("stock/by-items", Name = "WarehouseStock.ByItems")]
    [ProducesResponseType<IReadOnlyList<ItemStockDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ByItems([FromBody] ItemStockRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new GetItemStock(body.ItemIds ?? [], body.DepartmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Welche Teile des Hosts angeschlossen sind.</summary>
    [HttpGet("capabilities", Name = "Warehouse.Capabilities")]
    [ProducesResponseType<WarehouseCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWarehouseCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>Körper von «Bestand je Artikel».</summary>
/// <param name="ItemIds">Die Artikel.</param>
/// <param name="DepartmentId">Bereich; leer = Bereich des Benutzers.</param>
public sealed record ItemStockRequest(IReadOnlyList<Guid>? ItemIds, Guid? DepartmentId);
