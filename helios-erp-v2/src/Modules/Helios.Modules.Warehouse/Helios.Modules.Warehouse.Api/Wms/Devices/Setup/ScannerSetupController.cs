using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Devices.Setup;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Devices.Setup;

/// <summary>
/// Maske «Handscanner» am Arbeitsplatz (Entwurf «Scanner-App» 8.6, Paket S5): Barcode-Regeln mit Probe, Lagerkunden zur
/// Auswahl, offene Scanlisten, gesperrte Etappen ohne Scanliste (F-S9). Den Reiter «Scanner-Benutzer» bedient
/// <c>api/v1/warehouse/wms/users</c> (Teil 1). Die Rechte <c>warehouse.wms.scannersetup.*</c> prüfen die Handler.
/// </summary>
[Route("api/v1/warehouse/wms/scanner/setup")]
public sealed class ScannerSetupController(ISender sender) : ApiController(sender)
{
    /// <summary>Alle Barcode-Regeln nach Reihenfolge.</summary>
    [HttpGet("rules", Name = "WmsScannerSetup.Rules")]
    [ProducesResponseType<IReadOnlyList<BarcodeRuleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRules(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListBarcodeRules(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt eine Barcode-Regel an.</summary>
    [HttpPost("rules", Name = "WmsScannerSetup.CreateRule")]
    [ProducesResponseType<BarcodeRuleCreated>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateRule([FromBody] BarcodeRuleRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(body.ToCommand(null), cancellationToken);
        return result.IsSuccess ? Ok(new BarcodeRuleCreated(result.Value)) : Failure(result);
    }

    /// <summary>
    /// Ändert eine Barcode-Regel; verlangt die Versionsmarke des gelesenen Stands (<c>version</c>), sonst 409 mit der
    /// Regel <c>wms.scanner.barcode_rule_changed</c>.
    /// </summary>
    [HttpPut("rules/{id:guid}", Name = "WmsScannerSetup.UpdateRule")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UpdateRule(Guid id, [FromBody] BarcodeRuleRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(body.ToCommand(id), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>
    /// Löscht eine Barcode-Regel weich; verlangt die Versionsmarke des gelesenen Stands (<c>?version=</c>), sonst 409 mit
    /// der Regel <c>wms.scanner.barcode_rule_changed</c>.
    /// </summary>
    [HttpDelete("rules/{id:guid}", Name = "WmsScannerSetup.DeleteRule")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteRule(Guid id, [FromQuery] uint? version, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new DeleteBarcodeRule(id, version ?? ScannerSetupLimits.NoVersion), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Probe: die Artikelnummer, die «Hinzufügen» am Gerät aus dem Code liest; <c>null</c> = keine Regel trifft.</summary>
    [HttpPost("rules/test", Name = "WmsScannerSetup.TestRules")]
    [ProducesResponseType<BarcodeRuleTestResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TestRules([FromBody] BarcodeRuleTestRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new TestBarcodeRules(body.Code ?? string.Empty, body.ClientId), cancellationToken);
        return result.IsSuccess ? Ok(new BarcodeRuleTestResult(result.Value)) : Failure(result);
    }

    /// <summary>Lagerkunden zur Auswahl in der Regel (aktiv, mit Kürzel).</summary>
    [HttpGet("clients", Name = "WmsScannerSetup.Clients")]
    [ProducesResponseType<IReadOnlyList<WmsClientOption>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListClients(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListScannerSetupClients(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Offene Scanlisten aller Benutzer, zuletzt geänderte zuerst, geblättert.</summary>
    [HttpGet("drafts", Name = "WmsScannerSetup.Drafts")]
    [ProducesResponseType<PagedResult<OpenScanDraftDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListDrafts(
        [FromQuery] ScanFunction? function,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListOpenScanDrafts(function, page ?? 1, pageSize ?? ScannerSetupLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Verwirft eine offene Scanliste; bei einem Auftrag wird die Etappe freigegeben (F-S9).</summary>
    [HttpDelete("drafts/{id:guid}", Name = "WmsScannerSetup.DiscardDraft")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DiscardDraft(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new DiscardOpenScanDraft(id), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Gesperrte Etappen ohne Scanliste, älteste Sperre zuerst, geblättert (F-S9).</summary>
    [HttpGet("locks", Name = "WmsScannerSetup.Locks")]
    [ProducesResponseType<PagedResult<LockedScanTaskDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListLocks([FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListLockedScanTasks(page ?? 1, pageSize ?? ScannerSetupLimits.DefaultPageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Gibt die Etappe in der Richtung als Lagerleitung frei (F-S9); 1 Auslagern, 2 Einlagern.</summary>
    [HttpDelete("locks/{taskId:guid}/{direction}", Name = "WmsScannerSetup.ReleaseLock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ReleaseLock(Guid taskId, WmsDirection direction, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ReleaseScanTaskLock(taskId, direction), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}

/// <summary>Felder einer Barcode-Regel; ohne Lagerkunde gilt sie für alle (F-S5).</summary>
/// <param name="Version">Versionsmarke des gelesenen Stands: beim Ändern Pflicht, beim Anlegen ohne Bedeutung.</param>
public sealed record BarcodeRuleRequest(
    Guid? ClientId,
    int SortOrder,
    BarcodeMatchKind MatchKind,
    string? Pattern,
    BarcodeTransform Transform,
    bool IsActive,
    string? Note,
    uint? Version = null)
{
    internal SaveBarcodeRule ToCommand(Guid? id) =>
        new(
            id,
            ClientId,
            SortOrder,
            MatchKind,
            Pattern ?? string.Empty,
            Transform,
            IsActive,
            Note ?? string.Empty,
            id is null ? ScannerSetupLimits.NoVersion : Version ?? ScannerSetupLimits.NoVersion);
}

/// <summary>Id der angelegten Regel.</summary>
public sealed record BarcodeRuleCreated(Guid Id);

/// <summary>Code und Lagerkunde der Probe.</summary>
public sealed record BarcodeRuleTestRequest(string? Code, Guid? ClientId);

/// <summary>Ergebnis der Probe; <c>null</c> = keine Regel trifft, «Hinzufügen» nimmt den Code als Seriennummer (WR-S14).</summary>
public sealed record BarcodeRuleTestResult(string? ItemNumber);
