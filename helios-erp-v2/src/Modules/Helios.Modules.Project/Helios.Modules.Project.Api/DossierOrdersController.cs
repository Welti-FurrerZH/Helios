using Helios.Modules.Project.Application.DossierOrders;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Helios.Modules.Project.Api;

/// <summary>«Hinzufügen»: die Auftrags-Checkliste des neuen Auftrags.</summary>
/// <param name="ChecklistId">Auftrags-Checkliste (Pflicht): ohne «Projekt», Sparte des Dossiers.</param>
public sealed record AddOrderToDossierRequest(Guid ChecklistId);

/// <summary>«Kopieren» (Dialog «Auftrag kopieren»).</summary>
/// <param name="ChecklistId">Auftrags-Checkliste der Kopie (Pflicht).</param>
/// <param name="AsSubOrder">«Unterauftrag»: die Kopie wird ein Unterauftrag der Quelle.</param>
public sealed record CopyOrderInDossierRequest(Guid ChecklistId, bool AsSubOrder);

/// <summary>«Transfer» (Dialog «Auftrag transferieren»).</summary>
/// <param name="OrderIds">Die gewählten Aufträge; ihre Unteraufträge gehen mit.</param>
/// <param name="TargetDossierId">Das Zieldossier.</param>
public sealed record TransferDossierOrdersRequest(IReadOnlyList<Guid> OrderIds, Guid TargetDossierId);

/// <summary>«Checkliste nachtragen» bzw. Verknüpfung umhängen.</summary>
/// <param name="ChecklistId">Auftrags-Checkliste; leer = eine bestehende behalten bzw. keine.</param>
public sealed record EnsureDossierOrderLinkRequest(Guid? ChecklistId);

/// <summary>Antwort von «Hinzufügen» und «Kopieren».</summary>
/// <param name="OrderId">Id des neuen Auftrags.</param>
public sealed record DossierOrderCreatedResponse(Guid OrderId);

/// <summary>Antwort von «Checkliste nachtragen».</summary>
/// <param name="DossierOrderId">Id der Verknüpfung, für die Auftrags-Checkliste (<c>GET {id}/steps?dossierOrderId=</c>).</param>
public sealed record DossierOrderLinkResponse(Guid DossierOrderId);

/// <summary>
/// Aufträge im Dossier (Entwurf 8.3, Paket 3; Vertrag 2.3). Ohne angeschlossenes Modul Aufträge
/// ist die Liste leer und jeder Befehl scheitert mit 422 und dem Regelnamen
/// <c>integration.dossier_order_gateway.unavailable</c>; die Oberfläche blendet die Leiste dann aus
/// (<c>GET capabilities</c>, Feld <c>orders</c>). Nach jedem Befehl lädt die Oberfläche die Liste neu.
/// </summary>
[Route("api/v1/project/dossiers")]
public sealed class DossierOrdersController(ISender sender) : ApiController(sender)
{
    public const string ListRoute = "DossierOrders.List";

    /// <summary>Die Aufträge des Dossiers als Baum, mit Checkliste und Kundenname.</summary>
    [HttpGet("{id:guid}/orders", Name = ListRoute)]
    [ProducesResponseType<IReadOnlyList<DossierOrderRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListDossierOrders(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt im Dossier einen Auftrag an (aus der Offerte des Dossiers, wenn es eine führt).</summary>
    [HttpPost("{id:guid}/orders")]
    [ProducesResponseType<DossierOrderCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Add(Guid id, [FromBody] AddOrderToDossierRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new AddOrderToDossier(id, body.ChecklistId), cancellationToken);
        return result.IsSuccess
            ? CreatedAtRoute(ListRoute, new { id }, new DossierOrderCreatedResponse(result.Value))
            : Failure(result);
    }

    /// <summary>Kopiert einen Auftrag des Dossiers in dasselbe Dossier.</summary>
    [HttpPost("{id:guid}/orders/{orderId:guid}/copy")]
    [ProducesResponseType<DossierOrderCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Copy(
        Guid id,
        Guid orderId,
        [FromBody] CopyOrderInDossierRequest body,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CopyOrderInDossier(id, orderId, body.ChecklistId, body.AsSubOrder), cancellationToken);
        return result.IsSuccess
            ? CreatedAtRoute(ListRoute, new { id }, new DossierOrderCreatedResponse(result.Value))
            : Failure(result);
    }

    /// <summary>Löscht einen Auftrag des Dossiers samt Verknüpfung und Schritten.</summary>
    /// <param name="id">Das Dossier.</param>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="orderVersion">Versionsmarke des Auftrags aus der Auftragsliste.</param>
    /// <param name="cancellationToken">Abbruch der Anfrage.</param>
    [HttpDelete("{id:guid}/orders/{orderId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(
        Guid id,
        Guid orderId,
        [FromQuery, BindRequired] uint orderVersion,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new RemoveOrderFromDossier(id, orderId, orderVersion), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Legt die Verknüpfung eines Auftrags an, hängt sie hierher um oder setzt seine Checkliste.</summary>
    [HttpPut("{id:guid}/orders/{orderId:guid}/checklist")]
    [ProducesResponseType<DossierOrderLinkResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> EnsureLink(
        Guid id,
        Guid orderId,
        [FromBody] EnsureDossierOrderLinkRequest body,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new EnsureDossierOrderLink(id, orderId, body.ChecklistId), cancellationToken);
        return result.IsSuccess ? Ok(new DossierOrderLinkResponse(result.Value)) : Failure(result);
    }

    /// <summary>Verschiebt Aufträge samt Unteraufträgen in ein anderes Dossier.</summary>
    [HttpPost("{id:guid}/orders/transfer")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Transfer(
        Guid id,
        [FromBody] TransferDossierOrdersRequest body,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new TransferDossierOrders(id, body.OrderIds ?? Array.Empty<Guid>(), body.TargetDossierId), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
