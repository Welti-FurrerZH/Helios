using Helios.Modules.Quotation.Application.OfferMailing;
using Helios.Shared.Api;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Quotation.Api;

/// <summary>Die Offert-Mail, wie der Benutzer sie im Dialog «Mailen» abschickt.</summary>
/// <param name="TemplateId">Druckvorlage des PDF-Anhangs.</param>
/// <param name="To">Empfänger.</param>
/// <param name="Subject">Betreff.</param>
/// <param name="Body">Text (formatierter Text).</param>
/// <param name="AttachContract">Den Vertrag der Druckvorlage als zweites PDF anhängen.</param>
public sealed record SendOfferMailRequest(Guid TemplateId, IReadOnlyList<string>? To, string? Subject, string? Body, bool AttachContract = false);

/// <summary>
/// Mail und Nachfassen der Offerte (Paket 5; Entwurf «Offerte» 5.8, 5.9 und 8.5). Routen unter
/// <c>api/v1/quotation/offers</c>, Routennamen <c>OfferMail.*</c>.
/// </summary>
[Route("api/v1/quotation/offers")]
public sealed class OfferMailController(ISender sender) : ApiController(sender)
{
    /// <summary>Entwurf der Offert-Mail mit der gewählten Druckvorlage (Empfänger, Betreff, Text, Absender, Anhang).</summary>
    [HttpGet("{id:guid}/mail", Name = "OfferMail.Prepare")]
    [ProducesResponseType<OfferMailDraftDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Prepare(Guid id, [FromQuery] Guid templateId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new PrepareOfferMail(id, templateId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Sendet die Offert-Mail mit dem PDF als Anhang und schreibt das Journal.</summary>
    [HttpPost("{id:guid}/mail", Name = "OfferMail.Send")]
    [ProducesResponseType<OfferMailSentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Send(Guid id, [FromBody] SendOfferMailRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SendOfferMail(id, body.TemplateId, body.To ?? [], body.Subject ?? string.Empty, body.Body ?? string.Empty, body.AttachContract),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Protokoll des Nachfassens (mit <paramref name="offerId"/> nur zu dieser Offerte) und die Einstellungen.</summary>
    [HttpGet("follow-ups", Name = "OfferMail.FollowUps")]
    [ProducesResponseType<OfferFollowUpOverviewDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> FollowUps([FromQuery] Guid? offerId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOfferFollowUps(offerId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Sendet eine noch nicht gesendete Nachfass-Mail sofort; das Ergebnis steht am Eintrag.</summary>
    [HttpPost("follow-ups/{followUpId:guid}/retry", Name = "OfferMail.RetryFollowUp")]
    [ProducesResponseType<OfferFollowUpDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Retry(Guid followUpId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new RetryOfferFollowUp(followUpId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Lauf des Nachfassens von Hand mit dem heutigen Datum, nur für Administratoren; mit
    /// <paramref name="dryRun"/> (Vorgabe) nur ein Probelauf. Das Versandfenster gilt nur für den
    /// Hintergrunddienst.
    /// </summary>
    [HttpPost("follow-up/run", Name = "OfferMail.RunFollowUp")]
    [ProducesResponseType<OfferFollowUpRunDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Run([FromServices] IDateTimeProvider clock, [FromQuery] bool dryRun = true, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var result = await Sender.Send(new RunOfferFollowUp(clock.Today, dryRun), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
