using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Warehouse;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Warehouse;

/// <summary>
/// Vom Lager nachgemeldete Bewegung, Tabelle <c>orders.order_warehouse_deliveries</c> (Entwurf Lager 6.4,
/// VL-2): je Mandant und Bewegung eine Zeile (eindeutiger Index), Fremdschlüssel auf die Position.
/// </summary>
internal sealed class OrderWarehouseDeliveryConfiguration : IEntityTypeConfiguration<OrderWarehouseDelivery>
{
    public const string TableName = "order_warehouse_deliveries";

    public void Configure(EntityTypeBuilder<OrderWarehouseDelivery> builder)
    {
        builder.ConfigureRow<OrderWarehouseDelivery, OrderWarehouseDeliveryId>(TableName);

        builder.Property(delivery => delivery.MovementId).IsRequired();
        builder.Property(delivery => delivery.PositionId).HasConversion(new GuidIdConverter<OrderPositionId>()).IsRequired();
        builder.Property(delivery => delivery.Quantity)
            .HasPrecision(OrderWarehouseDelivery.QuantityPrecision, OrderWarehouseDelivery.QuantityScale)
            .IsRequired();
        builder.Property(delivery => delivery.RecordedAt).IsRequired();

        // Positionen werden nur weich gelöscht; die Zeile behält ihren Verweis.
        builder.HasOne<OrderPosition>()
            .WithMany()
            .HasForeignKey(delivery => delivery.PositionId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Wiederholbar über die Bewegung: auch eine (nie vorgesehene) gelöschte Zeile sperrt die Bewegung.
        builder.HasIndex(delivery => new { delivery.TenantId, delivery.MovementId }).IsUnique();

        // Fremdschlüssel auf die Position.
        builder.HasIndex(delivery => delivery.PositionId);
    }
}
