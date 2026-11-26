using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Order.Api;

/// <summary>Antwort auf das Anlegen: die Id der neuen Zeile (Entwurf 5.3: Befehle geben nur die Id zurück).</summary>
/// <param name="Id">Die neue Id.</param>
public sealed record OrderTaskCreatedResponse(Guid Id);

/// <summary>Angaben einer Etappe mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Version">Versionsmarke der Etappe.</param>
/// <param name="Data">Die Angaben.</param>
public sealed record UpdateOrderTaskRequest(uint Version, OrderTaskData? Data);

/// <summary>Angaben einer Etappenadresse mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Version">Versionsmarke der Adresse.</param>
/// <param name="Data">Die Angaben.</param>
public sealed record UpdateOrderTaskAddressRequest(uint Version, OrderTaskAddressData? Data);

/// <summary>Angaben eines Bedarfs mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Version">Versionsmarke des Bedarfs.</param>
/// <param name="Data">Die Angaben.</param>
public sealed record UpdateOrderTaskRequirementRequest(uint Version, OrderTaskRequirementData? Data);

/// <summary>
/// Etappen eines Auftrags mit Adressen und Bedarf und der Kasten «Währung und Beträge» (Entwurf
/// Auftrag 8.3, Paket 4). Schreibende Aufrufe geben nur die Id zurück; die Oberfläche liest Zeilen
/// und Summen danach neu (Entwurf 5.3). Rechte prüft der Server (<c>order.orders.*</c>).
/// </summary>
[Route("api/v1/order/orders/{orderId:guid}")]
public sealed class OrderTasksController(ISender sender) : ApiController(sender)
{
    private const string TaskRoute = "OrderTasks.GetById";
    private const string AddressesRoute = "OrderTasks.ListAddresses";
    private const string RequirementsRoute = "OrderTasks.ListRequirements";

    /// <summary>Summen, Kurs, «Kurs fehlt», wirksamer Gesamtbetrag und MwSt. am Auftragsdatum.</summary>
    [HttpGet("totals", Name = "OrderTasks.Totals")]
    [ProducesResponseType<OrderTotalsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Totals(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrderTotals(orderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die Etappen des Auftrags (Liste «Bestellung»).</summary>
    [HttpGet("tasks", Name = "OrderTasks.List")]
    [ProducesResponseType<IReadOnlyList<OrderTaskDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOrderTasks(orderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Vorgaben einer neuen Etappe und des Schalters «Depot».</summary>
    [HttpGet("tasks/defaults", Name = "OrderTasks.Defaults")]
    [ProducesResponseType<OrderTaskDefaultsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Defaults(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrderTaskDefaults(orderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Eine Etappe.</summary>
    [HttpGet("tasks/{taskId:guid}", Name = TaskRoute)]
    [ProducesResponseType<OrderTaskDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid orderId, Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrderTask(orderId, taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Neue Etappe; ohne Angaben die Vorgaben (Datum heute, «In Disposition anzeigen» ja).</summary>
    [HttpPost("tasks", Name = "OrderTasks.Add")]
    [ProducesResponseType<OrderTaskCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Add(Guid orderId, [FromBody] OrderTaskData? body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new AddOrderTask(orderId, body), cancellationToken);
        return created.IsSuccess
            ? CreatedAtRoute(TaskRoute, new { orderId, taskId = created.Value }, new OrderTaskCreatedResponse(created.Value))
            : Failure(created);
    }

    /// <summary>Ändert die Angaben einer Etappe.</summary>
    [HttpPut("tasks/{taskId:guid}", Name = "OrderTasks.Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid orderId, Guid taskId, [FromBody] UpdateOrderTaskRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateOrderTask(orderId, taskId, body.Version, body.Data!), cancellationToken);
        return updated.IsSuccess ? NoContent() : Failure(updated);
    }

    /// <summary>Löscht eine Etappe samt Unterzeilen.</summary>
    [HttpDelete("tasks/{taskId:guid}", Name = "OrderTasks.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid orderId, Guid taskId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteOrderTask(orderId, taskId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>«Erweitert kopieren»: Abschrift der Etappe mit allen Unterzeilen; liefert die neue Id.</summary>
    [HttpPost("tasks/{taskId:guid}/copy", Name = "OrderTasks.Copy")]
    [ProducesResponseType<OrderTaskCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Copy(Guid orderId, Guid taskId, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CopyOrderTask(orderId, taskId), cancellationToken);
        return created.IsSuccess
            ? CreatedAtRoute(TaskRoute, new { orderId, taskId = created.Value }, new OrderTaskCreatedResponse(created.Value))
            : Failure(created);
    }

    // ---- Adressen ------------------------------------------------------------------------------

    /// <summary>Die Lade- und Abladeadressen der Etappe.</summary>
    [HttpGet("tasks/{taskId:guid}/addresses", Name = AddressesRoute)]
    [ProducesResponseType<IReadOnlyList<OrderTaskAddressDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAddresses(Guid orderId, Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOrderTaskAddresses(orderId, taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Neue Adresse am Ende der Liste.</summary>
    [HttpPost("tasks/{taskId:guid}/addresses", Name = "OrderTasks.AddAddress")]
    [ProducesResponseType<OrderTaskCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddAddress(Guid orderId, Guid taskId, [FromBody] OrderTaskAddressData? body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new AddOrderTaskAddress(orderId, taskId, body!), cancellationToken);
        return created.IsSuccess
            ? CreatedAtRoute(AddressesRoute, new { orderId, taskId }, new OrderTaskCreatedResponse(created.Value))
            : Failure(created);
    }

    /// <summary>Ändert eine Adresse.</summary>
    [HttpPut("tasks/{taskId:guid}/addresses/{addressId:guid}", Name = "OrderTasks.UpdateAddress")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UpdateAddress(
        Guid orderId,
        Guid taskId,
        Guid addressId,
        [FromBody] UpdateOrderTaskAddressRequest body,
        CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateOrderTaskAddress(orderId, taskId, addressId, body.Version, body.Data!), cancellationToken);
        return updated.IsSuccess ? NoContent() : Failure(updated);
    }

    /// <summary>Löscht eine Adresse.</summary>
    [HttpDelete("tasks/{taskId:guid}/addresses/{addressId:guid}", Name = "OrderTasks.DeleteAddress")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteAddress(Guid orderId, Guid taskId, Guid addressId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteOrderTaskAddress(orderId, taskId, addressId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    // ---- Bedarf --------------------------------------------------------------------------------

    /// <summary>Der Bedarf der Etappe (Fähigkeit, Bewilligung, Menge).</summary>
    [HttpGet("tasks/{taskId:guid}/requirements", Name = RequirementsRoute)]
    [ProducesResponseType<IReadOnlyList<OrderTaskRequirementDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRequirements(Guid orderId, Guid taskId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOrderTaskRequirements(orderId, taskId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Neuer Bedarf.</summary>
    [HttpPost("tasks/{taskId:guid}/requirements", Name = "OrderTasks.AddRequirement")]
    [ProducesResponseType<OrderTaskCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddRequirement(Guid orderId, Guid taskId, [FromBody] OrderTaskRequirementData? body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new AddOrderTaskRequirement(orderId, taskId, body!), cancellationToken);
        return created.IsSuccess
            ? CreatedAtRoute(RequirementsRoute, new { orderId, taskId }, new OrderTaskCreatedResponse(created.Value))
            : Failure(created);
    }

    /// <summary>Ändert einen Bedarf.</summary>
    [HttpPut("tasks/{taskId:guid}/requirements/{requirementId:guid}", Name = "OrderTasks.UpdateRequirement")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UpdateRequirement(
        Guid orderId,
        Guid taskId,
        Guid requirementId,
        [FromBody] UpdateOrderTaskRequirementRequest body,
        CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateOrderTaskRequirement(orderId, taskId, requirementId, body.Version, body.Data!), cancellationToken);
        return updated.IsSuccess ? NoContent() : Failure(updated);
    }

    /// <summary>Löscht einen Bedarf.</summary>
    [HttpDelete("tasks/{taskId:guid}/requirements/{requirementId:guid}", Name = "OrderTasks.DeleteRequirement")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteRequirement(Guid orderId, Guid taskId, Guid requirementId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteOrderTaskRequirement(orderId, taskId, requirementId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
