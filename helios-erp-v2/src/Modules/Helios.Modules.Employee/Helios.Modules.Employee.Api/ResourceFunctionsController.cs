using Helios.Modules.Employee.Application.Functions;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Employee.Api;

/// <summary>Angaben einer Funktion beim Anlegen.</summary>
public sealed record ResourceFunctionRequest(
    string Name,
    string? Description,
    int Kind,
    int? Specification,
    int SortOrder,
    bool IsActive,
    Guid? SubstituteFunctionId);

/// <summary>Angaben einer Funktion beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateResourceFunctionRequest(
    uint Version,
    string Name,
    string? Description,
    int Kind,
    int? Specification,
    int SortOrder,
    bool IsActive,
    Guid? SubstituteFunctionId);

/// <summary>
/// Maske «Funktion» (Stammdaten › Ressource). Schreibende Aufrufe liefern die Funktion im Stand
/// nach dem Speichern zurück.
/// </summary>
[Route("api/v1/employee/functions")]
public sealed class ResourceFunctionsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string FunctionByIdRoute = "ResourceFunctions.GetById";

    /// <summary>Alle Funktionen, auch die nicht aktiven, sortiert nach Art und Sortierung.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ResourceFunctionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListResourceFunctions(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Auswahlliste für andere Masken; verlangt nur eine Anmeldung. <paramref name="kind"/>:
    /// 1 Funktion, 2 Fähigkeit, 3 Beurteilung, 4 Fahrzeugtyp. <paramref name="target"/>:
    /// <c>Employee</c> oder <c>Vehicle</c>.
    /// </summary>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<ResourceFunctionOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] int? kind,
        [FromQuery] ResourceFunctionTarget? target,
        [FromQuery] bool includeInactive,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListResourceFunctionOptions(kind, target, includeInactive), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = FunctionByIdRoute)]
    [ProducesResponseType<ResourceFunctionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetResourceFunction(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<ResourceFunctionDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] ResourceFunctionRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateResourceFunction(
                body.Name,
                body.Description,
                body.Kind,
                body.Specification,
                body.SortOrder,
                body.IsActive,
                body.SubstituteFunctionId),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetResourceFunction(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(FunctionByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ResourceFunctionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateResourceFunctionRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateResourceFunction(
                id,
                body.Version,
                body.Name,
                body.Description,
                body.Kind,
                body.Specification,
                body.SortOrder,
                body.IsActive,
                body.SubstituteFunctionId),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetResourceFunction(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Funktion. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteResourceFunction(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
