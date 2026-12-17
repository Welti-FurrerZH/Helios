using Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Shared.Api;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using FluentResults;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;

/// <summary>
/// Artikel im Portal mit Bildern (Entwurf «Kundenportal» 6.4; Original <c>api/Item/EditItem</c>, <c>GetItem</c>, <c>IT:29-454</c>).
/// Funktionen <c>items.read</c> und <c>items.edit</c> prüfen die Handler (WR-P14), immer im Lagerkunden des Kontos (WR-P23).
/// Bilder über eigene Endpunkte statt Base64 im Artikel (WR-P32).
/// </summary>
[Route(PortalCatalogHttp.RoutePrefix + "/items")]
[Authorize(AuthenticationSchemes = PortalCatalogHttp.SchemeName)]
[RequestSizeLimit(PortalCatalogHttp.MaxJsonRequestBytes)]
public sealed class PortalItemsController(ISender sender) : ApiController(sender)
{
    private const string ItemByIdRoute = "PortalItems.Get";

    private static readonly string[] ImageTypes = [WmsPictureFormat.Jpeg, WmsPictureFormat.Png, WmsPictureFormat.Gif, WmsPictureFormat.Bmp];

    /// <summary>Artikel des Lagerkunden mit Bestand, reserviert, verfügbar; Preise nach WR-P34 (WR-P30, WR-P31).</summary>
    [HttpGet("", Name = "PortalItems.Search")]
    [ProducesResponseType<PagedResult<PortalItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] PortalItemSearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(request.ToQuery(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Artikel; fremd, unbekannt oder inaktiv: 404.</summary>
    [HttpGet("{id:guid}", Name = ItemByIdRoute)]
    [ProducesResponseType<PortalItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPortalItem(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Artikel an (WR-P33; 201 mit dem Artikel).</summary>
    [HttpPost("", Name = "PortalItems.Create")]
    [ProducesResponseType<PortalItemDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] WmsItemInput body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var created = await Sender.Send(new SavePortalItem(null, null, body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetPortalItem(created.Value), cancellationToken);
        return current.IsSuccess ? CreatedAtRoute(ItemByIdRoute, new { id = created.Value }, current.Value) : Failure(current);
    }

    /// <summary>Ändert einen Artikel (WR-P33; Versionsmarke im Körper); die Bilder bleiben unberührt (WF-P14).</summary>
    [HttpPut("{id:guid}", Name = "PortalItems.Update")]
    [ProducesResponseType<PortalItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdatePortalItemRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var updated = await Sender.Send(new SavePortalItem(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetPortalItem(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Inhalt eines Bildes als Vorschau oder Original (Vorgabe); <c>Cache-Control: private</c>.</summary>
    [HttpGet("{id:guid}/pictures/{pictureId:guid}", Name = "PortalItems.Picture")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "image/jpeg", "image/png", "image/gif", "image/bmp")]
    public async Task<IActionResult> Picture(Guid id, Guid pictureId, [FromQuery] WmsPictureSize? size, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new OpenPortalItemPicture(id, pictureId, size ?? WmsPictureSize.Original), cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        Response.Headers[HeaderNames.CacheControl] = "private, max-age=300";
        Response.Headers[HeaderNames.ContentSecurityPolicy] = "default-src 'none'; sandbox";
        var contentType = ImageTypes.Contains(result.Value.ContentType, StringComparer.OrdinalIgnoreCase)
            ? result.Value.ContentType
            : "application/octet-stream";
        return File(result.Value.Content, contentType);
    }

    /// <summary>
    /// Hängt ein Bild an (multipart, Feld <c>file</c>, dazu <c>description</c>): nur JPEG oder PNG, höchstens
    /// <c>MaxUploadMegabytes</c> (413), Anfrage höchstens <c>MaxRequestMegabytes</c> (413; WR-P32, WR-P60). 201 mit der Id
    /// des Bildes.
    /// </summary>
    [HttpPost("{id:guid}/pictures", Name = "PortalItems.AddPicture")]
    [Consumes("multipart/form-data")]
    [PortalUploadLimit]
    [ProducesResponseType<PortalCreated>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddPicture(
        Guid id,
        IFormFile? file,
        [FromForm] string? description,
        [FromServices] PortalSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (file is null || file.Length == 0)
        {
            return PortalCatalogHttp.Failure(Result.Fail(new ValidationError("file", "Bitte ein Bild anhängen.")), HttpContext);
        }

        var limit = Math.Max(1, settings.MaxUploadMegabytes) * PortalCatalogLimits.BytesPerMegabyte;
        if (file.Length > limit)
        {
            return PortalCatalogHttp.Failure(
                Result.Fail(PortalErrors.UploadTooLarge($"Ein Bild ist höchstens {limit / PortalCatalogLimits.BytesPerMegabyte} MB gross.")),
                HttpContext);
        }

        byte[] content;
        await using (var stream = file.OpenReadStream())
        {
            using var buffer = new MemoryStream(checked((int)file.Length));
            await stream.CopyToAsync(buffer, cancellationToken);
            content = buffer.ToArray();
        }

        var added = await Sender.Send(
            new AddPortalItemPicture(id, file.FileName, file.ContentType, description ?? string.Empty, content),
            cancellationToken);
        return added.IsSuccess
            ? CreatedAtRoute("PortalItems.Picture", new { id, pictureId = added.Value }, new PortalCreated(added.Value))
            : PortalCatalogHttp.Failure(added, HttpContext);
    }

    /// <summary>Entfernt ein Bild (WR-P32).</summary>
    [HttpDelete("{id:guid}/pictures/{pictureId:guid}", Name = "PortalItems.RemovePicture")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemovePicture(Guid id, Guid pictureId, CancellationToken cancellationToken)
    {
        var removed = await Sender.Send(new RemovePortalItemPicture(id, pictureId), cancellationToken);
        return removed.IsSuccess ? NoContent() : Failure(removed);
    }
}

/// <summary>Filter, Seite und Sortierung von <c>GET items</c> (WR-P30, WR-P31).</summary>
public sealed record PortalItemSearchRequest
{
    public Guid? ItemId { get; init; }

    public string? Number { get; init; }

    public Guid? GroupId { get; init; }

    public Guid? ManufacturerId { get; init; }

    public string? Search { get; init; }

    public bool? OnlyAvailable { get; init; }

    public bool? OnlyReserved { get; init; }

    public int? Page { get; init; }

    public int? PageSize { get; init; }

    /// <summary><c>number</c>, <c>name</c>, <c>group</c> oder <c>available</c>.</summary>
    public string? SortBy { get; init; }

    public bool? Descending { get; init; }

    /// <summary>Die Abfrage mit den Vorgaben (Seite 1, 100 Zeilen, Artikel-Nr. aufsteigend).</summary>
    public PortalItemQuery ToQuery() => new(
        ItemId,
        Number,
        GroupId,
        ManufacturerId,
        Search,
        OnlyAvailable ?? false,
        OnlyReserved ?? false,
        Page ?? 1,
        PageSize ?? PortalCatalogLimits.DefaultPageSize,
        SortBy,
        Descending ?? false);
}

/// <summary>Ändern: Versionsmarke und Felder.</summary>
public sealed record UpdatePortalItemRequest(uint Version, WmsItemInput? Data);
