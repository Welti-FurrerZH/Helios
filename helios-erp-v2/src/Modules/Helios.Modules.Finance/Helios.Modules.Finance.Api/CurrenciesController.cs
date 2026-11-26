using Helios.Modules.Finance.Application.Currencies;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Finance.Api;

/// <summary>Angaben einer Währung beim Anlegen.</summary>
public sealed record CurrencyRequest(
    string Name,
    string? IsoCode,
    string? Symbol,
    bool IsBaseCurrency,
    decimal Rate,
    DateOnly ValidFrom,
    DateOnly ValidTo);

/// <summary>Angaben einer Währung beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateCurrencyRequest(
    uint Version,
    string Name,
    string? IsoCode,
    string? Symbol,
    bool IsBaseCurrency,
    decimal Rate,
    DateOnly ValidFrom,
    DateOnly ValidTo);

/// <summary>Angaben einer Kursperiode beim Anlegen.</summary>
public sealed record ExchangeRateRequest(string? Label, decimal Rate, DateOnly ValidFrom, DateOnly ValidTo);

/// <summary>Angaben einer Kursperiode beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateExchangeRateRequest(uint Version, string? Label, decimal Rate, DateOnly ValidFrom, DateOnly ValidTo);

/// <summary>
/// Maske «Währung»: Währungen und ihre Kursperioden.
/// Schreibende Aufrufe liefern die Währung im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/finance/currencies")]
public sealed class CurrenciesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string CurrencyByIdRoute = "Currencies.GetById";

    /// <summary>Alle Währungen mit ihren Kursperioden, sortiert nach Bezeichnung.</summary>
    /// <param name="rateDate">Stichtag für <c>currentRate</c>; ohne Angabe heute.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CurrencyDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] DateOnly? rateDate, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListCurrencies(rateDate), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Währungen für Auswahllisten anderer Masken (Kunde). Verlangt nur eine Anmeldung.</summary>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<CurrencyOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListCurrencyOptions(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = CurrencyByIdRoute)]
    [ProducesResponseType<CurrencyDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, [FromQuery] DateOnly? rateDate, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCurrency(id, rateDate), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Kurs der Währung am Stichtag für andere Masken (Offerte, Auftrag, Rechnung): Hauswährung 1,
    /// sonst die Kursperiode, die den Stichtag einschliesst. Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="id">Die Währung.</param>
    /// <param name="date">Stichtag (JJJJ-MM-TT); erforderlich.</param>
    [HttpGet("{id:guid}/rate")]
    [ProducesResponseType<ExchangeRateOnDateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RateOn(Guid id, [FromQuery] DateOnly date, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetExchangeRate(id, date), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<CurrencyDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CurrencyRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateCurrency(body.Name, body.IsoCode, body.Symbol, body.IsBaseCurrency, body.Rate, body.ValidFrom, body.ValidTo),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetCurrency(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(CurrencyByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<CurrencyDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCurrencyRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateCurrency(id, body.Version, body.Name, body.IsoCode, body.Symbol, body.IsBaseCurrency, body.Rate, body.ValidFrom, body.ValidTo),
            cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht die Währung samt ihren Kursperioden. Die Zeilen bleiben als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteCurrency(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    [HttpPost("{id:guid}/rates")]
    [ProducesResponseType<CurrencyDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddRate(Guid id, [FromBody] ExchangeRateRequest body, CancellationToken cancellationToken)
    {
        var added = await Sender.Send(
            new AddExchangeRate(id, body.Label, body.Rate, body.ValidFrom, body.ValidTo), cancellationToken);
        if (added.IsFailed)
        {
            return Failure(added);
        }

        var current = await Sender.Send(new GetCurrency(id), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(CurrencyByIdRoute, new { id }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}/rates/{rateId:guid}")]
    [ProducesResponseType<CurrencyDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateRate(
        Guid id, Guid rateId, [FromBody] UpdateExchangeRateRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateExchangeRate(id, rateId, body.Version, body.Label, body.Rate, body.ValidFrom, body.ValidTo),
            cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht eine Kursperiode. Sie bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}/rates/{rateId:guid}")]
    [ProducesResponseType<CurrencyDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteRate(Guid id, Guid rateId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteExchangeRate(id, rateId, version), cancellationToken);
        return deleted.IsSuccess ? await Current(id, cancellationToken) : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetCurrency(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
