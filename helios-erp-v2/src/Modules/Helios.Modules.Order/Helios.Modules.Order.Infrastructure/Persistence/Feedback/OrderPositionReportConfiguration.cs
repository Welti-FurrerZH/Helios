using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Feedback;

/// <summary>Amortisationszeile, Tabelle <c>orders.order_position_reports</c> (Entwurf Rückmeldung 3.5, 3.6).</summary>
internal sealed class OrderPositionReportConfiguration : IEntityTypeConfiguration<OrderPositionReport>
{
    public const string TableName = "order_position_reports";

    /// <summary>Je Position höchstens eine nicht gelöschte Amortisationszeile; Zusatzpositionen (ohne Position) beliebig viele.</summary>
    public const string OnePerPositionFilter = "is_deleted = false AND position_id IS NOT NULL";

    public void Configure(EntityTypeBuilder<OrderPositionReport> builder)
    {
        builder.ConfigureRow<OrderPositionReport, OrderPositionReportId>(TableName);

        builder.Property(report => report.OrderId).HasConversion(new GuidIdConverter<OrderEntryId>()).IsRequired();
        builder.Property(report => report.TaskId).HasConversion(new GuidIdConverter<OrderTaskId>()).IsRequired();
        builder.Property(report => report.PositionId).HasConversion(new GuidIdConverter<OrderPositionId>());
        builder.Property(report => report.ItemId).IsRequired();
        builder.Property(report => report.ItemNumber).IsText(OrderPositionReport.ItemNumberMaxLength);
        builder.Property(report => report.ItemName).IsText(OrderPositionReport.ItemNameMaxLength);
        builder.Property(report => report.GroupTypeNumber).IsRequired();
        builder.Property(report => report.AmortizedQuantity).IsQuantity();
        builder.Property(report => report.UnitPrice).IsMoney();
        builder.Property(report => report.Amount).IsMoney();
        builder.Property(report => report.LegacyId);

        builder.Ignore(report => report.IsAdditional);

        builder.HasOne<OrderEntry>()
            .WithMany()
            .HasForeignKey(report => report.OrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderTask>()
            .WithMany()
            .HasForeignKey(report => report.TaskId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Positionen werden nur weich gelöscht; die Zeile behält ihren Verweis.
        builder.HasOne<OrderPosition>()
            .WithMany()
            .HasForeignKey(report => report.PositionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(report => new { report.TenantId, report.PositionId })
            .IsUnique()
            .HasFilter(OnePerPositionFilter);

        builder.HasIndex(report => new { report.TenantId, report.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(report => report.TaskId);
        builder.HasIndex(report => report.OrderId);

        // Fremdschlüssel auf die Position: Der eindeutige Index oben beginnt mit dem Mandanten.
        builder.HasIndex(report => report.PositionId);
    }
}
