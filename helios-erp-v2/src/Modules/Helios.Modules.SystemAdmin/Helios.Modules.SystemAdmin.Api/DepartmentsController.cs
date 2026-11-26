using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>
/// Inhalt der Maske «Bereich» beim Ändern, mit der Versionsmarke des gelesenen Stands.
/// Sparten und Standorte, die in <c>Data</c> fehlen, werden gelöscht.
/// </summary>
public sealed record UpdateDepartmentRequest(uint Version, DepartmentInput? Data);

/// <summary>
/// Maske «Bereich»: Bereiche der Firma mit ihren Sparten und Standorten.
/// Schreibende Aufrufe liefern den Bereich im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/system/departments")]
public sealed class DepartmentsController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Name der Route des Einzelabrufs. Routennamen gelten für die ganze Anwendung und
    /// müssen eindeutig sein; deshalb trägt er den Namen der Maske.
    /// </summary>
    private const string GetByIdRoute = "Departments.GetById";

    /// <summary>Alle Bereiche mit Sparten und Standorten, sortiert nach Nummer. Verlangt das Leserecht der Maske.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DepartmentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListDepartments(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Bereiche für die Auswahllisten anderer Masken, mit Sparten und Standorten. Verlangt nur
    /// eine Anmeldung, nicht das Leserecht der Maske «Bereich».
    /// </summary>
    /// <param name="includeDeleted">Auch gelöschte Einträge liefern (zum Beschriften alter Datensätze).</param>
    /// <param name="schedulingOnly">Nur Dispositionsbereiche.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<DepartmentOption>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] bool includeDeleted = false,
        [FromQuery] bool schedulingOnly = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListDepartmentOptions(includeDeleted, schedulingOnly), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Bereich mit Texten, Sparten und Standorten. Verlangt nur eine Anmeldung.</summary>
    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<DepartmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetDepartment(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Bereich samt den mitgegebenen Sparten und Standorten an.</summary>
    [HttpPost]
    [ProducesResponseType<DepartmentDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] DepartmentInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateDepartment(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetDepartment(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert Bereich, Texte, Sparten und Standorte in einem Zug.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<DepartmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateDepartmentRequest body, CancellationToken cancellationToken)
    {
        // Fehlt «data», meldet der Validator des Befehls das Feld; hier wird nichts erfunden.
        var updated = await Sender.Send(new UpdateDepartment(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetDepartment(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht den Bereich samt Sparten und Standorten. Die Zeilen bleiben als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteDepartment(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
