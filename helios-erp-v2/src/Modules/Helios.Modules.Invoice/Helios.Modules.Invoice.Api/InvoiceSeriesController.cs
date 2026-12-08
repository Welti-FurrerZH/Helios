using System.Globalization;
using System.Text.Json;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Application.Series;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Invoice.Api;

/// <summary>Eine Rechnung des Vorschlags mit den Eingaben der Maske, zum Neurechnen.</summary>
/// <param name="ConfirmAdvanceBilling">Reg. C-093: Periodenende mehr als 12 Monate voraus bestätigt (nur für diesen Aufruf).</param>
public sealed record CalculateSeriesInvoiceRequest(
    Guid DossierId,
    DateOnly PeriodEndDate,
    Guid VatCodeId,
    Guid? ResponsibleUserId,
    SeriesInvoiceInput? Invoice,
    bool ConfirmAdvanceBilling = false);

/// <summary>Die angekreuzten Rechnungen eines Laufs, zum Speichern.</summary>
/// <param name="ExpectedVersion">Versionsmarke des gelesenen Laufs; leer bei einem neuen.</param>
/// <param name="ConfirmAdvanceBilling">Reg. C-093: Periodenende mehr als 12 Monate voraus bestätigt (nur für diesen Aufruf).</param>
public sealed record SaveSeriesRunRequest(
    uint? ExpectedVersion,
    Guid DossierId,
    DateOnly PeriodEndDate,
    Guid VatCodeId,
    Guid? ResponsibleUserId,
    IReadOnlyList<SeriesInvoiceInput>? Invoices,
    bool ConfirmAdvanceBilling = false);

/// <summary>Abschliessen eines Laufs.</summary>
public sealed record FinalizeSeriesRunRequest(uint? ExpectedVersion);

/// <summary>
/// Serienfakturierung (Paket R5; Entwurf «Rechnung» 5.9 und 8.4). Routen unter
/// <c>api/v1/invoice/series</c>, Routennamen <c>InvoiceSeries.*</c>. Die Rechte prüfen die Abfragen
/// und Befehle (<c>invoice.series.view</c>, <c>invoice.series.edit</c>). Vorschlag, Rechnen, PDF des
/// Vorschlags und Speichern lehnen ein Periodenende mehr als 12 Monate voraus ohne
/// <c>confirmAdvanceBilling</c> mit 400 und dem Code <c>invoice.rent.advance_beyond_limit</c> ab (Reg. C-093).
/// </summary>
[Route("api/v1/invoice/series")]
public sealed class InvoiceSeriesController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit den Hinweisen zum PDF (JSON-Liste).</summary>
    public const string WarningsHeader = "X-Helios-Warnings";

    /// <summary>Kopfzeile mit der Seitenzahl des PDF.</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>Kopfzeile des Sammeldrucks: dieser Teil (ab 1).</summary>
    public const string PartHeader = "X-Helios-Part";

    /// <summary>Kopfzeile des Sammeldrucks: Anzahl Teile (ein Teil fasst höchstens 200 Rechnungen).</summary>
    public const string PartCountHeader = "X-Helios-Part-Count";

    /// <summary>Kopfzeile des Sammeldrucks: Anzahl Rechnungen aller Teile.</summary>
    public const string InvoiceCountHeader = "X-Helios-Invoice-Count";

    /// <summary>Kopfzeile des Sammeldrucks: Stand der Auswahl; die weiteren Teile senden ihn als <c>stamp</c> mit.</summary>
    public const string PrintStampHeader = "X-Helios-Print-Stamp";

    private static readonly JsonSerializerOptions _headerJson = new(JsonSerializerDefaults.Web);

    /// <summary>Was die Maske im Augenblick kann: ohne Mietkonto nur Hinweis und Suche.</summary>
    [HttpGet("capabilities", Name = "InvoiceSeries.Capabilities")]
    [ProducesResponseType<SeriesCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetSeriesCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Neu»: Vorschlag für ein Dossier samt den schon gespeicherten Rechnungen des offenen Laufs; ohne Nebenwirkung.</summary>
    [HttpGet("proposal", Name = "InvoiceSeries.Proposal")]
    [ProducesResponseType<SeriesProposalDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Proposal(
        [FromQuery] Guid dossierId,
        [FromQuery] DateOnly periodEndDate,
        [FromQuery] Guid vatCodeId,
        [FromQuery] Guid? responsibleUserId,
        [FromQuery] bool confirmAdvanceBilling = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetSeriesProposal(dossierId, periodEndDate, vatCodeId, responsibleUserId, confirmAdvanceBilling), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Rechnet eine Rechnung des Vorschlags mit den Eingaben der Maske neu; speichert nichts.</summary>
    [HttpPost("calculate", Name = "InvoiceSeries.Calculate")]
    [ProducesResponseType<SeriesInvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Calculate([FromBody] CalculateSeriesInvoiceRequest body, CancellationToken cancellationToken)
    {
        var invoice = body.Invoice ?? new SeriesInvoiceInput(Guid.Empty, null, null, false, null, null, null, null, null, 0, 0m, null);
        var result = await Sender.Send(
            new CalculateSeriesInvoice(body.DossierId, body.PeriodEndDate, body.VatCodeId, body.ResponsibleUserId, invoice, body.ConfirmAdvanceBilling),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Speichern» eines neuen Laufs: jede angekreuzte Rechnung für sich; das Ergebnis nennt je Rechnung Erfolg oder Grund.</summary>
    [HttpPost(Name = "InvoiceSeries.Create")]
    [ProducesResponseType<SeriesRunResultDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> Create([FromBody] SaveSeriesRunRequest body, CancellationToken cancellationToken) =>
        SaveAsync(null, body, cancellationToken);

    /// <summary>«Speichern» in einem bestehenden Lauf; setzt auch einen abgebrochenen Lauf fort, ohne etwas doppelt zu erzeugen.</summary>
    [HttpPut("{id:guid}", Name = "InvoiceSeries.Update")]
    [ProducesResponseType<SeriesRunResultDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> Update(Guid id, [FromBody] SaveSeriesRunRequest body, CancellationToken cancellationToken) =>
        SaveAsync(id, body, cancellationToken);

    /// <summary>«Rechnung wurde definitiv erstellt»: schliesst jede gespeicherte Rechnung des Laufs einzeln ab; wiederholbar.</summary>
    [HttpPost("{id:guid}/finalize", Name = "InvoiceSeries.Finalize")]
    [ProducesResponseType<SeriesRunResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> FinalizeRun(Guid id, [FromBody] FinalizeSeriesRunRequest? body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new FinalizeSeriesRun(id, body?.ExpectedVersion), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Suchen»: Serienrechnungen, auf dem Server gesucht und geblättert, auch die übernommenen.</summary>
    [HttpGet(Name = "InvoiceSeries.Search")]
    [ProducesResponseType<PagedResult<SeriesInvoiceListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] Guid? dossierId,
        [FromQuery] long? invoiceNumberFrom,
        [FromQuery] long? invoiceNumberTo,
        [FromQuery] DateOnly? dateFrom,
        [FromQuery] DateOnly? dateTo,
        [FromQuery] Guid? customerId,
        [FromQuery] Guid? responsibleUserId,
        [FromQuery] string? customerReference,
        [FromQuery] string? loadingCity,
        [FromQuery] string? unloadingCity,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var criteria = new SeriesSearchCriteria(
            dossierId,
            invoiceNumberFrom,
            invoiceNumberTo,
            dateFrom,
            dateTo,
            customerId,
            responsibleUserId,
            customerReference,
            loadingCity,
            unloadingCity);
        var result = await Sender.Send(new SearchSeriesRuns(criteria, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein gespeicherter Lauf mit seinen Rechnungen und, solange er offen ist, dem restlichen Vorschlag.</summary>
    [HttpGet("{id:guid}", Name = "InvoiceSeries.Get")]
    [ProducesResponseType<SeriesProposalDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetSeriesRun(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Liste «Vorschlag Serienfakturierung» als PDF.</summary>
    [HttpGet("proposal/pdf", Name = "InvoiceSeries.ProposalPdf")]
    [Produces("application/pdf", "application/problem+json")]
    public async Task<IActionResult> ProposalPdf(
        [FromQuery] Guid dossierId,
        [FromQuery] DateOnly periodEndDate,
        [FromQuery] Guid vatCodeId,
        [FromQuery] Guid? responsibleUserId,
        [FromQuery] bool confirmAdvanceBilling = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetSeriesProposalPdf(dossierId, periodEndDate, vatCodeId, responsibleUserId, confirmAdvanceBilling), cancellationToken);
        return result.IsSuccess ? PdfFile(result.Value) : Failure(result);
    }

    /// <summary>
    /// Sammeldruck: ein PDF mit den definitiven Rechnungen des Laufs, jede auf neuer Seite mit eigenem
    /// Zahlteil. Danach hält das Journal jeder gedruckten Rechnung den Druck fest (Entwurf 5.9). Ein PDF
    /// fasst höchstens 200 Rechnungen: Ein grösserer Lauf kommt in Teilen (<paramref name="part"/>); die
    /// Kopfzeilen nennen Teil, Anzahl Teile, Anzahl Rechnungen und den Stand der Auswahl. Die weiteren
    /// Teile senden diesen Stand als <paramref name="stamp"/>; hat sich die Auswahl seither geändert,
    /// antwortet der Server mit 409 (<c>invoice.series.print_changed</c>), statt verschobene Teile zu liefern.
    /// </summary>
    [HttpGet("{id:guid}/pdf", Name = "InvoiceSeries.Pdf")]
    [Produces("application/pdf", "application/problem+json")]
    public async Task<IActionResult> Pdf(
        Guid id,
        [FromQuery] SeriesPrintKind kind = SeriesPrintKind.Invoices,
        [FromQuery] SeriesPrintSort sort = SeriesPrintSort.Number,
        [FromQuery] int part = 1,
        [FromQuery] string? stamp = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetSeriesPdf(id, kind, sort, part, stamp), cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        // Das Journal «gedruckt» ist eine Nebenwirkung: Scheitert sie, wird das PDF trotzdem geliefert.
        // Vermerkt werden genau die Rechnungen dieses PDF.
        await Sender.Send(new RecordSeriesPrinted(id, kind, sort, result.Value.Part, result.Value.InvoiceIds), cancellationToken);
        Response.Headers[PartHeader] = result.Value.Part.ToString(CultureInfo.InvariantCulture);
        Response.Headers[PartCountHeader] = result.Value.PartCount.ToString(CultureInfo.InvariantCulture);
        Response.Headers[InvoiceCountHeader] = result.Value.InvoiceCount.ToString(CultureInfo.InvariantCulture);
        Response.Headers[PrintStampHeader] = result.Value.Stamp;
        return PdfFile(result.Value.Pdf);
    }

    /// <summary>Sammelmail: jede definitive Rechnung mit Versandart «Mail» einzeln mit ihrem PDF; das Ergebnis nennt je Rechnung den Ausgang.</summary>
    [HttpPost("{id:guid}/mail", Name = "InvoiceSeries.Mail")]
    [ProducesResponseType<SeriesMailResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Mail(Guid id, [FromQuery] bool force = false, CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new SendSeriesMails(id, force), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    private async Task<IActionResult> SaveAsync(Guid? id, SaveSeriesRunRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SaveSeriesRun(id, body.ExpectedVersion, body.DossierId, body.PeriodEndDate, body.VatCodeId, body.ResponsibleUserId, body.Invoices ?? [], body.ConfirmAdvanceBilling),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Das PDF zur Anzeige (<c>inline</c>) mit Dateiname, Hinweisen und Seitenzahl in den Kopfzeilen.</summary>
    private FileContentResult PdfFile(InvoicePdf pdf)
    {
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(pdf.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[WarningsHeader] = JsonSerializer.Serialize(pdf.Warnings, _headerJson);
        Response.Headers[PageCountHeader] = pdf.PageCount.ToString(CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }
}
