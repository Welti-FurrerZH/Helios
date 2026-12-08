using Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.CustomerStorage.Goods;

/// <summary>
/// Maske «Kunden-Güter Buchungen korrigieren» (Entwurf Kundenlager 8.5 «K4», 5.9): Suche, Laden, Speichern des
/// Journals. Die Rechte prüfen die Handler.
/// </summary>
[Route("api/v1/warehouse/goods-corrections")]
public sealed class GoodsCorrectionsController(ISender sender) : ApiController(sender)
{
    /// <summary>Suche (R-KL-40): Güter mit Lagermiete-Zeile, geblättert.</summary>
    [HttpGet("goods", Name = "GoodsCorrections.Search")]
    [ProducesResponseType<PagedResult<CorrectionGoodRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? branchId,
        [FromQuery] Guid? customerId,
        [FromQuery] int? orderNumber,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SearchCorrectionGoods(departmentId, branchId, customerId, orderNumber, page ?? 1, pageSize ?? GoodsCorrectionLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Laden (R-KL-41): höchstens 200 Güter.</summary>
    [HttpPost("load", Name = "GoodsCorrections.Load")]
    [ProducesResponseType<GoodsCorrectionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Load([FromBody] LoadGoodsCorrectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new LoadGoodsCorrection(request.GoodIds ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Speichern (R-KL-42): nur geänderte Journalzeilen, Valuta und Text.</summary>
    [HttpPut("journal", Name = "GoodsCorrections.Journal")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Journal([FromBody] CorrectGoodsJournalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new CorrectGoodsJournal(request.Rows ?? []), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}

/// <summary>Gewählte Güter für das Laden.</summary>
public sealed record LoadGoodsCorrectionRequest(IReadOnlyList<Guid>? GoodIds);

/// <summary>Geänderte Journalzeilen.</summary>
public sealed record CorrectGoodsJournalRequest(IReadOnlyList<GoodsJournalCorrection>? Rows);
