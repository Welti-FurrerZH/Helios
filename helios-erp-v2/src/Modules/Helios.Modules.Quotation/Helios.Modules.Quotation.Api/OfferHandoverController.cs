using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Quotation.Api;

/// <summary>
/// Übergabe an Auftrag und Dossier (Paket 7 der Offerte; Geschäftskern-Vertrag 2.2, Entwurf
/// Offerte 5.10). Routen unter <c>api/v1/quotation/offers</c>, Routennamen <c>OfferHandover.*</c>.
/// </summary>
/// <remarks>
/// Die Befehle <c>MarkOfferOrdered</c>, <c>ReleaseOfferOrder</c> und <c>AssignOfferCustomer</c>
/// haben keine Route: Nur die Adapter von Auftrag und Dossier schicken sie über MediatR (Vertrag M-9).
/// </remarks>
[Route("api/v1/quotation/offers")]
public sealed class OfferHandoverController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Vollständiger Stand der Offerte zum Kopieren in einen Auftrag, mit Beträgen und Kalkulation.
    /// Verlangt das Leserecht der Offerte.
    /// </summary>
    [HttpGet("{id:guid}/snapshot", Name = "OfferHandover.Snapshot")]
    [ProducesResponseType<OfferSnapshotDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Snapshot(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOfferSnapshot(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Kurzangaben mehrerer Offerten, auch gelöschter; unbekannte Ids fehlen in der Antwort.
    /// Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="ids">Die Ids als JSON-Liste, höchstens 200.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    [HttpPost("summaries", Name = "OfferHandover.Summaries")]
    [ProducesResponseType<IReadOnlyList<OfferSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Summaries([FromBody] IReadOnlyList<Guid>? ids, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOfferSummaries(ids ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Auswahl «Offerte wählen» des Dossiers, nach Datum absteigend; ohne Status nur «Offerte
    /// erfasst». Verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("options", Name = "OfferHandover.Options")]
    [ProducesResponseType<PagedResult<OfferOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] string? search,
        [FromQuery] int[]? statusNumbers,
        [FromQuery] Guid? customerId,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? branchId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new SearchOfferOptions(search, statusNumbers, customerId, departmentId, branchId, page, pageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Vorschlag für ein neues Dossier aus der Offerte. Verlangt nur eine Anmeldung.</summary>
    [HttpGet("{id:guid}/dossier-proposal", Name = "OfferHandover.DossierProposal")]
    [ProducesResponseType<OfferDossierProposalDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DossierProposal(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOfferDossierProposal(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Was angeschlossen ist (Dossier); die Maske blendet aus, was fehlt.</summary>
    [HttpGet("capabilities", Name = "OfferHandover.Capabilities")]
    [ProducesResponseType<OfferCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOfferCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
