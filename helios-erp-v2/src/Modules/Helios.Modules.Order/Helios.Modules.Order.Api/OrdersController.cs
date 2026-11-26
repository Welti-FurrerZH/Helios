using FluentResults;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Api;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Order.Api;

/// <summary>Angaben beim Anlegen eines Auftrags (Vertrag 2.4, <c>CreateOrder</c>).</summary>
/// <param name="DossierId">
/// Muss leer sein: Aufträge eines Dossiers entstehen nur über «Auftrag hinzufügen» im Dossier
/// (Vertrag 2.3, <c>POST project/dossiers/{id}/orders</c>), damit Verknüpfung, Checkliste und die
/// Prüfungen des Dossiers nicht umgangen werden.
/// </param>
/// <param name="QuotationId">Offerte, von der der Auftrag eine Abschrift wird.</param>
/// <param name="CustomerId">Debitor; nur ohne Dossier.</param>
/// <param name="DepartmentId">Bereich; nur ohne Dossier und ohne Offerte.</param>
/// <param name="BranchId">Sparte; nur ohne Dossier und ohne Offerte.</param>
public sealed record CreateOrderRequest(Guid? DossierId, Guid? QuotationId, Guid? CustomerId, Guid? DepartmentId, Guid? BranchId);

/// <summary>Kopf mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Version">Versionsmarke des Kopfs.</param>
/// <param name="Data">Die Angaben des Kopfs.</param>
/// <param name="FlatTotalInForeignCurrency">Der Pauschalbetrag wurde in Fremdwährung eingegeben (R-23); leer = der Server erkennt es.</param>
public sealed record UpdateOrderRequest(uint Version, OrderHeaderData? Data, bool? FlatTotalInForeignCurrency = null);

/// <summary>Versionsmarke des gelesenen Kopfs (z. B. für «Kurs aktualisieren»).</summary>
/// <param name="Version">Versionsmarke des Kopfs.</param>
public sealed record OrderVersionRequest(uint Version);

/// <summary>Ziel einer Kopie (Vertrag 2.4, <c>CopyOrder</c>).</summary>
/// <param name="TargetDepartmentId">Bereich der Kopie; vorerst der Bereich der Quelle (Reg. C-048).</param>
/// <param name="TargetBranchId">Sparte der Kopie; leer = die der Quelle.</param>
/// <param name="AsSubOrder">Die Kopie wird Unterauftrag der Quelle, ohne Positionen.</param>
public sealed record CopyOrderRequest(Guid TargetDepartmentId, Guid? TargetBranchId, bool AsSubOrder);

/// <summary>Ziel einer Verschiebung (Vertrag 2.4, <c>MoveOrderToDossier</c>).</summary>
/// <param name="DossierId">Das Ziel-Dossier.</param>
public sealed record MoveOrderRequest(Guid DossierId);

/// <summary>
/// Maske «Auftrag», Kopf (Paket 3; Entwurf 8.3): Suche, Einzelabruf, Auswahl, Anlegen, Ändern,
/// Kurs, Kopieren, Verschieben, Löschen und die Angebote an Dossier und Offerte (Vertrag 2.4).
/// Schreibende Aufrufe liefern den Auftrag im Stand nach dem Speichern; Etappen, Positionen und
/// Summen liest die Oberfläche über die Routen des Pakets 4.
/// </summary>
[Route("api/v1/order/orders")]
public sealed class OrdersController(ISender sender) : ApiController(sender)
{
    /// <summary>Name der Route des Einzelabrufs; Routennamen gelten anwendungsweit.</summary>
    private const string GetByIdRoute = "Orders.GetById";

    /// <summary>Eine Seite der Suche, nach Auftragsnummer.</summary>
    [HttpGet(Name = "Orders.Search")]
    [ProducesResponseType<PagedResult<OrderListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] string? text,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? branchId,
        [FromQuery] int[]? statusNumbers,
        [FromQuery] Guid? customerId,
        [FromQuery] Guid? addressId,
        [FromQuery] Guid? dossierId,
        [FromQuery] Guid? quotationId,
        [FromQuery] Guid? responsibleUserId,
        [FromQuery] Guid? externalUserId,
        [FromQuery] DateOnly? orderDateFrom,
        [FromQuery] DateOnly? orderDateTo,
        [FromQuery] DateOnly? taskDateFrom,
        [FromQuery] DateOnly? taskDateTo,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new SearchOrders
            {
                Text = text,
                DepartmentId = departmentId,
                BranchId = branchId,
                StatusNumbers = statusNumbers,
                CustomerId = customerId,
                AddressId = addressId,
                DossierId = dossierId,
                QuotationId = quotationId,
                ResponsibleUserId = responsibleUserId,
                ExternalUserId = externalUserId,
                OrderDateFrom = orderDateFrom,
                OrderDateTo = orderDateTo,
                TaskDateFrom = taskDateFrom,
                TaskDateTo = taskDateTo,
                Page = page,
                PageSize = pageSize,
            },
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Was die Maske von Dossier und Offerte nutzen kann.</summary>
    [HttpGet("capabilities", Name = "Orders.Capabilities")]
    [ProducesResponseType<OrderCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrderCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Auswahlzeilen für andere Masken (nur Anmeldung).</summary>
    [HttpGet("options", Name = "Orders.Options")]
    [ProducesResponseType<PagedResult<OrderOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListOrderOptions(search, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Auftrag als Auswahlzeile, auch ein gelöschter.</summary>
    [HttpGet("options/{id:guid}", Name = "Orders.Option")]
    [ProducesResponseType<OrderOptionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Option(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrderOption(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die Aufträge eines Dossiers samt Unteraufträgen (Vertrag 2.4).</summary>
    [HttpGet("by-dossier/{dossierId:guid}", Name = "Orders.ByDossier")]
    [ProducesResponseType<IReadOnlyList<OrderSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ByDossier(Guid dossierId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOrdersOfDossier(dossierId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die Aufträge einer Offerte (Vertrag 2.4; Oberfläche der Offerte).</summary>
    [HttpGet("by-quotation/{quotationId:guid}", Name = "Orders.ByQuotation")]
    [ProducesResponseType<IReadOnlyList<OrderSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ByQuotation(Guid quotationId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOrdersOfQuotation(quotationId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Auftrag mit Kopf, Sperrgründen und Bearbeitbarkeit.</summary>
    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOrder(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Auftrag an (leer mit Etappe 1 oder aus einer Offerte).</summary>
    [HttpPost(Name = "Orders.Create")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateOrderRequest? body, CancellationToken cancellationToken)
    {
        if (body?.DossierId is not null)
        {
            return Failure(Result.Fail(new ValidationError(
                nameof(CreateOrderRequest.DossierId),
                "Aufträge eines Dossiers legt man im Dossier an («Auftrag hinzufügen»).")));
        }

        var created = await Sender.Send(
            new CreateOrder(body?.DossierId, body?.QuotationId, body?.CustomerId, body?.DepartmentId, body?.BranchId),
            cancellationToken);
        return await CreatedOrderAsync(created, cancellationToken);
    }

    /// <summary>«Speichern»: Kopf und Texte.</summary>
    [HttpPut("{id:guid}", Name = "Orders.Update")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateOrderRequest body, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(
            id,
            await Sender.Send(new UpdateOrder(id, body.Version, body.Data!, body.FlatTotalInForeignCurrency), cancellationToken),
            cancellationToken);

    /// <summary>«Kurs aktualisieren»: Kurs am Auftragsdatum, danach neu gerechnet.</summary>
    [HttpPost("{id:guid}/exchange-rate", Name = "Orders.RefreshExchangeRate")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshExchangeRate(Guid id, [FromBody] OrderVersionRequest body, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(id, await Sender.Send(new RefreshExchangeRate(id, body.Version), cancellationToken), cancellationToken);

    /// <summary>Kopiert den Auftrag ins selbe Dossier; liefert die Kopie.</summary>
    [HttpPost("{id:guid}/copy", Name = "Orders.Copy")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Copy(Guid id, [FromBody] CopyOrderRequest body, CancellationToken cancellationToken) =>
        await CreatedOrderAsync(
            await Sender.Send(new CopyOrder(id, body.TargetDepartmentId, body.TargetBranchId, body.AsSubOrder), cancellationToken),
            cancellationToken);

    /// <summary>Verschiebt den Auftrag samt Unteraufträgen; liefert die Ids der mitverschobenen Unteraufträge.</summary>
    [HttpPost("{id:guid}/move", Name = "Orders.Move")]
    [ProducesResponseType<IReadOnlyList<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Move(Guid id, [FromBody] MoveOrderRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new MoveOrderToDossier(id, body.DossierId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Löscht den Auftrag (weich) samt Unterzeilen.</summary>
    [HttpDelete("{id:guid}", Name = "Orders.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteOrder(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>Abgleich mit der Offerte auf Verlangen (nur Administrator).</summary>
    [HttpPost("reconcile-quotation-links", Name = "Orders.ReconcileQuotationLinks")]
    [ProducesResponseType<ReconcileQuotationLinksResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReconcileQuotationLinks(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ReconcileQuotationLinks(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Nach einem Befehl: der Auftrag im Stand nach dem Speichern, oder der Fehler des Befehls.</summary>
    private async Task<IActionResult> CurrentAfterAsync(Guid id, IResultBase command, CancellationToken cancellationToken)
    {
        if (command.IsFailed)
        {
            return Failure(command);
        }

        var current = await Sender.Send(new GetOrder(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    private async Task<IActionResult> CreatedOrderAsync(Result<Guid> created, CancellationToken cancellationToken)
    {
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetOrder(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }
}
