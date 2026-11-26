using Helios.Modules.Quotation.Application.CalculationTemplates;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Quotation.Api;

/// <summary>
/// Inhalt der Maske «Kalkulationsschema» beim Ändern, mit der Versionsmarke des gelesenen
/// Stands. Zeilen, die in <c>Data.Lines</c> fehlen, werden gelöscht.
/// </summary>
public sealed record UpdateCalculationTemplateRequest(uint Version, CalculationTemplateInput? Data);

/// <summary>
/// Maske «Kalkulationsschema» (Stammdaten › Offerte Einstellungen): Schemas mit ihren Zeilen.
/// Schreibende Aufrufe liefern das Schema im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/quotation/calculation-templates")]
public sealed class CalculationTemplatesController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Name der Route des Einzelabrufs. Routennamen gelten für die ganze Anwendung und
    /// müssen eindeutig sein; deshalb trägt er den Namen der Maske.
    /// </summary>
    private const string GetByIdRoute = "CalculationTemplates.GetById";

    /// <summary>Alle Schemas mit ihren Zeilen, nach Bezeichnung. Verlangt das Leserecht der Maske.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CalculationTemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListCalculationTemplates(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Schemas für die Auswahlliste der Offerte, ohne die Zeilen. Verlangt nur eine Anmeldung,
    /// nicht das Leserecht der Maske «Kalkulationsschema».
    /// </summary>
    /// <param name="carrierTypeNumber">
    /// Nur Schemas dieses Verkehrsträgers (Nummer des Typs 1240) und solche für alle
    /// Verkehrsträger; ohne Angabe alle.
    /// </param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<CalculationTemplateOption>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options([FromQuery] int? carrierTypeNumber = null, CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListCalculationTemplateOptions(carrierTypeNumber), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Schema mit seinen Zeilen. Verlangt das Leserecht der Maske.</summary>
    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<CalculationTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCalculationTemplate(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt ein Schema samt den mitgegebenen Zeilen an.</summary>
    [HttpPost]
    [ProducesResponseType<CalculationTemplateDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CalculationTemplateInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateCalculationTemplate(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetCalculationTemplate(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert Schema und Zeilen in einem Zug.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<CalculationTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCalculationTemplateRequest body, CancellationToken cancellationToken)
    {
        // Fehlt «data», meldet der Validator des Befehls das Feld; hier wird nichts erfunden.
        var updated = await Sender.Send(new UpdateCalculationTemplate(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetCalculationTemplate(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht das Schema samt seinen Zeilen. Die Zeilen bleiben als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteCalculationTemplate(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
