using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Application.Monitoring;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Helios.Modules.Tablet.Api;

/// <summary>Ergebnis eines Knopfs der Maske, der einen Lauf startet («Mitarbeiter», «Fahrzeug», «Artikel»).</summary>
/// <param name="RunId">Der Lauf; seine Zusammenfassung liefert <c>GET runs/{runId}</c>.</param>
public sealed record TabletRunStartedResponse(Guid RunId);

/// <summary>Höchste alte Schlüssel aus dem Altsystem für «Zähler der Schlüssel einrichten» (XR-16; je 0 = keiner).</summary>
public sealed record TabletLegacyKeysRequest(int MaxVehicle, int MaxAgencyVehicle, int MaxItem, int MaxNumericItemNumber, int MaxAssignment);

/// <summary>
/// Maske «Export Stammdaten für Tablet» (Menüschlüssel <c>ExportMaster</c>; Entwurf XOR 5.6, 8.4): Protokoll
/// der Schnittstelle (Läufe, Ereignisse, Hindateien, Rückdateien, Einstellungen) und die Aktionen des
/// Betriebs. Der Controller übersetzt nur; Rechte prüfen die Handler (<c>tablet.transfer.view</c>,
/// <c>.send</c>, <c>.admin</c>). Keine Antwort trägt Inhalte von Dateien, Unterschriften oder Zugangsdaten.
/// </summary>
/// <remarks>
/// Nach Reg. C-074 baut Helios das Zurückziehen abgesagter Etappen vom Tablet nicht; die Routen
/// <c>GET withdrawals</c> und <c>POST tasks/{taskId}/withdrawn</c> des Entwurfs entfallen. «Zurückziehen»
/// einer hängenden Hindatei (5.4) bleibt.
/// </remarks>
[Route("api/v1/tablet")]
public sealed class TabletController(ISender sender) : ApiController(sender)
{
    // ---- Protokoll (Paket X5) ------------------------------------------------------------------

    /// <summary>Läufe, jüngste zuerst; Tage in Schweizer Zeit, «bis» einschliesslich.</summary>
    [HttpGet("runs", Name = "Tablet.ListRuns")]
    [ProducesResponseType<PagedResult<TabletRunDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRuns(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int? kind,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTabletRuns(from, to, kind, page ?? 1, pageSize ?? TabletMonitoringLimits.DefaultPageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Lauf mit seiner Zusammenfassung.</summary>
    [HttpGet("runs/{runId:guid}", Name = "Tablet.GetRun")]
    [ProducesResponseType<TabletRunDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRun(Guid runId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetTabletRun(runId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ereignisse eines Laufs in der Reihenfolge des Geschehens.</summary>
    [HttpGet("runs/{runId:guid}/events", Name = "Tablet.ListRunEvents")]
    [ProducesResponseType<PagedResult<TabletEventDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRunEvents(Guid runId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTabletRunEvents(runId, page ?? 1, pageSize ?? TabletMonitoringLimits.DefaultPageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Hindateien ohne Inhalt, jüngste zuerst; ohne <paramref name="state"/> alle.</summary>
    [HttpGet("outbound-files", Name = "Tablet.ListOutboundFiles")]
    [ProducesResponseType<PagedResult<TabletOutboundFileDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListOutboundFiles([FromQuery] int? state, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTabletOutboundFiles(state, page ?? 1, pageSize ?? TabletMonitoringLimits.DefaultPageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Rückdateien ohne Positionen, jüngste zuerst; ohne <paramref name="state"/> alle.</summary>
    [HttpGet("return-messages", Name = "Tablet.ListReturnMessages")]
    [ProducesResponseType<PagedResult<TabletReturnMessageDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListReturnMessages([FromQuery] int? state, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTabletReturnMessages(state, page ?? 1, pageSize ?? TabletMonitoringLimits.DefaultPageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ereignisse einer Etappe (Dialog «Transferstatus»), jüngste zuerst.</summary>
    [HttpGet("tasks/{taskId:guid}/events", Name = "Tablet.ListTaskEvents")]
    [ProducesResponseType<IReadOnlyList<TaskTransferEventDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListTaskEvents(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTaskTransferEvents(taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Schalter, Zeiten und ob die Ordner erreichbar sind; Pfade nur für <c>tablet.transfer.admin</c>.</summary>
    [HttpGet("settings", Name = "Tablet.Settings")]
    [ProducesResponseType<TabletSettingsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Settings(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetTabletSettings(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    // ---- Ausgang (Befehle aus Paket X3) --------------------------------------------------------

    /// <summary>«Mitarbeiter» (2), «Fahrzeug» (3), «Artikel» (4): schreibt die ganze Liste.</summary>
    [HttpPost("master-data/{fileKind:int}", Name = "Tablet.SendMasterData")]
    [ProducesResponseType<TabletRunStartedResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendMasterData(int fileKind, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SendMasterData(fileKind), cancellationToken);
        return result.IsSuccess ? Ok(new TabletRunStartedResponse(result.Value)) : Failure(result);
    }

    /// <summary>«Zurückziehen» einer hängenden Hindatei (löscht alle Namensformen im Ordner).</summary>
    [HttpPost("outbound-files/{fileId:guid}/withdraw", Name = "Tablet.WithdrawOutboundFile")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> WithdrawOutboundFile(Guid fileId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new WithdrawOutboundFile(fileId), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Neu senden»: setzt die Etappe von 5 auf 1 und sendet sie sofort.</summary>
    [HttpPost("tasks/{taskId:guid}/resend", Name = "Tablet.ResendTask")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResendTask(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ResendTask(taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Einführung: richtet die Zähler der Schlüssel ein (XR-16). Die höchsten alten Schlüssel aus dem
    /// Altsystem kommen im Körper, mindestens beim ersten Mal; ohne Körper werden nur bestehende Zähler
    /// nach den Listen angehoben.
    /// </summary>
    [HttpPost("keys/initialize", Name = "Tablet.InitializeKeys")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> InitializeKeys(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] TabletLegacyKeysRequest? body,
        CancellationToken cancellationToken)
    {
        var maxima = body is null
            ? null
            : new ExternalKeyLegacyMaxima(body.MaxVehicle, body.MaxAgencyVehicle, body.MaxItem, body.MaxNumericItemNumber, body.MaxAssignment);
        var result = await Sender.Send(new InitializeExternalKeys(maxima), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Einführung: Vergleich der Hindateien einer Art mit abgelegten Originaldateien (V1 bis V3); mit
    /// <paramref name="includeValues"/> legt der Bericht Beispiele mit Werten bei (nur Administratoren).
    /// </summary>
    [HttpPost("compare/outbound/{fileKind:int}", Name = "Tablet.CompareOutbound")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> CompareOutbound(int fileKind, [FromQuery] bool includeValues, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CompareOutboundFiles(fileKind, includeValues), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    // ---- Eingang (Befehle aus Paket X4) --------------------------------------------------------

    /// <summary>«Erneut verbuchen» einer Rückdatei (gelesen oder mit Fehler).</summary>
    [HttpPost("return-messages/{messageId:guid}/retry", Name = "Tablet.RetryReturnMessage")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> RetryReturnMessage(Guid messageId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new RetryReturnMessage(messageId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Einführung: Vergleich abgelegter Rückdateien mit den übernommenen Ist-Zeilen (V4); verbucht nichts.</summary>
    [HttpPost("compare/inbound", Name = "Tablet.CompareInbound")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> CompareInbound(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CompareInboundFiles(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
