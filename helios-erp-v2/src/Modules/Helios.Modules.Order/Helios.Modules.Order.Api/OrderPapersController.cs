using System.Globalization;
using System.Text.Json;
using FluentResults;
using Helios.Modules.Order.Application.Papers;
using Helios.Shared.Api;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Order.Api;

/// <summary>
/// Auftragspapiere als PDF (Entwurf Auftrag 5.9, 8.3 Paket 7): Auftragsschein, Rüstschein und
/// Lieferschein je Etappe (<c>…/tasks/{taskId}/papers/{kind}</c>), Auftragsbestätigung des ganzen
/// Auftrags (<c>…/papers/confirmation</c>). <c>GET</c> ist die Vorschau ohne Wirkung; <c>POST</c>
/// druckt und vermerkt den Druck (Status, Entwurf 3.9). Kürzel: <c>order-slip</c>,
/// <c>picking-slip</c>, <c>delivery-note</c>, <c>confirmation</c>.
/// </summary>
/// <remarks>
/// Die Hinweise stehen als JSON-Liste in <see cref="WarningsHeader"/>, die nicht ersetzten
/// Platzhalter in <see cref="UnresolvedHeader"/>, die Anzahl Seiten in <see cref="PageCountHeader"/>
/// (gleich wie der Druck der Offerte).
/// </remarks>
[Route("api/v1/order/orders/{orderId:guid}")]
public sealed class OrderPapersController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit den Hinweisen als JSON-Liste.</summary>
    public const string WarningsHeader = "X-Helios-Warnings";

    /// <summary>Kopfzeile mit den nicht ersetzten Platzhaltern als JSON-Liste.</summary>
    public const string UnresolvedHeader = "X-Helios-Unresolved";

    /// <summary>Kopfzeile mit der Anzahl Seiten.</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>Kopfzeilen tragen nur ASCII: Der Standard von <c>System.Text.Json</c> maskiert alles übrige.</summary>
    private static readonly JsonSerializerOptions _headerJson = new(JsonSerializerDefaults.Web);

    /// <summary>Vorschau eines Papiers des ganzen Auftrags (Auftragsbestätigung).</summary>
    [HttpGet("papers/{kind}", Name = "OrderPapers.Preview")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public Task<IActionResult> Preview(Guid orderId, string kind, CancellationToken cancellationToken) =>
        Build(orderId, null, kind, markPrinted: false, cancellationToken);

    /// <summary>Druck eines Papiers des ganzen Auftrags.</summary>
    [HttpPost("papers/{kind}", Name = "OrderPapers.Print")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public Task<IActionResult> Print(Guid orderId, string kind, CancellationToken cancellationToken) =>
        Build(orderId, null, kind, markPrinted: true, cancellationToken);

    /// <summary>Vorschau eines Papiers einer Etappe, ohne Wirkung.</summary>
    [HttpGet("tasks/{taskId:guid}/papers/{kind}", Name = "OrderPapers.TaskPreview")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public Task<IActionResult> TaskPreview(Guid orderId, Guid taskId, string kind, CancellationToken cancellationToken) =>
        Build(orderId, taskId, kind, markPrinted: false, cancellationToken);

    /// <summary>Druck eines Papiers einer Etappe; vermerkt den Druck (Status).</summary>
    [HttpPost("tasks/{taskId:guid}/papers/{kind}", Name = "OrderPapers.TaskPrint")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public Task<IActionResult> TaskPrint(Guid orderId, Guid taskId, string kind, CancellationToken cancellationToken) =>
        Build(orderId, taskId, kind, markPrinted: true, cancellationToken);

    private async Task<IActionResult> Build(Guid orderId, Guid? taskId, string kind, bool markPrinted, CancellationToken cancellationToken)
    {
        if (!OrderPaperKinds.TryParse(kind, out var paperKind))
        {
            return Failure(Result.Fail(new ValidationError("Kind", "Dieses Papier gibt es nicht.")));
        }

        var result = await Sender.Send(new BuildOrderPaper(orderId, taskId, paperKind, markPrinted), cancellationToken);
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
        Response.Headers[UnresolvedHeader] = JsonSerializer.Serialize(pdf.Unresolved, _headerJson);
        Response.Headers[PageCountHeader] = pdf.PageCount.ToString(CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }
}
