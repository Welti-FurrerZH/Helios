using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentResults;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Application.Papers;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Order.Api;

/// <summary>Rumpf von «Speichern» der Maske «Materialschein bearbeiten».</summary>
/// <param name="Mode">Die Ansicht: 1 bzw. «Ready» = Bereitstellen, 2 bzw. «Location» = Standort.</param>
/// <param name="Changes">Die geänderten Zeilen, höchstens 500.</param>
public sealed record SaveMaterialSlipTasksRequest(
    [property: JsonConverter(typeof(JsonStringEnumConverter<MaterialSlipMode>))] MaterialSlipMode Mode,
    IReadOnlyList<MaterialSlipTaskChange>? Changes);

/// <summary>Rumpf von Vorschau und Druck der beiden Druckmasken.</summary>
/// <param name="TaskIds">Die angehakten Etappen in der Reihenfolge der Liste, höchstens 100.</param>
public sealed record PrintPaperTasksRequest(IReadOnlyList<Guid>? TaskIds);

/// <summary>
/// Die vier Masken rund um den Materialschein (Entwurf Materialschein 8.3, Paket M2): «Materialschein
/// bearbeiten» (<c>material-slips</c>), «Materialschein drucken» (<c>delivery-notes</c>),
/// «Auftragsscheine drucken» (<c>order-slips</c>) und «Materialschein (leer) drucken»
/// (<c>empty-material-slip</c>). Rechte prüft der Server je Maske (R-01); die Rechte der Maske
/// «Auftrag» sind nicht nötig. <c>…/preview</c> erzeugt das PDF ohne Wirkung, <c>…/print</c> dasselbe
/// PDF mit Vermerk (V-03).
/// </summary>
/// <remarks>
/// PDF-Antworten tragen die Kopfzeilen von <see cref="OrderPapersController"/>: die Hinweise als
/// JSON-Liste in <see cref="OrderPapersController.WarningsHeader"/>, die nicht ersetzten Platzhalter
/// in <see cref="OrderPapersController.UnresolvedHeader"/>, die Anzahl Seiten in
/// <see cref="OrderPapersController.PageCountHeader"/>.
/// </remarks>
[Route("api/v1/order/paper-lists")]
public sealed class OrderPaperListsController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeilen tragen nur ASCII: Der Standard von <c>System.Text.Json</c> maskiert alles übrige.</summary>
    private static readonly JsonSerializerOptions _headerJson = new(JsonSerializerDefaults.Web);

    /// <summary>Was die Masken über die Rechte hinaus wissen müssen: Ansichten, eigener Bereich, Anschlüsse.</summary>
    [HttpGet("capabilities", Name = "OrderPaperLists.Capabilities")]
    [ProducesResponseType<PaperListCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPaperListCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// «Materialschein bearbeiten»: die Etappen mit Material im Zeitraum (höchstens 31 Tage), auf dem
    /// Server geblättert. <c>mode</c> = <c>Ready</c> (Vorgabe) oder <c>Location</c>.
    /// </summary>
    [HttpGet("material-slips", Name = "OrderPaperLists.MaterialSlips")]
    [ProducesResponseType<PagedResult<MaterialSlipTaskDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MaterialSlips(
        [FromQuery] MaterialSlipMode mode = MaterialSlipMode.Ready,
        [FromQuery] Guid? departmentId = null,
        [FromQuery(Name = "from")] DateOnly? dateFrom = null,
        [FromQuery(Name = "to")] DateOnly? dateTo = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PaperListLimits.PageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new ListMaterialSlipTasks(mode, departmentId, dateFrom ?? default, dateTo, page, pageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// «Materialschein bearbeiten», Speichern: hebt angehakte Etappen auf Status 20 (Ansicht
    /// Bereitstellen) bzw. setzt den Standort (Ansicht Standort). Sendet nur geänderte Zeilen.
    /// </summary>
    [HttpPut("material-slips", Name = "OrderPaperLists.SaveMaterialSlips")]
    [ProducesResponseType<MaterialSlipSaveResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveMaterialSlips([FromBody] SaveMaterialSlipTasksRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SaveMaterialSlipTasks(body.Mode, body.Changes ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Materialschein drucken»: die Etappen des Tages mit Material, höchstens 500.</summary>
    [HttpGet("delivery-notes", Name = "OrderPaperLists.DeliveryNotes")]
    [ProducesResponseType<PaperTaskListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeliveryNotes(
        [FromQuery] DateOnly? date = null,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] bool copy = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListDeliveryNoteTasks(date ?? default, departmentId, copy), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Materialschein drucken», Druckvorschau: ein PDF aller angehakten Etappen, ohne Wirkung.</summary>
    [HttpPost("delivery-notes/preview", Name = "OrderPaperLists.PreviewDeliveryNotes")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> DeliveryNotesPreview([FromBody] PrintPaperTasksRequest body, CancellationToken cancellationToken) =>
        Pdf(await Sender.Send(new PrintDeliveryNotes(body.TaskIds ?? [], MarkPrinted: false), cancellationToken));

    /// <summary>«Materialschein drucken», Drucken: dasselbe PDF; vermerkt den Druck (Status 22).</summary>
    [HttpPost("delivery-notes/print", Name = "OrderPaperLists.PrintDeliveryNotes")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> DeliveryNotesPrint([FromBody] PrintPaperTasksRequest body, CancellationToken cancellationToken) =>
        Pdf(await Sender.Send(new PrintDeliveryNotes(body.TaskIds ?? [], MarkPrinted: true), cancellationToken));

    /// <summary>«Auftragsscheine drucken»: die Etappen des Tages nach Status und Zuteilung, höchstens 500.</summary>
    [HttpGet("order-slips", Name = "OrderPaperLists.OrderSlips")]
    [ProducesResponseType<PaperTaskListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OrderSlips(
        [FromQuery] DateOnly? date = null,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] bool copy = false,
        [FromQuery] bool notScheduled = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListOrderSlipTasks(date ?? default, departmentId, copy, notScheduled), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Auftragsscheine drucken», Druckvorschau: ein PDF aller angehakten Etappen, ohne Wirkung.</summary>
    [HttpPost("order-slips/preview", Name = "OrderPaperLists.PreviewOrderSlips")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> OrderSlipsPreview([FromBody] PrintPaperTasksRequest body, CancellationToken cancellationToken) =>
        Pdf(await Sender.Send(new PrintOrderSlips(body.TaskIds ?? [], MarkPrinted: false), cancellationToken));

    /// <summary>«Auftragsscheine drucken», Drucken: dasselbe PDF; disponierte Etappen steigen auf Status 26.</summary>
    [HttpPost("order-slips/print", Name = "OrderPaperLists.PrintOrderSlips")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> OrderSlipsPrint([FromBody] PrintPaperTasksRequest body, CancellationToken cancellationToken) =>
        Pdf(await Sender.Send(new PrintOrderSlips(body.TaskIds ?? [], MarkPrinted: true), cancellationToken));

    /// <summary>«Materialschein (leer) drucken»: ein PDF mit <paramref name="copies"/> gleichen Exemplaren (1 bis 50).</summary>
    [HttpGet("empty-material-slip", Name = "OrderPaperLists.EmptyMaterialSlip")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> EmptyMaterialSlip([FromQuery] int copies = 1, CancellationToken cancellationToken = default) =>
        Pdf(await Sender.Send(new PrintEmptyMaterialSlips(copies), cancellationToken));

    private IActionResult Pdf(Result<OrderPaperPdf> result)
    {
        if (result.IsFailed)
        {
            return Failure(result);
        }

        var pdf = result.Value;
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(pdf.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[OrderPapersController.WarningsHeader] = JsonSerializer.Serialize(pdf.Warnings, _headerJson);
        Response.Headers[OrderPapersController.UnresolvedHeader] = JsonSerializer.Serialize(pdf.Unresolved, _headerJson);
        Response.Headers[OrderPapersController.PageCountHeader] = pdf.PageCount.ToString(CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }
}
