using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Wms;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Wms;

/// <summary>
/// Anlage-Anfragen des WMS, Tabelle <c>orders.order_warehouse_requests</c> (WMS-Kern 6.4, WR-56): je
/// Mandant und Anfrage eine Zeile (eindeutiger Index, auch über gelöschte Zeilen), Fremdschlüssel auf
/// Auftrag und Etappe.
/// </summary>
internal sealed class OrderWarehouseRequestConfiguration : IEntityTypeConfiguration<OrderWarehouseRequest>
{
    public const string TableName = "order_warehouse_requests";

    public void Configure(EntityTypeBuilder<OrderWarehouseRequest> builder)
    {
        builder.ConfigureRow<OrderWarehouseRequest, OrderWarehouseRequestId>(TableName);

        builder.Property(request => request.RequestId).IsRequired();
        builder.Property(request => request.OrderId).HasConversion(new GuidIdConverter<OrderEntryId>()).IsRequired();
        builder.Property(request => request.TaskId).HasConversion(new GuidIdConverter<OrderTaskId>()).IsRequired();

        // Aufträge und Etappen werden nur weich gelöscht; die Zeile behält ihren Verweis.
        builder.HasOne<OrderEntry>()
            .WithMany()
            .HasForeignKey(request => request.OrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrderTask>()
            .WithMany()
            .HasForeignKey(request => request.TaskId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Wiederholbar über die Anfrage: auch eine (nie vorgesehene) gelöschte Zeile sperrt die Anfrage.
        builder.HasIndex(request => new { request.TenantId, request.RequestId }).IsUnique();

        // Fremdschlüssel.
        builder.HasIndex(request => request.OrderId);
        builder.HasIndex(request => request.TaskId);
    }
}
