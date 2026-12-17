using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Orders.Portal;

// Nachführen der Portaldaten bei Kopfänderungen in der Maske «Auftrag» (Nachzug W6b, Paket WAK). Im Original las das
// Portal tblOrder der WMS-Datenbank, die XS:Lager beim Speichern des Auftrags selbst schrieb
// (usp_WEBAPI_ORDE_GetOrder.sql:216-237); in Helios führt das Portal eine Kopie (wms_order_portal_data), die der Auftrag
// über seinen Port IOrderWmsHeadSync meldet. Ohne Route, nur über ISender (Adapter im Host); deshalb nur eine Anmeldung
// (Vertrag M-9): die Rechte am Auftrag hat der Auftrag schon geprüft.

/// <summary>Kopf eines Auftrags, so weit ihn die Portaldaten führen (Werte wie im Auftrag gespeichert).</summary>
/// <param name="Title">Titel.</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="CustomerReference">Referenz des Kunden.</param>
/// <param name="ContactPerson">Kontaktperson 1.</param>
/// <param name="ContactPhone">Telefon 1.</param>
/// <param name="ContactMobile">Mobile.</param>
/// <param name="ContactEmail">E-Mail.</param>
/// <param name="CostCenter">Interne Kostenstelle (alt <c>strContactFax</c>).</param>
public sealed record WmsPortalOrderHead(
    string Title,
    DateOnly OrderDate,
    string CustomerReference,
    string ContactPerson,
    string ContactPhone,
    string ContactMobile,
    string ContactEmail,
    string CostCenter);

/// <summary>
/// Führt die Portaldaten eines Auftrags nach seinem Kopf nach; ohne Portaldaten (kein Lagerauftrag) geschieht nichts.
/// Ausführung, Beschreibung, Adressen, Bemerkungen und Status der Portaldaten bleiben. Mit <c>Previous</c> (Kopf
/// vor dem Speichern) bleibt ein unverändertes Feld, das die Portaldaten länger führen als der Auftrag
/// (<see cref="WmsOrderPortalData.ApplyOrderHead"/>).
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="Head">Kopf nach dem Speichern.</param>
/// <param name="Previous">Kopf vor dem Speichern; <c>null</c> = jedes Feld übernehmen.</param>
public sealed record SyncWmsPortalOrderHead(Guid OrderId, WmsPortalOrderHead Head, WmsPortalOrderHead? Previous = null) : ICommand;

public sealed class SyncWmsPortalOrderHeadValidator : AbstractValidator<SyncWmsPortalOrderHead>
{
    public SyncWmsPortalOrderHeadValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Head).NotNull();
        RuleFor(command => command.Head.OrderDate).NotEqual(default(DateOnly)).When(command => command.Head is not null);
    }
}

public sealed class SyncWmsPortalOrderHeadHandler(IWmsOrderPortalDataStore store, ICurrentUser currentUser)
    : ICommandHandler<SyncWmsPortalOrderHead>
{
    public async Task<Result> Handle(SyncWmsPortalOrderHead request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var signedIn = WarehousePermissions.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Eine Zeile über den eindeutigen Index (tenant_id, order_id); verfolgt, gespeichert wird im Befehl.
        var data = await store.GetByOrderAsync(request.OrderId, cancellationToken).ConfigureAwait(false);
        data?.ApplyOrderHead(request.Head, request.Previous);
        return Result.Ok();
    }
}
