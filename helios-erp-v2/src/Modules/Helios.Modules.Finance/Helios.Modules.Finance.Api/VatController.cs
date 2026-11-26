using Helios.Modules.Finance.Application.Vat;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Finance.Api;

/// <summary>Angaben eines MwSt.-Codes beim Anlegen.</summary>
public sealed record VatCodeRequest(string Name, string? VatKey);

/// <summary>Angaben eines MwSt.-Codes beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateVatCodeRequest(uint Version, string Name, string? VatKey);

/// <summary>Angaben eines MwSt.-Satzes beim Anlegen.</summary>
public sealed record VatRateRequest(string? Label, string? VatKey, decimal Percentage, DateOnly ValidFrom, DateOnly ValidTo);

/// <summary>Angaben eines MwSt.-Satzes beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateVatRateRequest(
    uint Version, string? Label, string? VatKey, decimal Percentage, DateOnly ValidFrom, DateOnly ValidTo);

/// <summary>
/// Maske «MwSt.»: MwSt.-Codes und ihre datierten Sätze.
/// Schreibende Aufrufe liefern den Code im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/finance/vat")]
public sealed class VatController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string VatCodeByIdRoute = "Vat.GetById";

    /// <summary>Alle MwSt.-Codes mit ihren Sätzen, sortiert nach Bezeichnung.</summary>
    /// <param name="rateDate">Stichtag für <c>currentPercentage</c>; ohne Angabe heute.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<VatCodeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] DateOnly? rateDate, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListVatCodes(rateDate), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Auswahlliste für Belege: alle MwSt.-Codes mit dem am Stichtag gültigen Satz.
    /// Braucht nur eine Anmeldung, nicht das Leserecht der Maske.
    /// </summary>
    /// <param name="date">Stichtag; ohne Angabe heute.</param>
    /// <param name="onlyWithRate">Nur Codes mit einem am Stichtag gültigen Satz.</param>
    [HttpGet("valid")]
    [ProducesResponseType<IReadOnlyList<VatRateOnDateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListValid(
        [FromQuery] DateOnly? date, [FromQuery] bool onlyWithRate, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListVatRatesOn(date, onlyWithRate), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = VatCodeByIdRoute)]
    [ProducesResponseType<VatCodeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, [FromQuery] DateOnly? rateDate, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetVatCode(id, rateDate), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Der am Stichtag gültige Satz eines Codes. Braucht nur eine Anmeldung.</summary>
    /// <param name="id">Id des MwSt.-Codes.</param>
    /// <param name="date">Stichtag; ohne Angabe heute.</param>
    [HttpGet("{id:guid}/valid")]
    [ProducesResponseType<VatRateOnDateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetValid(Guid id, [FromQuery] DateOnly? date, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetVatRateOn(id, date), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<VatCodeDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] VatCodeRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateVatCode(body.Name, body.VatKey), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetVatCode(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(VatCodeByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<VatCodeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateVatCodeRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateVatCode(id, body.Version, body.Name, body.VatKey), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht den MwSt.-Code samt seinen Sätzen. Die Zeilen bleiben als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteVatCode(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    [HttpPost("{id:guid}/rates")]
    [ProducesResponseType<VatCodeDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddRate(Guid id, [FromBody] VatRateRequest body, CancellationToken cancellationToken)
    {
        var added = await Sender.Send(
            new AddVatRate(id, body.Label, body.VatKey, body.Percentage, body.ValidFrom, body.ValidTo), cancellationToken);
        if (added.IsFailed)
        {
            return Failure(added);
        }

        var current = await Sender.Send(new GetVatCode(id), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(VatCodeByIdRoute, new { id }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}/rates/{rateId:guid}")]
    [ProducesResponseType<VatCodeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateRate(
        Guid id, Guid rateId, [FromBody] UpdateVatRateRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateVatRate(id, rateId, body.Version, body.Label, body.VatKey, body.Percentage, body.ValidFrom, body.ValidTo),
            cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht einen MwSt.-Satz. Er bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}/rates/{rateId:guid}")]
    [ProducesResponseType<VatCodeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteRate(Guid id, Guid rateId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteVatRate(id, rateId, version), cancellationToken);
        return deleted.IsSuccess ? await Current(id, cancellationToken) : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetVatCode(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
