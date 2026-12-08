using System.Globalization;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Goods;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Warehouse.Api.CustomerStorage.Goods;

/// <summary>
/// Maske «Güter» (Entwurf Kundenlager 8.5 «K4», 5.8): Liste je Kunde, ein Gut, Neu, Speichern, Löschen, Transfer und
/// Güterliste. Die Rechte prüfen die Handler.
/// </summary>
[Route("api/v1/warehouse/goods")]
public sealed class CustomerGoodsController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit der Anzahl Seiten des PDF (wie bei den übrigen Drucken).</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>Güter des Kunden, gesucht und geblättert (R-KL-34).</summary>
    [HttpGet(Name = "CustomerGoods.Search")]
    [ProducesResponseType<PagedResult<CustomerGoodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] Guid customerId,
        [FromQuery] string? search,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SearchCustomerGoods(customerId, search, page ?? 1, pageSize ?? CustomerGoodsLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Güterliste des Kunden als PDF (5.8).</summary>
    [HttpGet("print", Name = "CustomerGoods.Print")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Print([FromQuery] Guid customerId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new BuildGoodsList(customerId), cancellationToken);
        return result.IsSuccess ? Pdf(result.Value) : Failure(result);
    }

    /// <summary>Ein Gut.</summary>
    [HttpGet("{id:guid}", Name = "CustomerGoods.GetById")]
    [ProducesResponseType<CustomerGoodDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCustomerGood(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Mehrere Güter nach Id in der Reihenfolge der Ids (z. B. die neuen Güter nach «Neu»); fehlende und gelöschte
    /// fehlen in der Antwort.
    /// </summary>
    /// <param name="ids">Die Ids als JSON-Liste, höchstens 200.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    [HttpPost("by-ids", Name = "CustomerGoods.ByIds")]
    [ProducesResponseType<IReadOnlyList<CustomerGoodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ByIds([FromBody] IReadOnlyList<Guid>? ids, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListCustomerGoodsByIds(ids ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Neu» (R-KL-30); liefert die Ids der neuen Güter.</summary>
    [HttpPost(Name = "CustomerGoods.Create")]
    [ProducesResponseType<IReadOnlyList<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] CreateCustomerGoodsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new CreateCustomerGoods(request.CustomerId, request.Count, request.IsCrate), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Speichern» der geänderten Zeilen (R-KL-31).</summary>
    [HttpPut(Name = "CustomerGoods.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update([FromBody] UpdateCustomerGoodsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new UpdateCustomerGoods(request.Rows ?? []), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Löschen» (R-KL-32); gesperrte Güter stehen im Ergebnis.</summary>
    [HttpPost("delete", Name = "CustomerGoods.Delete")]
    [ProducesResponseType<GoodsBatchResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete([FromBody] CustomerGoodsSelectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new DeleteCustomerGoods(request.Goods ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Transfer» zu einem anderen Kunden (R-KL-33); gesperrte Güter stehen im Ergebnis.</summary>
    [HttpPost("transfer", Name = "CustomerGoods.Transfer")]
    [ProducesResponseType<GoodsBatchResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Transfer([FromBody] TransferCustomerGoodsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new TransferCustomerGoods(request.Goods ?? [], request.TargetCustomerId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    private FileContentResult Pdf(CustomerStoragePdf pdf)
    {
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(pdf.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[PageCountHeader] = pdf.PageCount.ToString(CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }
}

/// <summary>«Neu»: Kunde, Anzahl, Kiste.</summary>
public sealed record CreateCustomerGoodsRequest(Guid CustomerId, int Count, bool IsCrate);

/// <summary>«Speichern»: die geänderten Zeilen.</summary>
public sealed record UpdateCustomerGoodsRequest(IReadOnlyList<CustomerGoodUpdate>? Rows);

/// <summary>Gewählte Güter mit Versionsmarke (Löschen).</summary>
public sealed record CustomerGoodsSelectionRequest(IReadOnlyList<GoodVersion>? Goods);

/// <summary>Gewählte Güter mit Versionsmarke und Zielkunde (Transfer).</summary>
public sealed record TransferCustomerGoodsRequest(IReadOnlyList<GoodVersion>? Goods, Guid TargetCustomerId);
