using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Feedback;

/// <summary>
/// Ist-Zeile je Ressource, Tabelle <c>orders.order_task_report_resources</c> (Entwurf Rückmeldung
/// 3.4, 3.6). Eigene Zeile mit eigener Versionsmarke und weichem Löschen; geladen wird sie mit ihrer
/// Rückmeldung.
/// </summary>
internal sealed class OrderTaskReportResourceConfiguration : IEntityTypeConfiguration<OrderTaskReportResource>
{
    public const string TableName = "order_task_report_resources";

    /// <summary>
    /// Zeitpunkt der Übertragung an den Lohn: Ortszeit des Altsystems ohne Zeitzone (sonst verlangt
    /// der Treiber UTC).
    /// </summary>
    public const string LocalTimestampType = "timestamp without time zone";

    // Eigene Namen: Die abgeleiteten wären länger als die 63 Zeichen von PostgreSQL und würden gekürzt.
    public const string OnePerDayIndexName = "ux_order_task_report_resources_report_resource_day";
    public const string ResourceDateIndexName = "ix_order_task_report_resources_tenant_resource_date";
    public const string AssignmentForeignKeyName = "fk_order_task_report_resources_assignment_id";

    public void Configure(EntityTypeBuilder<OrderTaskReportResource> builder)
    {
        builder.ConfigureRow<OrderTaskReportResource, OrderTaskReportResourceId>(TableName);

        builder.Property(row => row.ReportId).HasConversion(new GuidIdConverter<OrderTaskReportId>()).IsRequired();
        builder.Property(row => row.TaskId).HasConversion(new GuidIdConverter<OrderTaskId>()).IsRequired();
        builder.Property(row => row.AssignmentId).HasConversion(new GuidIdConverter<OrderTaskAssignmentId>());
        builder.Property(row => row.ResourceKind).IsRequired();
        builder.Property(row => row.ResourceId).IsRequired();
        builder.Property(row => row.FunctionId);
        builder.Property(row => row.DateFrom).IsRequired();
        builder.Property(row => row.DateTo).IsRequired();
        builder.Property(row => row.TimeFrom);
        builder.Property(row => row.TimeTo);
        builder.Property(row => row.HoursWorked).IsQuantity();
        builder.Property(row => row.Kilometres).IsQuantity();
        builder.Property(row => row.BreakHours).IsQuantity();
        builder.Property(row => row.InvoiceId);
        builder.Property(row => row.IsPayrollTransferred).IsRequired();
        builder.Property(row => row.PayrollTransferredAt).HasColumnType(LocalTimestampType);
        builder.Property(row => row.Origin).IsRequired();
        builder.Property(row => row.LegacyId);

        builder.Ignore(row => row.IsLocked);
        builder.Ignore(row => row.CountsAsReported);

        builder.HasOne<OrderTask>()
            .WithMany()
            .HasForeignKey(row => row.TaskId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Zuteilungen werden nur weich gelöscht; die Zeile behält ihren Verweis.
        builder.HasOne<OrderTaskAssignment>()
            .WithMany()
            .HasForeignKey(row => row.AssignmentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(AssignmentForeignKeyName);

        // RF-36: je Rückmeldung dieselbe Ressource (Art und Id) am selben «Datum von» nur einmal.
        builder.HasIndex(row => new { row.ReportId, row.ResourceKind, row.ResourceId, row.DateFrom })
            .IsUnique()
            .HasFilter(OrderModelBuilding.NotDeletedFilter)
            .HasDatabaseName(OnePerDayIndexName);

        builder.HasIndex(row => new { row.TenantId, row.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(row => row.ReportId);
        builder.HasIndex(row => row.TaskId);
        builder.HasIndex(row => row.InvoiceId);
        builder.HasIndex(row => row.AssignmentId);

        // Stunden je Ressource und Monat (udf_EMPL_HoursWorkedPerMonth.sql:19-25; Auswertungen 6.7).
        builder.HasIndex(row => new { row.TenantId, row.ResourceKind, row.ResourceId, row.DateFrom })
            .HasDatabaseName(ResourceDateIndexName);
    }
}
