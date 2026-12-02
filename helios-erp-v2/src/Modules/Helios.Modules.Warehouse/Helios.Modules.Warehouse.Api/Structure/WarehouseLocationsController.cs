using Helios.Modules.Warehouse.Application.Structure;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Structure;

/// <summary>
/// Lagerorte der Maske «Lager» (Entwurf «Lager» 8.4 «L2», 6.5): Baum, Inhaltsliste, Eigenschaften,
/// Anlegen, Ändern, Umbenennen, Umhängen, Freigaben, Löschen, Container-/Liftvan-Listen und die
/// Ortsauswahl. Rechte und Sichtbereich prüfen die Handler. Befehle antworten mit dem neu gelesenen Ort
/// (gültige Versionsmarke).
/// </summary>
[Route("api/v1/warehouse/locations")]
public sealed class WarehouseLocationsController(ISender sender) : ApiController(sender)
{
    private const string LocationByIdRoute = "WarehouseLocations.GetById";

    /// <summary>Orte im Sichtbereich in der Reihenfolge des Baums.</summary>
    [HttpGet("tree", Name = "WarehouseLocations.Tree")]
    [ProducesResponseType<IReadOnlyList<LocationNodeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Tree(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetLocationTree(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Inhaltsliste des Orts (R-L11).</summary>
    [HttpGet("{id:guid}/content", Name = "WarehouseLocations.Content")]
    [ProducesResponseType<IReadOnlyList<ContentRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Content(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListLocationContent(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Container (5) bzw. Liftvans (6), nach Nummer, geblättert.</summary>
    [HttpGet("containers", Name = "WarehouseLocations.Containers")]
    [ProducesResponseType<PagedResult<ContainerRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Containers(
        [FromQuery] StorageLocationKind kind,
        [FromQuery] string? search,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListContainers(kind, search, page ?? 1, pageSize ?? ListContainers.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ortsauswahl (Entwurf «Lager» 6.5); <paramref name="kinds"/> mehrfach, z. B. <c>?kinds=4&amp;kinds=5</c>.</summary>
    [HttpGet("options", Name = "WarehouseLocations.Options")]
    [ProducesResponseType<PagedResult<LocationOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] StorageLocationKind[]? kinds,
        [FromQuery] string? search,
        [FromQuery] bool? stockOnly,
        [FromQuery] Guid? itemId,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SearchLocationOptions(
                kinds ?? [],
                search,
                stockOnly ?? false,
                itemId,
                page ?? 1,
                pageSize ?? SearchLocationOptions.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Eigenschaften des Orts.</summary>
    [HttpGet("{id:guid}", Name = LocationByIdRoute)]
    [ProducesResponseType<LocationDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetLocation(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Ort an.</summary>
    [HttpPost(Name = "WarehouseLocations.Create")]
    [ProducesResponseType<LocationDetailDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateLocationRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);

        // Fehlt «data», meldet der Validator des Befehls das Feld; hier wird nichts erfunden.
        var created = await Sender.Send(new CreateLocation(body.Kind, body.ParentId, body.Data!), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetLocation(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(LocationByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert die Eigenschaften.</summary>
    [HttpPut("{id:guid}", Name = "WarehouseLocations.Update")]
    [ProducesResponseType<LocationDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateLocationRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var updated = await Sender.Send(new UpdateLocation(id, body.Version, body.Data!), cancellationToken);
        return updated.IsFailed ? Failure(updated) : await Current(id, cancellationToken);
    }

    /// <summary>Benennt um (Container/Liftvan: Nummer).</summary>
    [HttpPut("{id:guid}/name", Name = "WarehouseLocations.Rename")]
    [ProducesResponseType<LocationDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Rename(Guid id, [FromBody] RenameLocationRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var renamed = await Sender.Send(new RenameLocation(id, body.Version, body.Name ?? string.Empty), cancellationToken);
        return renamed.IsFailed ? Failure(renamed) : await Current(id, cancellationToken);
    }

    /// <summary>Hängt um, checkt ein oder – ohne Ziel – aus.</summary>
    [HttpPost("{id:guid}/move", Name = "WarehouseLocations.Move")]
    [ProducesResponseType<LocationDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Move(Guid id, [FromBody] MoveLocationRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var moved = await Sender.Send(new MoveLocation(id, body.Version, body.TargetParentId), cancellationToken);
        return moved.IsFailed ? Failure(moved) : await Current(id, cancellationToken);
    }

    /// <summary>Ersetzt die Freigaben (Administrator).</summary>
    [HttpPut("{id:guid}/shares", Name = "WarehouseLocations.Shares")]
    [ProducesResponseType<LocationDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Shares(Guid id, [FromBody] SetLocationSharesRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var changed = await Sender.Send(new SetLocationShares(id, body.Version, body.DepartmentIds ?? []), cancellationToken);
        return changed.IsFailed ? Failure(changed) : await Current(id, cancellationToken);
    }

    /// <summary>Löscht weich (R-L04).</summary>
    [HttpDelete("{id:guid}", Name = "WarehouseLocations.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteLocation(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetLocation(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}

/// <summary>Körper von «anlegen».</summary>
/// <param name="Kind">Art.</param>
/// <param name="ParentId">Übergeordneter Ort; leer beim Lagerhaus und bei Container/Liftvan «nicht im Lager».</param>
/// <param name="Data">Die Felder.</param>
public sealed record CreateLocationRequest(StorageLocationKind Kind, Guid? ParentId, StorageLocationData? Data);

/// <summary>Körper von «ändern».</summary>
/// <param name="Version">Versionsmarke beim Lesen.</param>
/// <param name="Data">Die Felder.</param>
public sealed record UpdateLocationRequest(uint Version, StorageLocationData? Data);

/// <summary>Körper von «umbenennen».</summary>
/// <param name="Version">Versionsmarke beim Lesen.</param>
/// <param name="Name">Neuer Name bzw. neue Nummer.</param>
public sealed record RenameLocationRequest(uint Version, string? Name);

/// <summary>Körper von «umhängen».</summary>
/// <param name="Version">Versionsmarke beim Lesen.</param>
/// <param name="TargetParentId">Neuer übergeordneter Ort; leer = auschecken.</param>
public sealed record MoveLocationRequest(uint Version, Guid? TargetParentId);

/// <summary>Körper von «Bereiche zuordnen».</summary>
/// <param name="Version">Versionsmarke beim Lesen.</param>
/// <param name="DepartmentIds">Die Bereiche.</param>
public sealed record SetLocationSharesRequest(uint Version, IReadOnlyList<Guid>? DepartmentIds);
