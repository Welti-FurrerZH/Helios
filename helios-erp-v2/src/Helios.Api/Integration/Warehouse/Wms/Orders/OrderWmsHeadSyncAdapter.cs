using FluentResults;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Shared.Domain.Exceptions;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Wms.Orders;

/// <summary>
/// Port <see cref="IOrderWmsHeadSync"/> des Auftrags über den Befehl <see cref="SyncWmsPortalOrderHead"/> des WMS (Nachzug
/// W6b, Paket WAK): ein geänderter Auftragskopf führt die Portaldaten des Lagerauftrags nach. Nur <c>sender.Send</c>, keine
/// Fachregel.
/// </summary>
/// <remarks>
/// Die Befehlsklammer des Befehls speichert alle Kontexte in der Folge der Registrierung, das Lager vor dem Auftrag
/// (<c>Program.cs</c>, Register A-124). Ein Versionskonflikt an den Portaldaten (<see cref="WmsOrderPortalData"/>) fällt
/// vor dem Speichern des Auftrags und wird zum <c>ConflictError</c> wie bei <see cref="WmsOrderGatewayAdapter"/>; der
/// Auftrag bleibt ungespeichert. Jeder andere Konflikt, vor allem der am Auftrag selbst (gleichzeitige Änderung zwischen
/// Lesen und Speichern), geht unverändert weiter: der Benutzer erfährt, dass der Auftrag geändert wurde (HTTP 409 des
/// Auftrags), nicht dass das Portal scheiterte. Die Portaldaten sind dann schon mit dem neuen Kopf gespeichert (die
/// Kontexte teilen keine Transaktion); <see cref="WmsOrderPortalData.ApplyOrderHead"/> gleicht eine solche Abweichung bei
/// der nächsten Kopfänderung aus, ausser ein längerer Wert der Portaldaten beginnt mit dem Wert des Auftrags.
/// </remarks>
internal sealed class OrderWmsHeadSyncAdapter(ISender sender) : IOrderWmsHeadSync
{
    public bool IsAvailable => true;

    public async Task<Result> HeadChangedAsync(OrderWmsHeadChange before, OrderWmsHeadChange after, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        try
        {
            return await sender.Send(Command(before, after), cancellationToken);
        }
        catch (ConcurrencyConflictException exception) when (exception.EntityType == nameof(WmsOrderPortalData))
        {
            return Result.Fail(WmsOrderGatewayAdapter.ConflictOf(nameof(SyncWmsPortalOrderHead), exception));
        }
    }

    /// <summary>Der Befehl des WMS zum Kopf des Auftrags (Feld für Feld), mit dem Kopf vor dem Speichern.</summary>
    internal static SyncWmsPortalOrderHead Command(OrderWmsHeadChange before, OrderWmsHeadChange after) =>
        new(after.OrderId, Head(after), Head(before));

    private static WmsPortalOrderHead Head(OrderWmsHeadChange change) =>
        new(
            change.Title,
            change.OrderDate,
            change.CustomerReference,
            change.ContactPerson,
            change.ContactPhone,
            change.ContactMobile,
            change.ContactEmail,
            change.CostCenter);
}
