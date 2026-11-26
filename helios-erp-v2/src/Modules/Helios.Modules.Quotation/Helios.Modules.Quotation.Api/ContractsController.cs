using Helios.Modules.Quotation.Application.Contracts;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Quotation.Api;

/// <summary>
/// Inhalt der Maske «Vertrag» beim Ändern, mit der Versionsmarke des gelesenen Stands.
/// Textblöcke, die in <c>Data.Blocks</c> fehlen, werden gelöscht.
/// </summary>
public sealed record UpdateContractRequest(uint Version, ContractInput? Data);

/// <summary>
/// Maske «Vertrag» (Stammdaten › Offerte Einstellungen): Verträge mit ihren Textblöcken.
/// Schreibende Aufrufe liefern den Vertrag im Stand nach dem Speichern zurück. Der Vertragstext
/// eines Textblocks ist formatierter Text (<c>docs/druck/formatierte-texte.md</c>): Der Server
/// prüft ihn bei jedem Speichern und gibt den geprüften Text zurück. Titel und Name sind reiner
/// Text.
/// </summary>
[Route("api/v1/quotation/contracts")]
public sealed class ContractsController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Name der Route des Einzelabrufs. Routennamen gelten für die ganze Anwendung und
    /// müssen eindeutig sein; deshalb trägt er den Namen der Maske.
    /// </summary>
    private const string GetByIdRoute = "Contracts.GetById";

    /// <summary>Alle Verträge mit ihren Textblöcken, nach Sortierung und Name. Verlangt das Leserecht der Maske.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ContractDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListContracts(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Verträge für die Auswahllisten anderer Masken, mit dem Titel und dem reinen Text
    /// (<c>textPlain</c>, Deutsch, ohne Formatierung) der Textblöcke. Verlangt nur eine
    /// Anmeldung, nicht das Leserecht der Maske «Vertrag».
    /// </summary>
    /// <param name="departmentId">Nur Verträge dieses Bereichs und solche ohne Bereich; ohne Angabe alle.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<ContractOption>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options([FromQuery] Guid? departmentId = null, CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListContractOptions(departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Vertrag mit seinen Textblöcken. Verlangt das Leserecht der Maske.</summary>
    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<ContractDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetContract(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Vertrag samt den mitgegebenen Textblöcken an.</summary>
    [HttpPost]
    [ProducesResponseType<ContractDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] ContractInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateContract(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetContract(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert Vertrag und Textblöcke in einem Zug.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<ContractDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateContractRequest body, CancellationToken cancellationToken)
    {
        // Fehlt «data», meldet der Validator des Befehls das Feld; hier wird nichts erfunden.
        var updated = await Sender.Send(new UpdateContract(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetContract(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht den Vertrag samt seinen Textblöcken. Die Zeilen bleiben als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteContract(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
