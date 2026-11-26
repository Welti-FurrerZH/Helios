using Helios.Modules.Disposition.Application.Planning;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Disposition.Api;

/// <summary>
/// Maske «Planung» (Entwurf Disposition 5.8, 8.5): reine Leseansicht über mehrere Tage. Die Rechte
/// prüfen die Abfragen (<c>disposition.planning.view</c>; die Tagesabschnitte verlangen nur eine
/// Anmeldung, damit auch die Kachel «Dispoauslastung» des Dashboards sie lesen kann).
/// </summary>
[Route("api/v1/disposition/planning")]
public sealed class DispositionPlanningController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Etappen mit und ohne Zeit, Restmenge je Funktion, Tag und Schritt, Abzüge und Ressourcen-Übersicht:
    /// <c>GET api/v1/disposition/planning?from=&amp;to=&amp;departmentId=&amp;orderStatus=</c>.
    /// </summary>
    /// <param name="from">Erster Tag (JJJJ-MM-TT).</param>
    /// <param name="to">Letzter Tag, höchstens 92 Tage nach dem ersten.</param>
    /// <param name="departmentId">Der Bereich.</param>
    /// <param name="orderStatus">Status des Auftragskopfs; ohne Angabe 15 bis 50.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    [HttpGet(Name = "DispositionPlanning.Get")]
    [ProducesResponseType<PlanningDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] Guid departmentId,
        [FromQuery] int? orderStatus,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPlanning(from, to, departmentId, orderStatus), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Bedarf je Tag und Tagesabschnitt an Personen, Fahrzeugen und je Funktion (R-33):
    /// <c>GET api/v1/disposition/planning/day-parts?from=&amp;to=&amp;departmentId=</c>.
    /// </summary>
    /// <param name="from">Erster Tag (JJJJ-MM-TT).</param>
    /// <param name="to">Letzter Tag, höchstens 92 Tage nach dem ersten.</param>
    /// <param name="departmentId">Der Dispositionsbereich.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    [HttpGet("day-parts", Name = "DispositionPlanning.DayParts")]
    [ProducesResponseType<IReadOnlyList<PlanningDayPartsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DayParts(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] Guid departmentId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPlanningDayParts(from, to, departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
