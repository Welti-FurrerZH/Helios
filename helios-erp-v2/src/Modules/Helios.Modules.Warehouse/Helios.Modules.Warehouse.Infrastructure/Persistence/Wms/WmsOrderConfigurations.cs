using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Tabelle warehouse.wms_orders (Entwurf «WMS-Kern» 3.9): WMS-Teil eines Helios-Auftrags (Wurzel). Etappen und Zeilen
// hängen am Aggregat und werden ausdrücklich geladen (je Etappe gefiltert, IWmsOrderRepository.GetByTaskAsync).
internal sealed class WmsOrderConfiguration : IEntityTypeConfiguration<WmsOrder>
{
    public const string TableName = "wms_orders";

    public void Configure(EntityTypeBuilder<WmsOrder> builder)
    {
        builder.ConfigureWmsRow<WmsOrder, WmsOrderId>(TableName);

        builder.Property(order => order.OrderId).IsRequired();
        builder.Property(order => order.ClientId).IsWmsReference();
        builder.Property(order => order.ClientBranchId).IsOptionalWmsReference();
        builder.Property(order => order.Source).IsRequired();
        builder.Property(order => order.Revision).IsRequired();

        builder.HasMany(order => order.Tasks)
            .WithOne()
            .HasForeignKey(task => task.WmsOrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(order => order.Tasks).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(order => order.Lines)
            .WithOne()
            .HasForeignKey(line => line.WmsOrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(order => order.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Ein WMS-Teil je Helios-Auftrag (auch über gelöschte, wie die Übernahme es braucht).
        builder.HasIndex(order => new { order.TenantId, order.OrderId }).IsUnique();

        // Aufträge eines Lagerkunden.
        builder.HasIndex(order => new { order.TenantId, order.ClientId });

        // Vorgangsschlüssel der Anlage (WR-56).
        builder.HasIndex(order => new { order.TenantId, order.RequestId })
            .IsUnique()
            .HasFilter("request_id IS NOT NULL");

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_tasks (3.9): Sperre und Nachmeldung je Helios-Etappe.
internal sealed class WmsTaskConfiguration : IEntityTypeConfiguration<WmsTask>
{
    public const string TableName = "wms_tasks";

    public void Configure(EntityTypeBuilder<WmsTask> builder)
    {
        builder.ConfigureWmsGuidRow(TableName);

        builder.Property(task => task.WmsOrderId).IsWmsReference();
        builder.Property(task => task.OrderId).IsRequired();
        builder.Property(task => task.TaskId).IsRequired();
        builder.Property(task => task.TaskStatusSync).IsRequired();
        builder.Property(task => task.SyncNote).IsWmsText(WmsValues.SyncNoteMaxLength);

        builder.HasIndex(task => new { task.TenantId, task.TaskId }).IsUnique();

        // Etappen, die ein Benutzer gesperrt hat (Geräteliste WR-52).
        builder.HasIndex(task => task.LockedByUserId).HasFilter("locked_by_user_id IS NOT NULL");

        // Offene Nachmeldungen (Abgleich WR-61).
        builder.HasIndex(task => task.TaskStatusSync).HasFilter("task_status_sync = 1");

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_order_lines (3.9): Kundenartikel-Zeilen.
internal sealed class WmsOrderLineConfiguration : IEntityTypeConfiguration<WmsOrderLine>
{
    public const string TableName = "wms_order_lines";

    public void Configure(EntityTypeBuilder<WmsOrderLine> builder)
    {
        builder.ConfigureWmsRow<WmsOrderLine, WmsOrderLineId>(TableName);

        builder.Property(line => line.WmsOrderId).IsWmsReference();
        builder.Property(line => line.OrderId).IsRequired();
        builder.Property(line => line.TaskId).IsRequired();
        builder.Property(line => line.Sequence).IsRequired();
        builder.Property(line => line.ItemId).IsWmsReference();
        builder.Property(line => line.Quantity).IsWmsQuantity();
        builder.Property(line => line.DeliveredQuantity).IsWmsQuantity();
        builder.Property(line => line.UnitPrice).IsWmsMoney();
        builder.Property(line => line.Duration).IsWmsQuantity();
        builder.Property(line => line.LineTypeNumber).IsRequired();
        builder.Property(line => line.Room).IsWmsText(WmsValues.RoomMaxLength);
        builder.Property(line => line.ProcessingState).IsRequired();
        builder.Property(line => line.IsAdditional).IsRequired();
        builder.Ignore(line => line.Direction);
        builder.Ignore(line => line.OpenQuantity);

        // Zeilen einer Etappe in ihrer Folge.
        builder.HasIndex(line => new { line.TaskId, line.Sequence });

        // Reservierte Menge je Kundenartikel (WR-62).
        builder.HasIndex(line => new { line.TenantId, line.ItemId, line.ProcessingState });

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_line_types (3.9): Auftragsarten des WMS (Liste 1087).
internal sealed class WmsLineTypeConfiguration : IEntityTypeConfiguration<WmsLineType>
{
    public const string TableName = "wms_line_types";

    public void Configure(EntityTypeBuilder<WmsLineType> builder)
    {
        builder.ConfigureWmsGuidRow(TableName);

        builder.Property(type => type.Number).IsRequired();
        builder.Property(type => type.Letter).IsWmsText(WmsValues.LetterMaxLength);
        builder.Property(type => type.Name).IsWmsText(WmsValues.GroupNameMaxLength);
        builder.Property(type => type.TranslationsJson).HasColumnName("translations").IsJson();
        builder.Property(type => type.CausesIssue).IsRequired();
        builder.Property(type => type.CausesReceipt).IsRequired();

        builder.HasIndex(type => new { type.TenantId, type.Number })
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);
    }
}

// Tabelle warehouse.wms_task_documents (3.9): Ersatz-Ablage der Lieferscheine und Anhänge.
internal sealed class WmsTaskDocumentConfiguration : IEntityTypeConfiguration<WmsTaskDocument>
{
    public const string TableName = "wms_task_documents";

    public void Configure(EntityTypeBuilder<WmsTaskDocument> builder)
    {
        builder.ConfigureWmsGuidRow(TableName);

        builder.Property(document => document.OrderId).IsRequired();
        builder.Property(document => document.TaskId).IsRequired();
        builder.Property(document => document.Kind).IsRequired();
        builder.Property(document => document.FileId).IsWmsReference();
        builder.Property(document => document.FileName).IsWmsText(WmsValues.NameMaxLength);

        builder.HasIndex(document => new { document.TenantId, document.OrderId });
    }
}
