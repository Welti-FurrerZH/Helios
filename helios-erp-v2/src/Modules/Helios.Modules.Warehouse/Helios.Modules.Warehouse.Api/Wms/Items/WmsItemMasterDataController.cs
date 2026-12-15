using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Items;

/// <summary>
/// Gruppen, Kategorien und Hersteller je Lagerkunde (Masken «Kundenartikel-Gruppe», «Kundenartikel-Kategorie»,
/// «Hersteller»; Entwurf «WMS-Kern» 8.4). Die Rechte prüfen die Handler.
/// </summary>
[Route("api/v1/warehouse/wms/clients/{clientId:guid}")]
public sealed class WmsItemMasterDataController(ISender sender) : ApiController(sender)
{
    /// <summary>Gruppen des Lagerkunden nach Reihenfolge und Name.</summary>
    [HttpGet("groups", Name = "WmsItemGroups.List")]
    [ProducesResponseType<IReadOnlyList<WmsItemGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListGroups(Guid clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsItemGroups(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt eine Gruppe an (WR-15); liefert die Liste.</summary>
    [HttpPost("groups", Name = "WmsItemGroups.Create")]
    [ProducesResponseType<IReadOnlyList<WmsItemGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateGroup(Guid clientId, [FromBody] WmsNamedEntryInput body, CancellationToken cancellationToken)
    {
        var saved = await Sender.Send(new SaveWmsItemGroup(clientId, null, body), cancellationToken);
        return saved.IsSuccess ? await ListGroups(clientId, cancellationToken) : Failure(saved);
    }

    /// <summary>Ändert eine Gruppe (WR-15); liefert die Liste.</summary>
    [HttpPut("groups/{id:guid}", Name = "WmsItemGroups.Update")]
    [ProducesResponseType<IReadOnlyList<WmsItemGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateGroup(Guid clientId, Guid id, [FromBody] WmsNamedEntryInput body, CancellationToken cancellationToken)
    {
        var saved = await Sender.Send(new SaveWmsItemGroup(clientId, id, body), cancellationToken);
        return saved.IsSuccess ? await ListGroups(clientId, cancellationToken) : Failure(saved);
    }

    /// <summary>Löscht eine Gruppe, nur ohne Kundenartikel (WR-15).</summary>
    [HttpDelete("groups/{id:guid}", Name = "WmsItemGroups.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteGroup(Guid clientId, Guid id, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteWmsItemGroup(clientId, id), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>Kategorien des Lagerkunden nach Name.</summary>
    [HttpGet("categories", Name = "WmsItemCategories.List")]
    [ProducesResponseType<IReadOnlyList<WmsItemCategoryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListCategories(Guid clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsItemCategories(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt eine Kategorie an (WR-15); liefert die Liste.</summary>
    [HttpPost("categories", Name = "WmsItemCategories.Create")]
    [ProducesResponseType<IReadOnlyList<WmsItemCategoryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateCategory(Guid clientId, [FromBody] WmsNamedEntryInput body, CancellationToken cancellationToken)
    {
        var saved = await Sender.Send(new SaveWmsItemCategory(clientId, null, body), cancellationToken);
        return saved.IsSuccess ? await ListCategories(clientId, cancellationToken) : Failure(saved);
    }

    /// <summary>Ändert eine Kategorie (WR-15); liefert die Liste.</summary>
    [HttpPut("categories/{id:guid}", Name = "WmsItemCategories.Update")]
    [ProducesResponseType<IReadOnlyList<WmsItemCategoryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateCategory(Guid clientId, Guid id, [FromBody] WmsNamedEntryInput body, CancellationToken cancellationToken)
    {
        var saved = await Sender.Send(new SaveWmsItemCategory(clientId, id, body), cancellationToken);
        return saved.IsSuccess ? await ListCategories(clientId, cancellationToken) : Failure(saved);
    }

    /// <summary>Löscht eine Kategorie, nur ohne Kundenartikel und Preise (WR-15).</summary>
    [HttpDelete("categories/{id:guid}", Name = "WmsItemCategories.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteCategory(Guid clientId, Guid id, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteWmsItemCategory(clientId, id), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>Hersteller des Lagerkunden nach Firma.</summary>
    [HttpGet("manufacturers", Name = "WmsManufacturers.List")]
    [ProducesResponseType<IReadOnlyList<WmsManufacturerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListManufacturers(Guid clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsManufacturers(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Hersteller an; liefert die Liste.</summary>
    [HttpPost("manufacturers", Name = "WmsManufacturers.Create")]
    [ProducesResponseType<IReadOnlyList<WmsManufacturerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateManufacturer(Guid clientId, [FromBody] WmsManufacturerInput body, CancellationToken cancellationToken)
    {
        var saved = await Sender.Send(new SaveWmsManufacturer(clientId, null, body), cancellationToken);
        return saved.IsSuccess ? await ListManufacturers(clientId, cancellationToken) : Failure(saved);
    }

    /// <summary>Ändert einen Hersteller; liefert die Liste.</summary>
    [HttpPut("manufacturers/{id:guid}", Name = "WmsManufacturers.Update")]
    [ProducesResponseType<IReadOnlyList<WmsManufacturerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateManufacturer(Guid clientId, Guid id, [FromBody] WmsManufacturerInput body, CancellationToken cancellationToken)
    {
        var saved = await Sender.Send(new SaveWmsManufacturer(clientId, id, body), cancellationToken);
        return saved.IsSuccess ? await ListManufacturers(clientId, cancellationToken) : Failure(saved);
    }

    /// <summary>Löscht einen Hersteller, nur ohne Kundenartikel.</summary>
    [HttpDelete("manufacturers/{id:guid}", Name = "WmsManufacturers.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteManufacturer(Guid clientId, Guid id, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteWmsManufacturer(clientId, id), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
