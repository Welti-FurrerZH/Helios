using Helios.Modules.Item.Application.Items;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Item.Api;

/// <summary>Angaben eines Artikels beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateItemRequest(uint Version, ItemData Data);

/// <summary>
/// Maske «Artikel». Schreibende Aufrufe liefern den Artikel im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/item/items")]
public sealed class ItemsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string ItemByIdRoute = "Items.GetById";

    /// <summary>Artikel seitenweise, sortiert nach Artikelnummer und Bezeichnung.</summary>
    /// <param name="search">Teil der Bezeichnung oder einer der Artikelnummern.</param>
    /// <param name="isActive">Nur aktive (<c>true</c>) oder nur nicht aktive (<c>false</c>) Artikel; ohne Angabe alle.</param>
    /// <param name="groupId">Nur Artikel dieser Gruppe.</param>
    /// <param name="categoryId">Nur Artikel dieser Kategorie.</param>
    /// <param name="page">Seite, ab 1.</param>
    /// <param name="pageSize">Zeilen je Seite, höchstens 200.</param>
    [HttpGet]
    [ProducesResponseType<PagedResult<ItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] bool? isActive,
        [FromQuery] Guid? groupId,
        [FromQuery] Guid? categoryId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListItems(search, isActive, groupId, categoryId, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Artikel für die Auswahl in anderen Masken (Offerte, Auftrag, Rechnung, Lager, Preise),
    /// seitenweise. Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="search">Teil der Bezeichnung oder einer der Artikelnummern.</param>
    /// <param name="groupTypeNumber">Nur Artikel, deren Gruppe diesen Typ trägt (Nummer im Typ 1078).</param>
    /// <param name="groupId">Nur Artikel dieser Gruppe.</param>
    /// <param name="includeInactive">Auch nicht aktive Artikel.</param>
    /// <param name="includeHelperItems">Auch Hilfsartikel (Artikel mit einer 4. Artikelnummer).</param>
    /// <param name="page">Seite, ab 1.</param>
    /// <param name="pageSize">Zeilen je Seite, höchstens 200.</param>
    /// <param name="language">
    /// Sprache von Bezeichnung und Beschreibung (de, fr, it, en); ohne Angabe Deutsch. Fehlt ein
    /// Text in der Sprache, kommt der deutsche.
    /// </param>
    /// <param name="categoryId">Nur Artikel dieser Kategorie (Lager-Welle W2, VL-1; leer = alle).</param>
    [HttpGet("options")]
    [ProducesResponseType<PagedResult<ItemOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] string? search,
        [FromQuery] int? groupTypeNumber,
        [FromQuery] Guid? groupId,
        [FromQuery] bool includeInactive = false,
        [FromQuery] bool includeHelperItems = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedQuery.DefaultPageSize,
        [FromQuery] string? language = null,
        [FromQuery] Guid? categoryId = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new SearchItemOptions(search, groupTypeNumber, groupId, includeInactive, includeHelperItems, page, pageSize, language, CategoryId: categoryId),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Ein Artikel für eine andere Maske, auch wenn er nicht aktiv oder ein Hilfsartikel ist.
    /// Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="id">Id des Artikels.</param>
    /// <param name="language">
    /// Sprache von Bezeichnung und Beschreibung (de, fr, it, en); ohne Angabe Deutsch. Fehlt ein
    /// Text in der Sprache, kommt der deutsche.
    /// </param>
    /// <param name="cancellationToken">Abbruch der Anfrage.</param>
    [HttpGet("options/{id:guid}")]
    [ProducesResponseType<ItemOptionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Option(Guid id, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetItemOption(id, language), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Artikelkategorien für die Auswahlliste der Maske «Artikel». Verlangt nur eine Anmeldung.</summary>
    [HttpGet("category-options")]
    [ProducesResponseType<IReadOnlyList<ItemCategoryOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CategoryOptions(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListItemCategoryOptions(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = ItemByIdRoute)]
    [ProducesResponseType<ItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetItem(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<ItemDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] ItemData body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateItem(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetItem(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(ItemByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateItemRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateItem(id, body.Version, body.Data), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetItem(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht den Artikel. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteItem(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
