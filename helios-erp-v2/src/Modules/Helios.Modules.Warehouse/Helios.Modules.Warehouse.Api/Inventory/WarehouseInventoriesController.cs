using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Inventory;

/// <summary>
/// Maske «Lager Inventur» (Entwurf «Lager» 8.4 «L5»): Läufe suchen, anlegen und umbenennen, Zählungen von Hand,
/// Komprimieren, Vergleich und Verbuchen. Rechte und Bereich prüfen die Handler. Befehle antworten mit dem neu
/// gelesenen Lauf (gültige Versionsmarke); «verbuchen» antwortet mit dem Ergebnis der Buchung. Ein Lauf aus dem
/// Altsystem (<c>isHistory</c>) lässt sich nur ansehen und umbenennen.
/// </summary>
[Route("api/v1/warehouse/inventories")]
public sealed class WarehouseInventoriesController(ISender sender) : ApiController(sender)
{
    private const string RunByIdRoute = "WarehouseInventories.GetById";

    /// <summary>Sucht Läufe (R-L46), nach Bezeichnung sortiert, geblättert.</summary>
    [HttpGet(Name = "WarehouseInventories.Search")]
    [ProducesResponseType<PagedResult<InventoryRunRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] Guid? departmentId,
        [FromQuery] string? name,
        [FromQuery] DateOnly? date,
        [FromQuery] int? status,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SearchInventoryRuns(departmentId, name, date, status, page ?? 1, pageSize ?? InventoryLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Vorgaben der Maske: Recht «ändern», Bereich des Benutzers, Bereiche des Suchdialogs.</summary>
    [HttpGet("options", Name = "WarehouseInventories.Options")]
    [ProducesResponseType<InventoryOptionsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetInventoryOptions(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Der Lauf mit Vergleich und Inventurzeilen.</summary>
    [HttpGet("{id:guid}", Name = RunByIdRoute)]
    [ProducesResponseType<InventoryRunDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    /// <summary>Die Zählungen des Laufs («Inventar Journal»), geblättert.</summary>
    [HttpGet("{id:guid}/counts", Name = "WarehouseInventories.Counts")]
    [ProducesResponseType<PagedResult<InventoryCountDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Counts(
        Guid id,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListInventoryCounts(id, page ?? 1, pageSize ?? InventoryLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Lauf an (R-L40).</summary>
    [HttpPost(Name = "WarehouseInventories.Create")]
    [ProducesResponseType<InventoryRunDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateInventoryRunRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var created = await Sender.Send(new CreateInventoryRun(body.Name ?? string.Empty), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetInventoryRun(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(RunByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>«Bezeichnung ändern» (R-L45).</summary>
    [HttpPut("{id:guid}/name", Name = "WarehouseInventories.Rename")]
    [ProducesResponseType<InventoryRunDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Rename(Guid id, [FromBody] RenameInventoryRunRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var renamed = await Sender.Send(new RenameInventoryRun(id, body.Version, body.Name ?? string.Empty), cancellationToken);
        return renamed.IsFailed ? Failure(renamed) : await Current(id, cancellationToken);
    }

    /// <summary>«Zählung erfassen» (R-L41).</summary>
    [HttpPost("{id:guid}/counts", Name = "WarehouseInventories.AddCount")]
    [ProducesResponseType<InventoryRunDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddCount(Guid id, [FromBody] AddInventoryCountRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var added = await Sender.Send(
            new AddInventoryCount(id, body.LocationId, body.ItemId, body.Quantity, body.SerialNumber),
            cancellationToken);
        return added.IsFailed ? Failure(added) : await Current(id, cancellationToken);
    }

    /// <summary>Löscht eine Zählung im Status 1 (R-L41).</summary>
    [HttpDelete("{id:guid}/counts/{countId:guid}", Name = "WarehouseInventories.RemoveCount")]
    [ProducesResponseType<InventoryRunDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveCount(Guid id, Guid countId, CancellationToken cancellationToken)
    {
        var removed = await Sender.Send(new RemoveInventoryCount(id, countId), cancellationToken);
        return removed.IsFailed ? Failure(removed) : await Current(id, cancellationToken);
    }

    /// <summary>«Inventardaten komprimieren» (R-L42).</summary>
    [HttpPost("{id:guid}/compress", Name = "WarehouseInventories.Compress")]
    [ProducesResponseType<InventoryRunDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Compress(Guid id, [FromBody] CompressInventoryRunRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var compressed = await Sender.Send(new CompressInventoryRun(id, body.Version), cancellationToken);
        return compressed.IsFailed ? Failure(compressed) : await Current(id, cancellationToken);
    }

    /// <summary>
    /// «Speichern»: verbucht die Korrekturen (R-L44). Fehler je Zeile stehen in <c>issues</c> (Zeile = Stelle in
    /// <c>corrections</c>, ab 1); dann ist nichts verbucht. Lehnt der Buchungsweg erst einen späteren Teil ab
    /// (mehr als 200 Zeilen oder Aus- und Einlagerungen gemischt), antwortet der Server mit 422, damit sicher
    /// nichts gespeichert wird. Weicht die mitgesendete «Menge an Lager» oder «Menge Inventar» einer Zeile vom
    /// heutigen Stand ab, antwortet er mit 409. Jede dieser Meldungen nennt Stelle, Artikel und Lagerort.
    /// </summary>
    [HttpPost("{id:guid}/book", Name = "WarehouseInventories.Book")]
    [ProducesResponseType<StockBookingResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Book(Guid id, [FromBody] BookInventoryCorrectionsRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new BookInventoryCorrections(id, body.Version, body.Corrections ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetInventoryRun(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}

/// <summary>Körper von «neu».</summary>
/// <param name="Name">«Inventarlauf Bezeichnung».</param>
public sealed record CreateInventoryRunRequest(string? Name);

/// <summary>Körper von «Bezeichnung ändern».</summary>
/// <param name="Version">Versionsmarke beim Lesen.</param>
/// <param name="Name">Neue Bezeichnung.</param>
public sealed record RenameInventoryRunRequest(uint Version, string? Name);

/// <summary>Körper von «Zählung erfassen».</summary>
/// <param name="LocationId">Gezählter Ort.</param>
/// <param name="ItemId">Gezählter Artikel.</param>
/// <param name="Quantity">Gezählte Menge ab 0.</param>
/// <param name="SerialNumber">Seriennummer.</param>
public sealed record AddInventoryCountRequest(Guid LocationId, Guid ItemId, decimal Quantity, string? SerialNumber);

/// <summary>Körper von «komprimieren».</summary>
/// <param name="Version">Versionsmarke beim Lesen.</param>
public sealed record CompressInventoryRunRequest(uint Version);

/// <summary>Körper von «verbuchen».</summary>
/// <param name="Version">Versionsmarke beim Lesen.</param>
/// <param name="Corrections">Die Zeilen des Vergleichs mit ihrer Korrektur.</param>
public sealed record BookInventoryCorrectionsRequest(uint Version, IReadOnlyList<InventoryCorrectionInput>? Corrections);
