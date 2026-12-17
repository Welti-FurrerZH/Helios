using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Shared.Api;
using Helios.Shared.Application.Spreadsheets;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Reports;

/// <summary>Anfrage einer Seite einer Auswertung.</summary>
/// <param name="Filter">Filter.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite; 0 = Vorgabe.</param>
public sealed record WmsReportPageRequest(WmsReportFilter Filter, int Page = 1, int PageSize = 0);

/// <summary>
/// Listen des WMS («Lager-Auswertungen», Entwurf «WMS-Masken» 8.4, Paket OL): Definitionen, eine Seite (auf dem Server
/// geblättert) und die ganze Liste als Excel. Recht <c>warehouse.wms.reports.view</c> prüfen die Abfragen.
/// </summary>
[Route("api/v1/warehouse/wms/reports")]
public sealed class WmsReportsController(ISender sender) : ApiController(sender)
{
    /// <summary>Die 16 Auswertungen mit Filtern und Spalten.</summary>
    [HttpGet(Name = "WmsReports.List")]
    [ProducesResponseType<IReadOnlyList<WmsReportDefinitionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsReports(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Lagerkunden der Filterzeile (Recht der Listen allein, WR-M97; Fundstelle: die Mappen rufen ihre Prozedur mit dem
    /// Lagerkunden als erstem Parameter, Entwurf 2.10).
    /// </summary>
    [HttpGet("clients", Name = "WmsReports.Clients")]
    [ProducesResponseType<IReadOnlyList<WmsReportClientOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Clients(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListWmsReportClients(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Eine Seite einer Auswertung.</summary>
    [HttpPost("{kind}/page", Name = "WmsReports.Page")]
    [ProducesResponseType<WmsReportPageDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Page([FromRoute] WmsReportKind kind, [FromBody] WmsReportPageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new GetWmsReport(kind, request.Filter, request.Page, request.PageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die ganze Auswertung als Excel-Datei («‹Mappe›_‹Lagerkunde-Nr›_‹JJJJMMTT›.xlsx»).</summary>
    [HttpPost("{kind}/excel", Name = "WmsReports.Excel")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, SpreadsheetFormats.XlsxContentType)]
    public async Task<IActionResult> Excel([FromRoute] WmsReportKind kind, [FromBody] WmsReportFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var result = await Sender.Send(new ExportWmsReport(kind, filter), cancellationToken);
        return result.IsSuccess
            ? File(result.Value.Content, SpreadsheetFormats.XlsxContentType, result.Value.FileName)
            : Failure(result);
    }
}
