using System.Globalization;
using FluentResults;
using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Shared.Api;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Order.Api;

/// <summary>
/// Reiter «Auftragsdetail» der Maske «Auftragsdetail rückmelden» (Entwurf Rückmeldung 8.3, Paket
/// R2): Amortisationszeilen («Menge Amort.») anzeigen, speichern, löschen, interner Preis und der
/// Druck «Amortisation Packmaterial». Rechte prüft der Server (<c>order.feedback.*</c>, RF-48).
/// </summary>
/// <remarks>
/// Der Druck liefert das PDF mit denselben Kopfzeilen wie die Auftragspapiere
/// (<see cref="OrderPapersController"/>): Anzahl Seiten in <c>X-Helios-Page-Count</c>, die Listen der
/// Hinweise und der nicht ersetzten Platzhalter sind hier immer leer.
/// </remarks>
[Route("api/v1/order/feedback/positions")]
public sealed class OrderPositionReportsController(ISender sender) : ApiController(sender)
{
    /// <summary>«Anzeigen»: gespeicherte Zeilen und Vorschläge eines Dossiers und/oder Auftrags.</summary>
    [HttpGet("", Name = "OrderPositionReports.List")]
    [ProducesResponseType<PositionReportSheetDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] Guid? dossierId,
        [FromQuery] int? orderNumber,
        [FromQuery] int? taskNumber,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPositionReports(dossierId, orderNumber, taskNumber), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Interner Preis eines Artikels am heutigen Tag; 0 ohne Preis.</summary>
    [HttpGet("price", Name = "OrderPositionReports.Price")]
    [ProducesResponseType<decimal>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Price([FromQuery] Guid itemId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAmortizationPrice(itemId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Einstellungen der Amortisation: Vorgabe des Prozentsatzes im Druckdialog.</summary>
    [HttpGet("settings", Name = "OrderPositionReports.Settings")]
    [ProducesResponseType<AmortizationSettingsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Settings(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAmortizationSettings(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Speichert die angehakten Zeilen; liefert ihre Ids in der Reihenfolge der Eingabe.</summary>
    [HttpPut("", Name = "OrderPositionReports.Save")]
    [ProducesResponseType<IReadOnlyList<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Save([FromBody] SavePositionReports body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(body, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Löscht eine gespeicherte Amortisationszeile. Die Versionsmarke der gelesenen Zeile steht in
    /// <c>expectedVersion</c>; <c>version</c> gilt gleich (so heisst sie bei den Unterzeilen des Auftrags).
    /// </summary>
    [HttpDelete("{id:guid}", Name = "OrderPositionReports.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint? expectedVersion, [FromQuery] uint? version, CancellationToken cancellationToken)
    {
        if ((expectedVersion ?? version) is not { } expected)
        {
            return Failure(Result.Fail(new ValidationError("expectedVersion", "Die Versionsmarke der Zeile fehlt.")));
        }

        var result = await Sender.Send(new DeletePositionReport(id, expected), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Druck «Amortisation Packmaterial» als PDF.</summary>
    [HttpPost("print", Name = "OrderPositionReports.Print")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Print([FromBody] BuildAmortizationReport body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(body, cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        var pdf = result.Value;
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(pdf.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[OrderPapersController.WarningsHeader] = "[]";
        Response.Headers[OrderPapersController.UnresolvedHeader] = "[]";
        Response.Headers[OrderPapersController.PageCountHeader] = pdf.PageCount.ToString(CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }
}
