using Helios.Modules.Address.Application.Salutations;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Address.Api;

/// <summary>Angaben einer Anrede beim Anlegen.</summary>
/// <param name="Name">Anrede auf Deutsch.</param>
/// <param name="LetterForm">Briefanrede auf Deutsch.</param>
/// <param name="Translations">Übersetzungen (fr, it, en); darf fehlen.</param>
public sealed record SalutationRequest(
    string Name,
    string? LetterForm,
    bool IsImpersonal,
    IReadOnlyList<SalutationTranslationInput>? Translations);

/// <summary>Angaben einer Anrede beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateSalutationRequest(
    uint Version,
    string Name,
    string? LetterForm,
    bool IsImpersonal,
    IReadOnlyList<SalutationTranslationInput>? Translations);

/// <summary>
/// Maske «Anrede»: Anreden mit ihren Briefanreden und Übersetzungen.
/// Schreibende Aufrufe liefern die Anrede im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/address/salutations")]
public sealed class SalutationsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string SalutationByIdRoute = "Salutations.GetById";

    /// <summary>Alle Anreden, sortiert nach der deutschen Anrede. Verlangt das Recht auf die Maske.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SalutationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListSalutations(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Anreden für Auswahllisten anderer Masken (Adresse, Kontakt, Benutzer) mit den Texten aller
    /// Sprachen. Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="includeDeleted">Auch gelöschte Anreden liefern, um bestehende Verweise anzuzeigen.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<SalutationOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options([FromQuery] bool includeDeleted, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListSalutationOptions(includeDeleted), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = SalutationByIdRoute)]
    [ProducesResponseType<SalutationDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    [HttpPost]
    [ProducesResponseType<SalutationDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] SalutationRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateSalutation(body.Name, body.LetterForm, body.IsImpersonal, body.Translations ?? []),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetSalutation(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(SalutationByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<SalutationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateSalutationRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateSalutation(id, body.Version, body.Name, body.LetterForm, body.IsImpersonal, body.Translations ?? []),
            cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht die Anrede. Die Zeile bleibt erhalten; bestehende Verweise bleiben lesbar.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteSalutation(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetSalutation(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
