using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Warehouse.Api.Wms.Items;

/// <summary>
/// Maske «Kundenartikel» (Entwurf «WMS-Kern» 8.4): Liste mit Bestand und Reservierung, Lesen, Anlegen, Ändern, Löschen
/// und Bilder. Die Rechte prüfen die Handler (<c>warehouse.wms.items.*</c>).
/// </summary>
[Route("api/v1/warehouse/wms/items")]
public sealed class WmsItemsController(ISender sender) : ApiController(sender)
{
    /// <summary>Höchste Grösse der Anfrage beim Hochladen eines Bildes: 10 MB als Base64 samt Rahmen.</summary>
    public const long PictureRequestLimitBytes = 15 * 1024 * 1024;

    private const string ItemByIdRoute = "WmsItems.GetById";

    /// <summary>Kundenartikel eines Lagerkunden (WR-62: Bestand, reserviert, verfügbar).</summary>
    [HttpGet(Name = "WmsItems.Search")]
    [ProducesResponseType<PagedResult<WmsItemRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] Guid clientId,
        [FromQuery] string? search,
        [FromQuery] Guid? groupId,
        [FromQuery] Guid? categoryId,
        [FromQuery] string? serialNumber,
        [FromQuery] bool? onlyActive,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SearchWmsItems(clientId, search, groupId, categoryId, serialNumber, onlyActive ?? false, page ?? 1, pageSize ?? WmsItemLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Kundenartikel mit Bildern.</summary>
    [HttpGet("{id:guid}", Name = ItemByIdRoute)]
    [ProducesResponseType<WmsItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsItem(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Kundenartikel an (WR-10 bis WR-12).</summary>
    [HttpPost(Name = "WmsItems.Create")]
    [ProducesResponseType<WmsItemDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateWmsItemRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var created = await Sender.Send(new SaveWmsItem(body.ClientId, null, null, body.Data!), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetWmsItem(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(ItemByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert einen Kundenartikel (WR-10 bis WR-13); verlangt die Versionsmarke.</summary>
    [HttpPut("{id:guid}", Name = "WmsItems.Update")]
    [ProducesResponseType<WmsItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateWmsItemRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var updated = await Sender.Send(new SaveWmsItem(body.ClientId, id, body.Version, body.Data!), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht einen Kundenartikel weich (WR-14).</summary>
    [HttpDelete("{id:guid}", Name = "WmsItems.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteWmsItem(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>
    /// Hängt ein Bild an (WR-16): JPEG, PNG, GIF oder BMP, an den ersten Bytes erkannt, höchstens 10 MB (Einstellung);
    /// die Bytes als Base64 im JSON. Liefert den Kundenartikel.
    /// </summary>
    [HttpPost("{id:guid}/pictures", Name = "WmsItems.AddPicture")]
    [RequestSizeLimit(PictureRequestLimitBytes)]
    [ProducesResponseType<WmsItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddPicture(Guid id, [FromBody] WmsItemPictureRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var added = await Sender.Send(
            new UploadWmsItemPicture(id, body.FileName ?? string.Empty, body.ContentType ?? string.Empty, body.Description ?? string.Empty, body.Content ?? []),
            cancellationToken);
        return added.IsSuccess ? await Current(id, cancellationToken) : Failure(added);
    }

    /// <summary>Inhalt eines Bildes (Original).</summary>
    [HttpGet("{id:guid}/pictures/{pictureId:guid}/content", Name = "WmsItems.PictureContent")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "image/jpeg", "image/png", "image/gif", "image/bmp")]
    public async Task<IActionResult> PictureContent(Guid id, Guid pictureId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsItemPictureContent(id, pictureId), cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    /// <summary>Entfernt ein Bild.</summary>
    [HttpDelete("{id:guid}/pictures/{pictureId:guid}", Name = "WmsItems.DeletePicture")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeletePicture(Guid id, Guid pictureId, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteWmsItemPicture(id, pictureId), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetWmsItem(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}

/// <summary>Anlegen: Lagerkunde und Felder.</summary>
public sealed record CreateWmsItemRequest(Guid ClientId, WmsItemInput? Data);

/// <summary>Ändern: Lagerkunde (zur Prüfung), Versionsmarke und Felder.</summary>
public sealed record UpdateWmsItemRequest(Guid ClientId, uint Version, WmsItemInput? Data);

/// <summary>Neues Bild: Dateiname, Medientyp (nur Information; massgebend sind die ersten Bytes), Beschreibung, Inhalt als Base64.</summary>
public sealed record WmsItemPictureRequest(string? FileName, string? ContentType, string? Description, byte[]? Content);
