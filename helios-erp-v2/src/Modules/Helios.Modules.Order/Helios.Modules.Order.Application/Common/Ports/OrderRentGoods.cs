namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Offene Güter eines Auftrags im Mietkonto (Entwurf Mietkonto VM-5, AE R-39): Solange ein Auftrag
/// offene Mietartikel beim Kunden hat, darf sein Debitor nicht wechseln. Adapter (Paket MV):
/// <c>Integration/Order/Orders/OrderRentGoodsAdapter.cs</c> mit <c>GetOrderRentGoods(orderId)</c> des
/// Lagers.
/// </summary>
public interface IOrderRentGoods
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// <c>true</c>, wenn der Auftrag offene Güter im Mietkonto hat; <c>null</c>, wenn das Mietkonto
    /// nicht antwortet (dann gilt keine Sperre).
    /// </summary>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<bool?> HasOpenGoodsAsync(Guid orderId, CancellationToken cancellationToken);
}

/// <summary>Regel und Meldung der Debitor-Sperre (VM-5).</summary>
public static class OrderRentGoodsRules
{
    /// <summary>Der Debitor kann nicht wechseln, solange offene Güter im Mietkonto stehen.</summary>
    public const string CustomerRentGoodsOpen = "order.customer.rent_goods_open";

    /// <summary>Meldung der Regel <see cref="CustomerRentGoodsOpen"/> (Wortlaut des Entwurfs).</summary>
    public const string CustomerRentGoodsOpenMessage =
        "Der Debitor kann nicht geändert werden, solange der Auftrag offene Güter im Mietkonto hat.";
}

/// <summary>
/// Ersatz-Umsetzung, solange das Mietkonto nicht angeschlossen ist: keine Sperre.
/// </summary>
public sealed class UnavailableOrderRentGoods : IOrderRentGoods
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<bool?> HasOpenGoodsAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult<bool?>(null);
}
