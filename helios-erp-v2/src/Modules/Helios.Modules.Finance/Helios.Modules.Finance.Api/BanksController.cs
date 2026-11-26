using Helios.Modules.Finance.Application.Banks;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Finance.Api;

/// <summary>Angaben einer Bank beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateBankRequest : BankInput
{
    public uint Version { get; init; }
}

/// <summary>
/// Maske «Bank»: die Bankverbindungen der Firma.
/// Schreibende Aufrufe liefern die Bank im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/finance/banks")]
public sealed class BanksController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string BankByIdRoute = "Banks.GetById";

    /// <summary>Alle Bankverbindungen, sortiert nach Name und Ort.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<BankDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListBanks(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Banken für Auswahllisten anderer Masken (Kunde), ohne Kontoangaben. Verlangt nur eine
    /// Anmeldung.
    /// </summary>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<BankOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListBankOptions(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = BankByIdRoute)]
    [ProducesResponseType<BankDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetBank(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<BankDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] BankInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateBank(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetBank(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(BankByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<BankDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateBankRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateBank(id, body.Version, body), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetBank(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Bank. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteBank(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
