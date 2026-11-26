using Helios.Modules.Item.Application.Groups;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Item.Api;

/// <summary>Angaben einer Artikelgruppe beim Anlegen.</summary>
/// <param name="TypeNumber">Nummer des Werts im Typ «Artikelgruppentyp» (Gruppenschlüssel 1078); 0 = kein Typ.</param>
public sealed record ItemGroupRequest(
    int TypeNumber,
    string? Number,
    string Name,
    int SortOrder,
    bool IsOrderable,
    bool IsAccessories,
    bool IsWarehouseRent);

/// <summary>Angaben einer Artikelgruppe beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateItemGroupRequest(
    uint Version,
    int TypeNumber,
    string? Number,
    string Name,
    int SortOrder,
    bool IsOrderable,
    bool IsAccessories,
    bool IsWarehouseRent);

/// <summary>
/// Maske «Artikelgruppe». Schreibende Aufrufe liefern die Gruppe im Stand nach dem
/// Speichern zurück.
/// </summary>
[Route("api/v1/item/groups")]
public sealed class ItemGroupsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string GroupByIdRoute = "ItemGroups.GetById";

    /// <summary>Alle Artikelgruppen, sortiert nach Sortierung und Beschreibung.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ItemGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListItemGroups(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Artikelgruppen für Auswahllisten anderer Masken (Artikel, Preise, Lager). Verlangt nur
    /// eine Anmeldung.
    /// </summary>
    /// <param name="typeNumber">Nur Gruppen dieses Typs (Nummer im Typ 1078); ohne Angabe alle.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<ItemGroupOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options([FromQuery] int? typeNumber, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListItemGroupOptions(typeNumber), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GroupByIdRoute)]
    [ProducesResponseType<ItemGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetItemGroup(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<ItemGroupDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] ItemGroupRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateItemGroup(
                body.TypeNumber,
                body.Number,
                body.Name,
                body.SortOrder,
                body.IsOrderable,
                body.IsAccessories,
                body.IsWarehouseRent),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetItemGroup(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GroupByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ItemGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateItemGroupRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateItemGroup(
                id,
                body.Version,
                body.TypeNumber,
                body.Number,
                body.Name,
                body.SortOrder,
                body.IsOrderable,
                body.IsAccessories,
                body.IsWarehouseRent),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetItemGroup(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Artikelgruppe. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteItemGroup(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
