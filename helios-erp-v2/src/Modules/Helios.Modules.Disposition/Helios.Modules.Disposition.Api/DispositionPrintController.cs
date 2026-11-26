using System.Globalization;
using FluentResults;
using Helios.Modules.Disposition.Application.Printing;
using Helios.Shared.Api;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Disposition.Api;

/// <summary>
/// Drucklisten der Disposition als PDF (Entwurf Disposition 5.6, 8.5):
/// <c>GET api/v1/disposition/print/{kind}?date=&amp;dateTo=&amp;departmentId=&amp;staffMemberId=&amp;sort=</c>.
/// <c>kind</c> ist die Nummer der Liste im Auswahldialog des Originals (1 bis 9,
/// <see cref="DispositionListKind"/>). Lesen ohne Wirkung; die Rechte prüft die Abfrage.
/// </summary>
/// <remarks>Die Anzahl Seiten steht in <see cref="PageCountHeader"/> (gleich wie bei den Auftragspapieren).</remarks>
[Route("api/v1/disposition/print")]
public sealed class DispositionPrintController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit der Anzahl Seiten.</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>Erzeugt die Liste.</summary>
    /// <param name="kind">Nummer der Liste (1 bis 9).</param>
    /// <param name="date">Tag der Liste bzw. «Datum von».</param>
    /// <param name="dateTo">«Datum bis» der Listen mit Zeitraum.</param>
    /// <param name="departmentId">Dispositionsbereich.</param>
    /// <param name="staffMemberId">Mitarbeiter der Mitarbeitereinsatzliste; leer = alle.</param>
    /// <param name="sort">Reihenfolge der Auftragsliste: 1 nach Datum (Vorgabe), 2 nach Auftrags-Nr.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    [HttpGet("{kind:int}", Name = "DispositionPrint.Build")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Build(
        int kind,
        [FromQuery] DateOnly date,
        [FromQuery] DateOnly? dateTo,
        [FromQuery] Guid departmentId,
        [FromQuery] Guid? staffMemberId,
        [FromQuery] int? sort,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(typeof(DispositionListKind), kind))
        {
            return Failure(Result.Fail(new ValidationError("Kind", "Diese Liste gibt es nicht.")));
        }

        var query = new BuildDispositionList(
            (DispositionListKind)kind,
            date,
            dateTo,
            departmentId,
            staffMemberId,
            (DispositionListSort)(sort ?? (int)DispositionListSort.ByDate));
        var result = await Sender.Send(query, cancellationToken);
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
}
