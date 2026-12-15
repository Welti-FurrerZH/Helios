using Helios.Modules.Warehouse.Application.Wms.History;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.History;

/// <summary>Nachtlauf von Hand starten (Administrator).</summary>
public sealed record RunWmsStockHistoryRequest(DateOnly Date);

/// <summary>
/// Bestandshistorie des WMS (Entwurf «WMS-Kern» 8.5, Paket WL): Nachtlauf, Läufe je Lagerkunde, Paletten heute und
/// zum Datum. Rechte prüfen die Befehle und Abfragen.
/// </summary>
[Route("api/v1/warehouse/wms/history")]
public sealed class WmsHistoryController(ISender sender) : ApiController(sender)
{
    /// <summary>Nachtlauf für heute oder gestern (WR-80); Ergebnis = Zahl der Lagerkunden.</summary>
    [HttpPost("run", Name = "WmsHistory.Run")]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Run([FromBody] RunWmsStockHistoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new RunWmsStockHistory(request.Date), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Läufe eines Lagerkunden im Zeitraum (L04).</summary>
    [HttpGet(Name = "WmsHistory.List")]
    [ProducesResponseType<IReadOnlyList<WmsHistoryRunDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid clientId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsStockHistory(clientId, from, to), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Paletten heute (WR-80) und, mit <c>journalDate</c>, «Paletten (Lagerjournal)» zum Datum (WR-81).</summary>
    [HttpGet("pallets", Name = "WmsHistory.Pallets")]
    [ProducesResponseType<WmsPalletCountsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Pallets([FromQuery] Guid clientId, [FromQuery] DateOnly? journalDate, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsPalletCounts(clientId, journalDate), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
