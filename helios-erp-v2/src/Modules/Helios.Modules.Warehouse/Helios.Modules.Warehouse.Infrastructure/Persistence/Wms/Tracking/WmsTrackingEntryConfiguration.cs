using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;

// Tabelle warehouse.wms_tracking_entries (Entwurf «WMS-Tracking» 3.3, 3.5): nur anhängen, kein weiches Löschen
// (zurückgenommene Einträge bleiben mit is_cancelled sichtbar). Indexnamen ausdrücklich, weil die abgeleiteten Namen
// über 63 Zeichen lägen. Fremdschlüssel auf serial_numbers und wms_clients von Teil 1 stehen nicht im Modell: Die Spalten
// sind Guid, die Schlüssel dort SerialNumberId bzw. WmsClientId (EF verlangt gleiche Typen); die Migration legt sie
// von Hand an (Bericht TRK).
internal sealed class WmsTrackingEntryConfiguration : IEntityTypeConfiguration<WmsTrackingEntry>
{
    public const string TableName = "wms_tracking_entries";

    public const string LegacyIndex = "ix_wms_tracking_entries_tenant_legacy";
    public const string SerialStageIndex = "ix_wms_tracking_entries_task_stage_serial";
    public const string QuantityStageIndex = "ix_wms_tracking_entries_task_stage_item";
    public const string TaskIndex = "ix_wms_tracking_entries_task_direction_stage";
    public const string SerialIndex = "ix_wms_tracking_entries_serial_recorded_at";
    public const string ClientIndex = "ix_wms_tracking_entries_client_recorded_at";
    public const string OrderIndex = "ix_wms_tracking_entries_order";
    public const string OperationIndex = "ix_wms_tracking_entries_operation";

    public void Configure(EntityTypeBuilder<WmsTrackingEntry> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_wms_tracking_entries_stage", "stage BETWEEN 20 AND 39");
            table.HasCheckConstraint("ck_wms_tracking_entries_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_wms_tracking_entries_direction", "direction IN (1, 2)");
            table.HasCheckConstraint(
                "ck_wms_tracking_entries_direction_stage",
                "(direction = 1 AND stage BETWEEN 20 AND 29) OR (direction = 2 AND stage BETWEEN 30 AND 39)");
            table.HasCheckConstraint("ck_wms_tracking_entries_source", "source IN (1, 2, 3)");
        });

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).IsGuidId();

        builder.Property(entry => entry.OrderId).IsRequired();
        builder.Property(entry => entry.TaskId).IsRequired();
        builder.Property(entry => entry.PositionId);
        builder.Property(entry => entry.ClientId).IsRequired();
        builder.Property(entry => entry.ItemId).IsRequired();
        builder.Property(entry => entry.SerialNumberId);
        builder.Property(entry => entry.Direction).IsRequired();
        builder.Property(entry => entry.Stage).IsRequired();
        builder.Property(entry => entry.Quantity)
            .HasPrecision(WmsTrackingLimits.QuantityPrecision, WmsTrackingLimits.QuantityScale)
            .IsRequired();
        builder.Property(entry => entry.Source).IsRequired();
        builder.Property(entry => entry.OperationId);
        builder.Property(entry => entry.RecordedAt).IsRequired();
        builder.Property(entry => entry.RecordedByUserId);
        builder.Property(entry => entry.RecordedByName).HasMaxLength(WmsTrackingLimits.RecordedByNameMaxLength).IsRequired();
        builder.Property(entry => entry.IsCancelled).IsRequired().HasDefaultValue(false);
        builder.Property(entry => entry.CancelledAt);
        builder.Property(entry => entry.CancelledByUserId);
        builder.Property(entry => entry.LegacyId);
        builder.ConfigureAudit();

        builder.Ignore(entry => entry.DomainEvents);

        // Wiederholbare Übernahme (Altschlüssel intItemSerialTrackingJournalID).
        builder.HasIndex(entry => new { entry.TenantId, entry.LegacyId }, LegacyIndex)
            .IsUnique()
            .HasFilter(StockModelBuilding.LegacyIdFilter);

        // WR-T62: je Etappe und Stufe ein Eintrag je Seriennummer bzw. je Mengenartikel (zurückgenommene zählen nicht).
        builder.HasIndex(entry => new { entry.TenantId, entry.TaskId, entry.Stage, entry.ItemId, entry.SerialNumberId }, SerialStageIndex)
            .IsUnique()
            .HasFilter("serial_number_id IS NOT NULL AND NOT is_cancelled");
        builder.HasIndex(entry => new { entry.TenantId, entry.TaskId, entry.Stage, entry.ItemId }, QuantityStageIndex)
            .IsUnique()
            .HasFilter("serial_number_id IS NULL AND NOT is_cancelled");

        // Aktuelle Stufe und Blatt der Etappe; Menge und Zustand im Index für die Zusammenfassung (IWmsTrackingReader).
        builder.HasIndex(entry => new { entry.TenantId, entry.TaskId, entry.Direction, entry.Stage }, TaskIndex)
            .IncludeProperties(entry => new { entry.Quantity, entry.IsCancelled });

        // Verlauf und letzte Stufe einer Seriennummer (WR-T74).
        builder.HasIndex(entry => new { entry.TenantId, entry.SerialNumberId, entry.RecordedAt }, SerialIndex);

        // Liste «Tracking» und Portal.
        builder.HasIndex(entry => new { entry.TenantId, entry.ClientId, entry.RecordedAt }, ClientIndex);

        // Baustein in der Maske «Auftrag».
        builder.HasIndex(entry => new { entry.TenantId, entry.OrderId }, OrderIndex);

        // Wiederholung einer Erfassung erkennen (WR-T67).
        builder.HasIndex(entry => new { entry.TenantId, entry.OperationId }, OperationIndex)
            .HasFilter("operation_id IS NOT NULL");
    }
}
