using System.Globalization;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Warehouse.Api.Rental.Accounts;

/// <summary>
/// Maske «Mietkonto» (Entwurf Mietkonto 8.5 «M2»): Suche, Laden, Journal, Buchung, schliessen, öffnen, Festpreis je
/// Periode (Reg. C-091), Verkauf, Druck, Fähigkeiten; dazu die Debitor-Sperre des Auftrags (<c>orders/{orderId}/open-goods</c>, VM-5). Die Rechte
/// prüfen die Handler.
/// </summary>
[Route("api/v1/warehouse/rent-accounts")]
public sealed class RentAccountsController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit der Anzahl Seiten des PDF (wie bei den übrigen Drucken).</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>Suche (R-20 bis R-24). <paramref name="balance"/>: 1 offene (Vorgabe), 2 ausgeglichene, 3 alle.</summary>
    [HttpGet("search", Name = "RentAccounts.Search")]
    [ProducesResponseType<RentSearchResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? branchId,
        [FromQuery] Guid? customerId,
        [FromQuery] long? dossierNumber,
        [FromQuery] int? orderNumber,
        [FromQuery] Guid? itemId,
        [FromQuery] int? balance,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var criteria = new RentSearchCriteria(departmentId, branchId, customerId, dossierNumber, orderNumber, itemId, (RentBalanceFilter)(balance ?? (int)RentBalanceFilter.Open));
        var result = await Sender.Send(new SearchRentAccounts(criteria, page ?? 1, pageSize ?? SearchRentAccounts.DefaultPageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Ok» des Suchdialogs: lädt die gewählten Zeilen (R-25).</summary>
    [HttpPost("load", Name = "RentAccounts.Load")]
    [ProducesResponseType<IReadOnlyList<RentAccountViewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Load([FromBody] RentSelectionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new LoadRentAccounts(request.Selection ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Journal einer Position.</summary>
    [HttpGet("lines/{id:guid}/journal", Name = "RentAccounts.Journal")]
    [ProducesResponseType<IReadOnlyList<RentJournalEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Journal(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListRentJournal(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Buchung» (R-07 bis R-10).</summary>
    [HttpPost("lines/{id:guid}/bookings", Name = "RentAccounts.Book")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Book(Guid id, [FromBody] RentBookingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new BookRentMovement(id, request.Version, (RentMoveType)request.MoveType, request.Quantity, request.ValueDate ?? default, request.Text),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Konto schliessen» (R-11).</summary>
    [HttpPost("lines/{id:guid}/close", Name = "RentAccounts.Close")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Close(Guid id, [FromBody] RentLineVersionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new CloseRentLine(id, request.Version), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Konto öffnen» (R-12).</summary>
    [HttpPost("lines/{id:guid}/open", Name = "RentAccounts.Open")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Open(Guid id, [FromBody] RentLineVersionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new ReopenRentLine(id, request.Version), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Festpreis je Periode» setzen oder mit <c>null</c> entfernen (Reg. C-091).</summary>
    [HttpPut("lines/{id:guid}/fixed-price", Name = "RentAccounts.SetFixedPrice")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetFixedPrice(Guid id, [FromBody] RentFixedPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new SetRentLineFixedPrice(id, request.Version, request.FixedPricePerPeriod), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Offener Saldo Verkauf» (R-14 bis R-19); liefert die Id der Verkaufsposition.</summary>
    [HttpPost("lines/{id:guid}/sale", Name = "RentAccounts.Sell")]
    [ProducesResponseType<RentSaleResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Sell(Guid id, [FromBody] RentLineVersionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new SellRentBalance(id, request.Version), cancellationToken);
        return result.IsSuccess ? Ok(new RentSaleResponse(result.Value)) : Failure(result);
    }

    /// <summary>«Drucken» der geladenen Auswahl (R-70 bis R-73) als PDF.</summary>
    [HttpPost("print", Name = "RentAccounts.Print")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Print([FromBody] RentPrintRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new GetRentAccountPdf(request.Selection ?? [], request.ShowSerialNumbers), cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        var pdf = result.Value;
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(pdf.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[PageCountHeader] = pdf.PageCount.ToString(CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }

    /// <summary>Was die Maske anbieten kann.</summary>
    [HttpGet("capabilities", Name = "RentAccounts.Capabilities")]
    [ProducesResponseType<RentalCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetRentalCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Debitor-Sperre des Auftrags (R-44, VM-5): <c>true</c>, solange der Auftrag offene Güter im Mietkonto hat.
    /// Verlangt nur eine Anmeldung (Maske «Auftrag»).
    /// </summary>
    [HttpGet("orders/{orderId:guid}/open-goods", Name = "RentAccounts.OrderOpenGoods")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OrderOpenGoods(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrderRentGoods(orderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>Gewählte Zeilen für Laden.</summary>
public sealed record RentSelectionRequest(IReadOnlyList<RentSelectionKey>? Selection);

/// <summary>Gewählte Zeilen und «Mit Seriennummern» für den Druck.</summary>
public sealed record RentPrintRequest(IReadOnlyList<RentSelectionKey>? Selection, bool ShowSerialNumbers);

/// <summary>Versionsmarke der Position (schliessen, öffnen, Verkauf).</summary>
public sealed record RentLineVersionRequest(uint Version);

/// <summary>Dialog «Güter»: Typ 1 Lieferung, 2 Rücknahme; Menge; Valuta; Buchungstext.</summary>
public sealed record RentBookingRequest(uint Version, int MoveType, decimal Quantity, DateOnly? ValueDate, string? Text);

/// <summary>Dialog «Festpreis je Periode»: Versionsmarke und CHF je Periode; <c>null</c> entfernt den Festpreis.</summary>
public sealed record RentFixedPriceRequest(uint Version, decimal? FixedPricePerPeriod);

/// <summary>Die angelegte Verkaufsposition.</summary>
public sealed record RentSaleResponse(Guid PositionId);
