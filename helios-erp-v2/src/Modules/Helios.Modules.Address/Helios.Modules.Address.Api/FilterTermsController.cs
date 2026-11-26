using Helios.Modules.Address.Application.FilterTerms;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Address.Api;

/// <summary>Angaben einer Gruppe beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateFilterTermGroupRequest(uint Version, string? Name);

/// <summary>Angaben eines Filterbegriffs beim Anlegen.</summary>
public sealed record FilterTermRequest(string? Name);

/// <summary>Angaben eines Filterbegriffs beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateFilterTermRequest(uint Version, string? Name);

/// <summary>
/// Maske «Adressen Filterbegriffe»: Gruppen und ihre Filterbegriffe.
/// Schreibende Aufrufe liefern die Gruppe im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/address/filter-terms")]
public sealed class FilterTermsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string GroupByIdRoute = "FilterTerms.GetById";

    /// <summary>Alle Gruppen mit ihren Begriffen, sortiert nach Nummer. Verlangt das Recht auf die Maske.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<FilterTermGroupDto>>(StatusCodes.Status200OK)]
    public Task<IActionResult> List(CancellationToken cancellationToken) => CurrentList(cancellationToken);

    /// <summary>
    /// Gruppen und Begriffe für die Auswahl in anderen Masken (Adresse, Adresssuche). Verlangt
    /// nur eine Anmeldung.
    /// </summary>
    /// <param name="includeDeleted">Auch gelöschte Begriffe liefern, um bestehende Verweise anzuzeigen.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<FilterTermGroupOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options([FromQuery] bool includeDeleted, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListFilterTermOptions(includeDeleted), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GroupByIdRoute)]
    [ProducesResponseType<FilterTermGroupDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    /// <summary>
    /// Legt die Gruppen 1 («Kategorie») und 2 («Branche») der Maske «Adresse» an, soweit sie
    /// fehlen, und liefert alle Gruppen.
    /// </summary>
    [HttpPost("standard-groups")]
    [ProducesResponseType<IReadOnlyList<FilterTermGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateStandardGroups(CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateStandardFilterTermGroups(), cancellationToken);
        return created.IsSuccess ? await CurrentList(cancellationToken) : Failure(created);
    }

    /// <summary>Ändert den Namen einer Gruppe. Die Nummer bleibt.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<FilterTermGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateFilterTermGroupRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateFilterTermGroup(id, body.Version, body.Name ?? string.Empty), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    [HttpPost("{id:guid}/terms")]
    [ProducesResponseType<FilterTermGroupDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddTerm(Guid id, [FromBody] FilterTermRequest body, CancellationToken cancellationToken)
    {
        var added = await Sender.Send(new AddFilterTerm(id, body.Name ?? string.Empty), cancellationToken);
        if (added.IsFailed)
        {
            return Failure(added);
        }

        var current = await Sender.Send(new GetFilterTermGroup(id), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GroupByIdRoute, new { id }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}/terms/{termId:guid}")]
    [ProducesResponseType<FilterTermGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTerm(
        Guid id, Guid termId, [FromBody] UpdateFilterTermRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateFilterTerm(id, termId, body.Version, body.Name ?? string.Empty), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht einen Begriff. Er bleibt als Historie erhalten; Adressen zeigen ihn weiterhin.</summary>
    [HttpDelete("{id:guid}/terms/{termId:guid}")]
    [ProducesResponseType<FilterTermGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteTerm(Guid id, Guid termId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteFilterTerm(id, termId, version), cancellationToken);
        return deleted.IsSuccess ? await Current(id, cancellationToken) : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetFilterTermGroup(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    private async Task<IActionResult> CurrentList(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListFilterTermGroups(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
