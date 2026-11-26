using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Angaben eines Typs beim Anlegen.</summary>
public sealed record TypeGroupRequest(string? Name);

/// <summary>Angaben eines Typs beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateTypeGroupRequest(uint Version, string? Name);

/// <summary>Angaben eines Werts beim Anlegen. Ohne <c>Number</c> vergibt das System die nächste freie Nummer.</summary>
public sealed record TypeValueRequest(int? Number, string? Name, string? Abbreviation);

/// <summary>Angaben eines Werts beim Ändern, mit der Versionsmarke des gelesenen Stands. Die Nummer bleibt.</summary>
public sealed record UpdateTypeValueRequest(uint Version, string? Name, string? Abbreviation);

/// <summary>
/// Maske «Typen»: Typen der Firma und ihre Werte.
/// Schreibende Aufrufe liefern den Typ im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/system/types")]
public sealed class TypesController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Name der Route des Einzelabrufs. Routennamen gelten für die ganze Anwendung und
    /// müssen eindeutig sein; deshalb trägt er den Namen der Maske.
    /// </summary>
    private const string GetByIdRoute = "Types.GetById";

    /// <summary>Alle Typen mit ihren Werten, sortiert nach Beschreibung.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TypeGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTypeGroups(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<TypeGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetTypeGroup(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Werte eines Typs für die Auswahllisten anderer Masken. Verlangt nur eine Anmeldung,
    /// nicht das Leserecht der Maske «Typen».
    /// </summary>
    /// <param name="groupKey">Fester Schlüssel des Typs, z. B. 1078 für «Artikelgruppentyp».</param>
    /// <param name="language">Sprachcode der Beschreibung; ohne Angabe Deutsch.</param>
    /// <param name="order"><c>Name</c> (Vorgabe) oder <c>Number</c>.</param>
    /// <param name="includeDeleted">Auch gelöschte Werte liefern (zum Beschriften alter Datensätze).</param>
    [HttpGet("lookup/{groupKey:int}")]
    [ProducesResponseType<IReadOnlyList<TypeValueItem>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lookup(
        int groupKey,
        [FromQuery] string? language,
        [FromQuery] TypeValueOrder order = TypeValueOrder.Name,
        [FromQuery] bool includeDeleted = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListTypeValues(groupKey, language, order, includeDeleted), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Typ ohne Werte an. Den festen Schlüssel vergibt das System.</summary>
    [HttpPost]
    [ProducesResponseType<TypeGroupDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] TypeGroupRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateTypeGroup(body.Name ?? string.Empty), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetTypeGroup(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<TypeGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateTypeGroupRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateTypeGroup(id, body.Version, body.Name ?? string.Empty), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht den Typ samt seinen Werten. Die Zeilen bleiben als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteTypeGroup(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    [HttpPost("{id:guid}/values")]
    [ProducesResponseType<TypeGroupDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddValue(Guid id, [FromBody] TypeValueRequest body, CancellationToken cancellationToken)
    {
        var added = await Sender.Send(
            new AddTypeValue(id, body.Number, body.Name ?? string.Empty, body.Abbreviation), cancellationToken);
        if (added.IsFailed)
        {
            return Failure(added);
        }

        var current = await Sender.Send(new GetTypeGroup(id), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}/values/{valueId:guid}")]
    [ProducesResponseType<TypeGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateValue(
        Guid id, Guid valueId, [FromBody] UpdateTypeValueRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateTypeValue(id, valueId, body.Version, body.Name ?? string.Empty, body.Abbreviation),
            cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht einen Wert. Er bleibt als Historie erhalten; seine Nummer wird nicht neu vergeben.</summary>
    [HttpDelete("{id:guid}/values/{valueId:guid}")]
    [ProducesResponseType<TypeGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteValue(Guid id, Guid valueId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteTypeValue(id, valueId, version), cancellationToken);
        return deleted.IsSuccess ? await Current(id, cancellationToken) : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetTypeGroup(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
