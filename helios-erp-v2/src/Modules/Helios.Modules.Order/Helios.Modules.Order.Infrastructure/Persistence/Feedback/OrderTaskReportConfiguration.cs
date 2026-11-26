using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Feedback;

/// <summary>Rückmeldung einer Etappe, Tabelle <c>orders.order_task_reports</c> (Entwurf Rückmeldung 3.3, 3.6).</summary>
internal sealed class OrderTaskReportConfiguration : IEntityTypeConfiguration<OrderTaskReport>
{
    public const string TableName = "order_task_reports";

    public void Configure(EntityTypeBuilder<OrderTaskReport> builder)
    {
        builder.ConfigureRow<OrderTaskReport, OrderTaskReportId>(TableName);

        builder.Property(report => report.TaskId).HasConversion(new GuidIdConverter<OrderTaskId>()).IsRequired();
        builder.Property(report => report.OrderId).HasConversion(new GuidIdConverter<OrderEntryId>()).IsRequired();
        builder.Property(report => report.Status).IsRequired();
        builder.Property(report => report.IsAutomatic).IsRequired();
        builder.Property(report => report.Description).IsText(OrderTaskReport.DescriptionMaxLength);
        builder.Property(report => report.DateFrom).IsRequired();
        builder.Property(report => report.DateTo);
        builder.Property(report => report.TimeFrom);
        builder.Property(report => report.TimeTo);
        builder.Property(report => report.Revision).IsRequired();
        builder.Property(report => report.LegacyId);

        builder.Ignore(report => report.IsLocked);
        builder.Ignore(report => report.HasReportedRows);

        builder.HasOne<OrderTask>()
            .WithMany()
            .HasForeignKey(report => report.TaskId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderEntry>()
            .WithMany()
            .HasForeignKey(report => report.OrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Ist-Zeilen gehören zum Aggregat und werden immer mitgeladen (nur nicht gelöschte: Filter
        // des Modells). Eine aus der Liste entfernte Zeile wird beim Speichern weich gelöscht
        // (AuditingInterceptor).
        builder.HasMany(report => report.Resources)
            .WithOne()
            .HasForeignKey(row => row.ReportId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(report => report.Resources)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Je Etappe höchstens eine nicht gelöschte Rückmeldung.
        builder.HasIndex(report => new { report.TenantId, report.TaskId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.NotDeletedFilter);

        builder.HasIndex(report => new { report.TenantId, report.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(report => report.OrderId);

        // Fremdschlüssel auf die Etappe: Der eindeutige Index oben beginnt mit dem Mandanten und gilt
        // nur für nicht gelöschte Zeilen.
        builder.HasIndex(report => report.TaskId);
    }
}
