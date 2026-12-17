using Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Orders;

/// <summary>
/// Aufträge im Kundenportal (Entwurf «WMS-Portal» 6.4, Paket WP4; ersetzt <c>api/Order/*</c> des Originals,
/// <c>OR:27-524</c>). Nur mit Portal-Sitzung (Schema «HeliosPortal»); Funktion und Lagerkunde prüft jede Abfrage und
/// jeder Befehl (WR-P14, WR-P23). Schreibende Anfragen tragen <c>X-Helios-Request</c> (Host) und <c>Idempotency-Key</c>
/// (WR-P42); Anfragen mit Dokumenten bis <c>MaxRequestMegabytes</c> (WR-P60, Standard 25 MB), ein zu grosses Dokument
/// oder eine zu grosse Anfrage ergibt 413 (WR-P58).
/// </summary>
[Route("api/portal/v1/orders")]
[Authorize(AuthenticationSchemes = PortalAuthentication.SchemeName)]
public sealed class PortalOrdersController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile des Vorgangsschlüssels.</summary>
    public const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>Aufträge des Lagerkunden (WR-P38, WR-P39).</summary>
    [HttpGet("", Name = "PortalOrders.Search")]
    [ProducesResponseType<PagedResult<PortalOrderDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] PortalOrderSearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new SearchPortalOrders(request.ToQuery()), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Kostenstellen des Lagerkunden (WR-P43).</summary>
    [HttpGet("cost-centers", Name = "PortalOrders.CostCenters")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CostCenters(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalCostCenters(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Auftrag; fremd oder unbekannt: 404.</summary>
    [HttpGet("{id:guid}", Name = "PortalOrders.Get")]
    [ProducesResponseType<PortalOrderDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPortalOrder(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Dokument des Auftrags als Datei.</summary>
    [HttpGet("{id:guid}/documents/{documentId:guid}", Name = "PortalOrders.Document")]
    [Produces("application/octet-stream", "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Document(Guid id, Guid documentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new OpenPortalOrderDocument(id, documentId), cancellationToken);
        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
            : Failure(result);
    }

    /// <summary>Bestätigung als PDF (B-10), ohne Mail.</summary>
    [HttpGet("{id:guid}/confirmation", Name = "PortalOrders.Confirmation")]
    [Produces("application/pdf", "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Confirmation(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPortalOrderConfirmation(id), cancellationToken);
        return result.IsSuccess
            ? File(result.Value.Content, "application/pdf", result.Value.FileName)
            : Failure(result);
    }

    /// <summary>Erfasst einen Auftrag (201); dieselbe <c>Idempotency-Key</c> liefert denselben Auftrag.</summary>
    [HttpPost("", Name = "PortalOrders.Create")]
    [PortalUploadLimit]
    [ProducesResponseType<PortalOrderSaved>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(
        [FromBody] WmsPortalOrderInput body,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new CreatePortalOrder(body, Key(idempotencyKey)), cancellationToken);
        return result.IsSuccess
            ? CreatedAtRoute("PortalOrders.Get", new { id = result.Value.OrderId }, result.Value)
            : PortalCatalogHttp.Failure(result, HttpContext);
    }

    /// <summary>Ändert einen Auftrag (Version im Körper; 409, wenn er nicht mehr änderbar ist).</summary>
    [HttpPut("{id:guid}", Name = "PortalOrders.Update")]
    [PortalUploadLimit]
    [ProducesResponseType<PortalOrderSaved>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdatePortalOrderRequest body,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new UpdatePortalOrder(id, body.Version, body.Order, Key(idempotencyKey)), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : PortalCatalogHttp.Failure(result, HttpContext);
    }

    /// <summary>Löscht einen Auftrag (409, wenn er nicht mehr löschbar ist).</summary>
    [HttpDelete("{id:guid}", Name = "PortalOrders.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(
        Guid id,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new DeletePortalOrder(id, Key(idempotencyKey)), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>GUID aus der Kopfzeile; fehlt sie oder ist sie keine GUID, lehnt die Prüfung des Befehls ab (400).</summary>
    private static Guid Key(string? header) => PortalIdempotency.Parse(header);
}

/// <summary>Filter, Seite und Sortierung von <c>GET orders</c> (WR-P38).</summary>
public sealed record PortalOrderSearchRequest
{
    public string? OrderNumber { get; init; }

    public int? TaskNumber { get; init; }

    public int? PortalStatus { get; init; }

    public DateOnly? ExecutionDate { get; init; }

    public string? Title { get; init; }

    public string? CustomerReference { get; init; }

    public DateOnly? OrderDate { get; init; }

    public string? CostCenter { get; init; }

    public string? ContactPerson { get; init; }

    public string? ContactEmail { get; init; }

    public string? Name1 { get; init; }

    public string? Name2 { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = PortalOrderLimits.DefaultPageSize;

    public string? SortBy { get; init; }

    public bool Descending { get; init; }

    /// <summary>Die Abfrage.</summary>
    public PortalOrderQuery ToQuery() => new(
        new WmsPortalOrderFilter(OrderNumber, TaskNumber, PortalStatus, ExecutionDate, Title, CustomerReference, OrderDate, CostCenter,
            ContactPerson, ContactEmail, Name1, Name2),
        Page,
        PageSize,
        SortBy,
        Descending);
}

/// <summary>Körper von <c>PUT orders/{id}</c>.</summary>
public sealed record UpdatePortalOrderRequest(uint Version, WmsPortalOrderInput Order);
