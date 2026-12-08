using System.Globalization;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Warehouse.Api.CustomerStorage.Storage;

/// <summary>
/// Maske «Kundenlager» (Entwurf Kundenlager 8.4 «K3», 5.1 bis 5.7): Suche, Auftrag, Journale, Auswahl, Konto eröffnen,
/// Buchungen an der Lagermiete-Zeile und am Gut, schliessen/öffnen, Speichern der Gütertabelle, Teilauslagerung, die
/// Listen 1 bis 3 und die Lagerliste (12). Die Rechte prüfen die Handler; die PDF kommen wie die übrigen Drucke
/// (inline, nicht zwischengespeichert, Anzahl Seiten in <see cref="PageCountHeader"/>).
/// </summary>
[Route("api/v1/warehouse/customer-storage")]
public sealed class CustomerStorageController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit der Anzahl Seiten des PDF (wie bei den übrigen Drucken).</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>Was die Maske anbieten kann (angebundene Ports).</summary>
    [HttpGet("capabilities", Name = "CustomerStorage.Capabilities")]
    [ProducesResponseType<CustomerStorageCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCustomerStorageCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Suche der Kundenlager-Aufträge (5.1); mehrere Kunden als wiederholtes <c>customerIds</c>.</summary>
    [HttpGet("orders", Name = "CustomerStorage.SearchOrders")]
    [ProducesResponseType<PagedResult<StorageOrderRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchOrders(
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? branchId,
        [FromQuery] int? orderNumberFrom,
        [FromQuery] int? orderNumberTo,
        [FromQuery] DateOnly? taskDateFrom,
        [FromQuery] DateOnly? taskDateTo,
        [FromQuery] string? title,
        [FromQuery] long? invoiceNumberFrom,
        [FromQuery] long? invoiceNumberTo,
        [FromQuery] Guid? dossierId,
        [FromQuery] Guid? responsibleUserId,
        [FromQuery] Guid? externalUserId,
        [FromQuery] string? owner,
        [FromQuery] int? goodNumber,
        [FromQuery] Guid[]? customerIds,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var criteria = new StorageOrderSearch(
            departmentId,
            branchId,
            orderNumberFrom,
            orderNumberTo,
            taskDateFrom,
            taskDateTo,
            title,
            invoiceNumberFrom,
            invoiceNumberTo,
            dossierId,
            responsibleUserId,
            externalUserId,
            owner,
            goodNumber,
            customerIds ?? []);
        var result = await Sender.Send(
            new SearchStorageOrders(criteria, page ?? 1, pageSize ?? StorageLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Auftrag mit Lagermiete-Zeilen und Gütern (5.2).</summary>
    [HttpGet("orders/{orderId:guid}", Name = "CustomerStorage.GetOrder")]
    [ProducesResponseType<StorageOrderDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrder(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetStorageOrder(orderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Journal der Lagermiete des Auftrags, nach Valuta absteigend.</summary>
    [HttpGet("orders/{orderId:guid}/rent-journal", Name = "CustomerStorage.RentJournal")]
    [ProducesResponseType<PagedResult<RentJournalRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RentJournal(Guid orderId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListStorageRentJournal(orderId, page ?? 1, pageSize ?? StorageLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Journal der Güter der Lagermiete-Zeilen des Auftrags (A-KL-14).</summary>
    [HttpGet("orders/{orderId:guid}/goods-journal", Name = "CustomerStorage.GoodsJournal")]
    [ProducesResponseType<PagedResult<GoodsJournalRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GoodsJournal(Guid orderId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListStorageGoodsJournal(orderId, page ?? 1, pageSize ?? StorageLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Güter des Kunden ohne Lagerort zur Auswahl (R-KL-20).</summary>
    [HttpGet("orders/{orderId:guid}/selectable-goods", Name = "CustomerStorage.SelectableGoods")]
    [ProducesResponseType<PagedResult<SelectableGoodDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SelectableGoods(
        Guid orderId,
        [FromQuery] string? search,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListSelectableGoods(orderId, search, page ?? 1, pageSize ?? StorageLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Konto eröffnen» (R-KL-10 bis R-KL-12); wiederholbar.</summary>
    [HttpPost("orders/{orderId:guid}/account", Name = "CustomerStorage.OpenAccount")]
    [ProducesResponseType<StorageAccountOpened>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OpenAccount(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new OpenStorageAccount(orderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Buchung an der Lagermiete-Zeile (R-KL-13 bis R-KL-16); <c>moveType</c> 1 Einlagerung, 2 Auslagerung.</summary>
    [HttpPost("lines/{lineId:guid}/bookings", Name = "CustomerStorage.BookLine")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> BookLine(Guid lineId, [FromBody] StorageLineBookingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new BookRentLine(lineId, request.Version, (RentMoveType)request.MoveType, request.Quantity, request.ValueDate ?? default, request.BookingText),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Konto schliessen» bzw. «Konto öffnen» (R-KL-18).</summary>
    [HttpPut("lines/{lineId:guid}/closed", Name = "CustomerStorage.SetLineClosed")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetLineClosed(Guid lineId, [FromBody] StorageLineClosedRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new SetRentLineClosed(lineId, request.Version, request.IsClosed), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Speichern» der Gütertabelle (R-KL-19 bis R-KL-26); alles oder nichts.</summary>
    [HttpPost("orders/{orderId:guid}/goods/store", Name = "CustomerStorage.StoreGoods")]
    [ProducesResponseType<StoreGoodsResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StoreGoods(Guid orderId, [FromBody] StoreGoodsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new StoreGoods(orderId, request.RentAccountLineId, request.ValueDate ?? default, request.Goods ?? []),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Dialog «Buchung» am Gut (R-KL-27, R-KL-28); <c>kind</c> 1 Einlagerung, 2 Auslagerung.</summary>
    [HttpPost("goods/{goodId:guid}/bookings", Name = "CustomerStorage.BookGood")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> BookGood(Guid goodId, [FromBody] StorageGoodBookingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new BookGood(goodId, request.Version, (GoodsBookingKind)request.Kind, request.Quantity, request.ValueDate ?? default, request.BookingText),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Teilauslagerung» (R-KL-29); liefert die Anzahl ausgelagerter Güter.</summary>
    [HttpPost("orders/{orderId:guid}/goods/remove", Name = "CustomerStorage.RemoveGoods")]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveGoods(Guid orderId, [FromBody] RemoveGoodsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new RemoveGoods(orderId, request.Goods ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Liste 1, 2 oder 3 des Auftrags als PDF (5.7); <c>cutoff</c> Stichtag (nicht bei Liste 3).</summary>
    [HttpGet("orders/{orderId:guid}/print", Name = "CustomerStorage.PrintList")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> PrintList(Guid orderId, [FromQuery] int? kind, [FromQuery] DateOnly? cutoff, CancellationToken cancellationToken)
    {
        var listKind = (CustomerStorageListKind)(kind ?? (int)CustomerStorageListKind.InventoryWithoutLocation);
        var result = await Sender.Send(new BuildCustomerStorageList(orderId, listKind, cutoff), cancellationToken);
        return result.IsSuccess ? Pdf(result.Value) : Failure(result);
    }

    /// <summary>Lagerliste (12) als PDF: Güter an Lager je Bereich, wahlweise eines Lagers.</summary>
    [HttpGet("print/occupancy", Name = "CustomerStorage.PrintOccupancy")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> PrintOccupancy([FromQuery] Guid? departmentId, [FromQuery] Guid? warehouseId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new BuildStorageOccupancyList(departmentId, warehouseId), cancellationToken);
        return result.IsSuccess ? Pdf(result.Value) : Failure(result);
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

/// <summary>Körper der Buchung an der Lagermiete-Zeile.</summary>
public sealed record StorageLineBookingRequest(uint Version, int MoveType, decimal Quantity, DateOnly? ValueDate, string? BookingText);

/// <summary>Körper von «Konto schliessen» / «Konto öffnen».</summary>
public sealed record StorageLineClosedRequest(uint Version, bool IsClosed);

/// <summary>Körper von «Speichern» der Gütertabelle.</summary>
public sealed record StoreGoodsRequest(Guid RentAccountLineId, DateOnly? ValueDate, IReadOnlyList<GoodPlacement>? Goods);

/// <summary>Körper der Buchung am Gut.</summary>
public sealed record StorageGoodBookingRequest(uint Version, int Kind, decimal Quantity, DateOnly? ValueDate, string? BookingText);

/// <summary>Körper der Teilauslagerung.</summary>
public sealed record RemoveGoodsRequest(IReadOnlyList<GoodVersion>? Goods);
