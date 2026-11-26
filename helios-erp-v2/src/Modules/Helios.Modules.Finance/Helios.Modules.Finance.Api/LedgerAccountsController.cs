using Helios.Modules.Finance.Application.LedgerAccounts;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Finance.Api;

/// <summary>Angaben eines Buchungskontos beim Anlegen.</summary>
/// <param name="TypeNumber">Nummer des Werts im Typ «Kontoart» (Gruppenschlüssel 1152); 0 = kein Typ.</param>
/// <param name="DepartmentId">Id des Bereichs; <c>null</c> = kein Bereich.</param>
public sealed record LedgerAccountRequest(
    string AccountNumber,
    string? Description,
    int TypeNumber,
    Guid? DepartmentId);

/// <summary>Angaben eines Buchungskontos beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateLedgerAccountRequest(
    uint Version,
    string AccountNumber,
    string? Description,
    int TypeNumber,
    Guid? DepartmentId);

/// <summary>
/// Maske «Buchungskonto». Schreibende Aufrufe liefern das Konto im Stand nach dem
/// Speichern zurück.
/// </summary>
[Route("api/v1/finance/ledger-accounts")]
public sealed class LedgerAccountsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string AccountByIdRoute = "LedgerAccounts.GetById";

    /// <summary>Alle Buchungskonten, sortiert nach Kontonummer.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<LedgerAccountDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListLedgerAccounts(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Buchungskonten für Auswahllisten anderer Masken (Artikel, Rechnung, Auftrag). Verlangt
    /// nur eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Nur Konten dieses Bereichs; ohne Angabe die Konten aller Bereiche.</param>
    /// <param name="typeNumber">Nur Konten dieses Typs (Nummer im Typ 1152); ohne Angabe alle.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<LedgerAccountOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] Guid? departmentId,
        [FromQuery] int? typeNumber,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListLedgerAccountOptions(departmentId, typeNumber), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = AccountByIdRoute)]
    [ProducesResponseType<LedgerAccountDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetLedgerAccount(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<LedgerAccountDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] LedgerAccountRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateLedgerAccount(body.AccountNumber, body.Description, body.TypeNumber, body.DepartmentId),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetLedgerAccount(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(AccountByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<LedgerAccountDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateLedgerAccountRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateLedgerAccount(id, body.Version, body.AccountNumber, body.Description, body.TypeNumber, body.DepartmentId),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetLedgerAccount(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht das Buchungskonto. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteLedgerAccount(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
