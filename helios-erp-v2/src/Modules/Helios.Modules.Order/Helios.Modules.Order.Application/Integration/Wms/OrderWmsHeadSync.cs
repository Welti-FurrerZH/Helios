using FluentResults;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Integration.Wms;

/// <summary>
/// Kopf eines Auftrags nach dem Speichern in der Maske «Auftrag» (Befehl <c>UpdateOrder</c>), so weit ihn das Portal des WMS
/// in seinen Portaldaten führt: Titel, Datum, Referenz, Kontakt und Kostenstelle (alt <c>tblOrder</c> der WMS-Datenbank,
/// die XS:Lager beim Speichern selbst schrieb und <c>usp_WEBAPI_ORDE_GetOrder.sql:216-237</c> las).
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="Title">Titel.</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="CustomerReference">Referenz des Kunden.</param>
/// <param name="ContactPerson">Kontaktperson 1 (<c>Contact1</c>).</param>
/// <param name="ContactPhone">Telefon 1 (<c>Phone1</c>).</param>
/// <param name="ContactMobile">Mobile.</param>
/// <param name="ContactEmail">E-Mail.</param>
/// <param name="CostCenter">Interne Kostenstelle (alt <c>strContactFax</c>).</param>
public sealed record OrderWmsHeadChange(
    Guid OrderId,
    string Title,
    DateOnly OrderDate,
    string CustomerReference,
    string ContactPerson,
    string ContactPhone,
    string ContactMobile,
    string ContactEmail,
    string CostCenter)
{
    /// <summary>Die Angaben des gespeicherten Auftrags.</summary>
    public static OrderWmsHeadChange Of(OrderEntry order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new OrderWmsHeadChange(
            order.Id.Value,
            order.Title,
            order.OrderDate,
            order.CustomerReference,
            order.Contact1,
            order.Phone1,
            order.Mobile,
            order.Email,
            order.InternalCostCenter);
    }
}

/// <summary>
/// Port des Auftrags zum WMS (Nachzug W6b, Paket WAK): meldet einen geänderten Auftragskopf, damit die Portaldaten des
/// Lagerauftrags nachgeführt werden. Gerufen am Ende von <c>UpdateOrderHandler</c>, nur wenn sich eines der Felder von
/// <see cref="OrderWmsHeadChange"/> geändert hat; ein Fehler bricht das Speichern ab (keine stillen Abweichungen).
/// Adapter im Host: <c>Integration/Warehouse/Wms/Orders/OrderWmsHeadSyncAdapter.cs</c>.
/// </summary>
public interface IOrderWmsHeadSync
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Führt die Portaldaten des Auftrags nach; ohne Portaldaten (kein Lagerauftrag) geschieht nichts. Mit dem Kopf vor dem
    /// Speichern (<paramref name="before"/>) übernimmt das WMS nur, was in der Maske geändert wurde: ein längerer Wert des
    /// Portals (Kostenstelle bis 200 Zeichen, im Auftrag 50) bleibt, solange das Feld unverändert ist.
    /// </summary>
    Task<Result> HeadChangedAsync(OrderWmsHeadChange before, OrderWmsHeadChange after, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung ohne WMS: nichts nachzuführen.</summary>
public sealed class UnavailableOrderWmsHeadSync : IOrderWmsHeadSync
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result> HeadChangedAsync(OrderWmsHeadChange before, OrderWmsHeadChange after, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());
}
