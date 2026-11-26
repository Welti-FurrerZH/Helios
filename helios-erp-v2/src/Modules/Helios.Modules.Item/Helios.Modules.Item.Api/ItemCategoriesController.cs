using Helios.Modules.Item.Application.Categories;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Item.Api;

/// <summary>Angaben einer Artikelkategorie beim Anlegen.</summary>
public sealed record ItemCategoryRequest(string? Number, string Name);

/// <summary>Angaben einer Artikelkategorie beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateItemCategoryRequest(uint Version, string? Number, string Name);

/// <summary>
/// Maske «Artikelkategorie». Schreibende Aufrufe liefern die Kategorie im Stand nach dem
/// Speichern zurück.
/// </summary>
[Route("api/v1/item/categories")]
public sealed class ItemCategoriesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string CategoryByIdRoute = "ItemCategories.GetById";

    /// <summary>Alle Artikelkategorien, sortiert nach Bezeichnung.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ItemCategoryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListItemCategories(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = CategoryByIdRoute)]
    [ProducesResponseType<ItemCategoryDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetItemCategory(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<ItemCategoryDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] ItemCategoryRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateItemCategory(body.Number, body.Name), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetItemCategory(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(CategoryByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ItemCategoryDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateItemCategoryRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateItemCategory(id, body.Version, body.Number, body.Name), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetItemCategory(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Artikelkategorie. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteItemCategory(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
