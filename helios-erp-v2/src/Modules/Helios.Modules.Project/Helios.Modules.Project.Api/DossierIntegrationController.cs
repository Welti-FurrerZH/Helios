using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Project.Api;

/// <summary>Ids der Dossiers, deren Kurzangaben gewünscht sind (höchstens 200).</summary>
public sealed record DossierSummariesRequest(IReadOnlyList<Guid>? Ids);

/// <summary>Ids der Aufträge, deren Checklisten-Kennzeichen gewünscht sind (höchstens 200).</summary>
public sealed record OrderChecklistFlagsRequest(IReadOnlyList<Guid>? OrderIds);

/// <summary>
/// Was das Dossier anderen Masken anbietet (Geschäftskern-Vertrag 2.3; Entwurf 6.5). Eigener
/// Controller für die festen Pfadteile <c>capabilities</c>, <c>summaries</c>, <c>by-quotation</c> und
/// <c>order-checklist-flags</c> (Entwurf 8.3). Verlangt nur eine Anmeldung.
/// </summary>
[Route("api/v1/project/dossiers")]
public sealed class DossierIntegrationController(ISender sender) : ApiController(sender)
{
    /// <summary>Was die angeschlossenen Module schon können; die Maske blendet den Rest aus.</summary>
    [HttpGet("capabilities")]
    [ProducesResponseType<DossierCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCapabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetDossierCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Kurzangaben mehrerer Dossiers mit Zustand, auch inaktiver und gelöschter.</summary>
    [HttpPost("summaries")]
    [ProducesResponseType<IReadOnlyList<DossierSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSummaries([FromBody] DossierSummariesRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new GetDossierSummaries(body.Ids ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die nicht gelöschten Dossiers, die diese Offerte führen.</summary>
    [HttpGet("by-quotation/{quotationId:guid}")]
    [ProducesResponseType<IReadOnlyList<DossierSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> FindByQuotation(Guid quotationId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new FindDossiersByQuotation(quotationId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Je Auftrag mit Verknüpfung: Checkliste, «Serienrechnung», «Vorauszahlung».</summary>
    [HttpPost("order-checklist-flags")]
    [ProducesResponseType<IReadOnlyList<OrderChecklistFlagsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrderChecklistFlags([FromBody] OrderChecklistFlagsRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new GetOrderChecklistFlags(body.OrderIds ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
