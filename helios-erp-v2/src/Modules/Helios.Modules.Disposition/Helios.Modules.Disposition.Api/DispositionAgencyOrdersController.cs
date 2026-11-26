using System.Globalization;
using System.Text.Json;
using Helios.Modules.Disposition.Application.AgencyOrders;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Disposition.Api;

/// <summary>Anfrage von «Speichern»: Bemerkungen und die Etappen, deren Arbeitspapiere mitgesendet werden.</summary>
public sealed record SaveAgencyOrderRequest(
    Guid AgencyId,
    DateOnly Date,
    Guid DepartmentId,
    uint? Version,
    string? Remarks,
    IReadOnlyList<Guid>? IncludedTaskIds);

/// <summary>Anfrage von «E-Mail senden».</summary>
public sealed record SendAgencyOrderRequest(Guid AgencyId, DateOnly Date, Guid DepartmentId, uint? Version);

/// <summary>Antwort von «Speichern».</summary>
public sealed record AgencyOrderSavedResponse(Guid Id);

/// <summary>
/// Maske «Agentur Bestellung» (Entwurf Disposition 2.5, 5.5 und 8.5): Liste je Tag und Bereich,
/// rechte Seite zur Agentur, Speichern, Bestell-PDF und Versand. Rechte prüfen die Handler.
/// </summary>
/// <remarks>
/// Das PDF trägt die Hinweise als JSON-Liste in <see cref="WarningsHeader"/> und die Anzahl Seiten in
/// <see cref="PageCountHeader"/> (gleich wie die Auftragspapiere).
/// </remarks>
[Route("api/v1/disposition/agency-orders")]
public sealed class DispositionAgencyOrdersController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit den Hinweisen als JSON-Liste.</summary>
    public const string WarningsHeader = "X-Helios-Warnings";

    /// <summary>Kopfzeile mit der Anzahl Seiten.</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>Kopfzeilen tragen nur ASCII: Der Standard von <c>System.Text.Json</c> maskiert alles übrige.</summary>
    private static readonly JsonSerializerOptions _headerJson = new(JsonSerializerDefaults.Web);

    /// <summary>Liste links: Agenturen des Tages und Bereichs mit Status und Versandvermerk.</summary>
    [HttpGet(Name = "DispositionAgencyOrders.List")]
    [ProducesResponseType<IReadOnlyList<AgencyOrderRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] DateOnly date, [FromQuery] Guid departmentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAgencyOrders(date, departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Rechte Seite: Bemerkungen, Ressourcen und Arbeitspapiere der gewählten Agentur.</summary>
    [HttpGet("detail", Name = "DispositionAgencyOrders.Detail")]
    [ProducesResponseType<AgencyOrderDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Detail(
        [FromQuery] Guid agencyId,
        [FromQuery] DateOnly date,
        [FromQuery] Guid departmentId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAgencyOrderDetail(agencyId, date, departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Speichern»: Bemerkungen und Kästchen; legt die Bestellung an, falls sie noch nicht besteht.</summary>
    [HttpPut(Name = "DispositionAgencyOrders.Save")]
    [ProducesResponseType<AgencyOrderSavedResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Save([FromBody] SaveAgencyOrderRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SaveAgencyOrder(body.AgencyId, body.Date, body.DepartmentId, body.Version, body.Remarks ?? string.Empty, body.IncludedTaskIds ?? []),
            cancellationToken);
        return result.IsSuccess ? Ok(new AgencyOrderSavedResponse(result.Value)) : Failure(result);
    }

    /// <summary>«PDF anzeigen»: das Bestell-PDF, ohne Statuswechsel.</summary>
    [HttpGet("pdf", Name = "DispositionAgencyOrders.Pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Pdf(
        [FromQuery] Guid agencyId,
        [FromQuery] DateOnly date,
        [FromQuery] Guid departmentId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new BuildAgencyOrderPdf(agencyId, date, departmentId), cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        var pdf = result.Value;
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(pdf.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[WarningsHeader] = JsonSerializer.Serialize(pdf.Warnings, _headerJson);
        Response.Headers[PageCountHeader] = pdf.PageCount.ToString(CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }

    /// <summary>«E-Mail senden»: Versand an die Agentur; die Antwort nennt Status und Versandvermerk.</summary>
    [HttpPost("send", Name = "DispositionAgencyOrders.Send")]
    [ProducesResponseType<AgencyOrderSent>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Send([FromBody] SendAgencyOrderRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SendAgencyOrder(body.AgencyId, body.Date, body.DepartmentId, body.Version), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
