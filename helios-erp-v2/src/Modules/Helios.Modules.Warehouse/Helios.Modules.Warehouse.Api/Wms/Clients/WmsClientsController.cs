using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Clients;

/// <summary>
/// Maske «Lagerkunde» (Entwurf «WMS-Kern» 8.4): Liste, Lesen, Anlegen, Ändern, Löschen, Sparten. Die Rechte prüfen die
/// Handler (<c>warehouse.wms.clients.*</c>).
/// </summary>
[Route("api/v1/warehouse/wms/clients")]
public sealed class WmsClientsController(ISender sender) : ApiController(sender)
{
    private const string ClientByIdRoute = "WmsClients.GetById";

    /// <summary>Lagerkunden, gesucht in Nummer, Kürzel und Name, nach Nummer, geblättert.</summary>
    [HttpGet(Name = "WmsClients.Search")]
    [ProducesResponseType<PagedResult<WmsClientRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] string? search,
        [FromQuery] bool? includeDeleted,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SearchWmsClients(search, includeDeleted ?? false, page ?? 1, pageSize ?? WmsClientLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Lagerkunde mit Sparten und Texten.</summary>
    [HttpGet("{id:guid}", Name = ClientByIdRoute)]
    [ProducesResponseType<WmsClientDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsClient(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Lagerkunden an (WR-01, WR-02).</summary>
    [HttpPost(Name = "WmsClients.Create")]
    [ProducesResponseType<WmsClientDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] WmsClientInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new SaveWmsClient(null, null, body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetWmsClient(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(ClientByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert einen Lagerkunden; verlangt die Versionsmarke des gelesenen Stands.</summary>
    [HttpPut("{id:guid}", Name = "WmsClients.Update")]
    [ProducesResponseType<WmsClientDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateWmsClientRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var updated = await Sender.Send(new SaveWmsClient(id, body.Version, body.Data!), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht einen Lagerkunden weich, nur ohne Bestand und offene Kundenartikel-Zeilen (WR-04).</summary>
    [HttpDelete("{id:guid}", Name = "WmsClients.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteWmsClient(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>Legt eine Sparte an (WR-03); liefert den Lagerkunden.</summary>
    [HttpPost("{id:guid}/branches", Name = "WmsClients.AddBranch")]
    [ProducesResponseType<WmsClientDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddBranch(Guid id, [FromBody] WmsClientBranchRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var saved = await Sender.Send(
            new SaveWmsClientBranch(id, null, body.Number, body.Abbreviation ?? string.Empty, body.Name ?? string.Empty, body.Notes ?? string.Empty),
            cancellationToken);
        return saved.IsSuccess ? await Current(id, cancellationToken) : Failure(saved);
    }

    /// <summary>Ändert eine Sparte (WR-03); liefert den Lagerkunden.</summary>
    [HttpPut("{id:guid}/branches/{branchId:guid}", Name = "WmsClients.UpdateBranch")]
    [ProducesResponseType<WmsClientDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateBranch(Guid id, Guid branchId, [FromBody] WmsClientBranchRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var saved = await Sender.Send(
            new SaveWmsClientBranch(id, branchId, body.Number, body.Abbreviation ?? string.Empty, body.Name ?? string.Empty, body.Notes ?? string.Empty),
            cancellationToken);
        return saved.IsSuccess ? await Current(id, cancellationToken) : Failure(saved);
    }

    /// <summary>Löscht eine Sparte weich, nur ohne WMS-Aufträge (WR-03).</summary>
    [HttpDelete("{id:guid}/branches/{branchId:guid}", Name = "WmsClients.DeleteBranch")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteBranch(Guid id, Guid branchId, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteWmsClientBranch(id, branchId), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetWmsClient(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}

/// <summary>Ändern: Versionsmarke und Felder.</summary>
public sealed record UpdateWmsClientRequest(uint Version, WmsClientInput? Data);

/// <summary>Felder einer Sparte.</summary>
public sealed record WmsClientBranchRequest(int Number, string? Abbreviation, string? Name, string? Notes);

/// <summary>
/// Standorte der Scanner-Benutzer (Reiter «Scanner-Benutzer» der Maske «Handscanner», Teil 3; Kern 3.12). Rechte
/// <c>warehouse.wms.scannersetup.view/.edit</c>.
/// </summary>
[Route("api/v1/warehouse/wms/users")]
public sealed class WmsUserSettingsController(ISender sender) : ApiController(sender)
{
    /// <summary>Alle Standorte mit Namen der Benutzer.</summary>
    [HttpGet("order-groups", Name = "WmsUsers.OrderGroups")]
    [ProducesResponseType<IReadOnlyList<WmsUserSettingDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsUserSettings(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Setzt den Standort eines Benutzers; leer entfernt ihn.</summary>
    [HttpPut("{id:guid}/order-group", Name = "WmsUsers.SetOrderGroup")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Set(Guid id, [FromBody] WmsUserOrderGroupRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new SetWmsUserOrderGroup(id, body.OrderGroup ?? string.Empty), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}

/// <summary>Neuer Standort eines Benutzers.</summary>
public sealed record WmsUserOrderGroupRequest(string? OrderGroup);
