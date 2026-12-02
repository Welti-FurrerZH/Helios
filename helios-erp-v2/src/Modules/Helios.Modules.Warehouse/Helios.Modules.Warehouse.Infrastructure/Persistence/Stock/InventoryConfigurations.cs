using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

// Tabelle warehouse.inventory_runs (Entwurf «Lager» 3.4) mit Zählungen und Inventurzeilen.
internal sealed class InventoryRunConfiguration : IEntityTypeConfiguration<InventoryRun>
{
    public const string TableName = "inventory_runs";

    public void Configure(EntityTypeBuilder<InventoryRun> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_inventory_runs_status", "status IN (1, 2, 3, 4)"));

        builder.HasKey(run => run.Id);
        builder.Property(run => run.Id).IsGuidId();
        builder.Property(run => run.Version).IsRowVersionToken();

        builder.Property(run => run.Number).IsRequired();
        builder.Property(run => run.Name).IsText(WarehouseValues.InventoryNameMaxLength);
        builder.Property(run => run.InventoryDate).IsRequired();
        builder.Property(run => run.Status).IsRequired();
        builder.Property(run => run.DepartmentId);
        builder.Property(run => run.CreatedByUserId);
        builder.Property(run => run.LegacyId);

        builder.Property(run => run.CreatedBy).HasMaxLength(WarehouseValues.AuditUserMaxLength).IsRequired();
        builder.Property(run => run.ModifiedBy).HasMaxLength(WarehouseValues.AuditUserMaxLength);
        builder.Property(run => run.DeletedBy).HasMaxLength(WarehouseValues.AuditUserMaxLength);

        builder.Ignore(run => run.DomainEvents);
        builder.Ignore(run => run.IsClosed);

        builder.HasMany(run => run.Counts)
            .WithOne()
            .HasForeignKey(count => count.RunId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(run => run.Counts).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(run => run.Lines)
            .WithOne()
            .HasForeignKey(line => line.RunId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(run => run.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        // «Inventar ID»: je Mandant eindeutig, auch über gelöschte Läufe (der Zähler vergibt keine zweimal).
        builder.HasIndex(run => new { run.TenantId, run.Number }).IsUnique();

        // Suche je Bereich (R-L46).
        builder.HasIndex(run => new { run.TenantId, run.DepartmentId });

        builder.HasIndex(run => new { run.TenantId, run.LegacyId })
            .IsUnique()
            .HasFilter(StockModelBuilding.LegacyIdFilter);
    }
}

// Tabelle warehouse.inventory_counts («Inventar Journal»).
internal sealed class InventoryCountConfiguration : IEntityTypeConfiguration<InventoryCount>
{
    public const string TableName = "inventory_counts";

    public void Configure(EntityTypeBuilder<InventoryCount> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_inventory_counts_status", "status IN (1, 2, 3)"));

        builder.HasKey(count => count.Id);
        builder.Property(count => count.Id).ValueGeneratedNever();
        builder.Property(count => count.RunId).IsGuidId();
        builder.Property(count => count.LocationId).HasConversion(new GuidIdConverter<StorageLocationId>());
        builder.Property(count => count.ItemId);
        builder.Property(count => count.SerialNumber).IsText(WarehouseValues.SerialNumberMaxLength);
        builder.Property(count => count.Quantity).IsQuantity();
        builder.Property(count => count.Status).IsRequired();
        builder.Property(count => count.LineId);
        builder.Property(count => count.CountedByUserId);
        builder.Property(count => count.CountedByName).IsText(WarehouseValues.UserNameMaxLength);
        builder.Property(count => count.CountedAt).IsRequired();
        builder.Property(count => count.Origin).IsRequired();
        builder.Property(count => count.LegacyId);
        builder.ConfigureAudit();

        builder.Ignore(count => count.DomainEvents);
        builder.Ignore(count => count.IsCompressible);

        // Eine Seriennummer zählt je Lauf einmal (R-L41); dient auch dem Laden je Lauf.
        builder.HasIndex(count => new { count.RunId, count.SerialNumber })
            .IsUnique()
            .HasFilter("serial_number <> ''");
        builder.HasIndex(count => count.RunId);

        builder.HasIndex(count => new { count.TenantId, count.LegacyId })
            .IsUnique()
            .HasFilter(StockModelBuilding.LegacyIdFilter);
    }
}

// Tabelle warehouse.inventory_lines («Inventardetail», komprimiert).
internal sealed class InventoryLineConfiguration : IEntityTypeConfiguration<InventoryLine>
{
    public const string TableName = "inventory_lines";

    public void Configure(EntityTypeBuilder<InventoryLine> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_inventory_lines_status", "status IN (2, 3)"));

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.RunId).IsGuidId();
        builder.Property(line => line.LocationId).IsGuidId();
        builder.Property(line => line.ItemId).IsRequired();
        builder.Property(line => line.CountedQuantity).IsQuantity();
        builder.Property(line => line.Status).IsRequired();
        builder.Property(line => line.MoveKind);
        builder.Property(line => line.SystemQuantity).IsQuantity();
        builder.Property(line => line.CorrectedQuantity).IsQuantity();
        builder.Property(line => line.MovementId).HasConversion(new GuidIdConverter<StockMovementId>());
        builder.Property(line => line.LegacyId);
        builder.ConfigureAudit();

        builder.Ignore(line => line.DomainEvents);
        builder.Ignore(line => line.IsBooked);

        // Eine Zeile je Ort und Artikel (R-L42).
        builder.HasIndex(line => new { line.RunId, line.LocationId, line.ItemId }).IsUnique();

        builder.HasIndex(line => new { line.TenantId, line.LegacyId })
            .IsUnique()
            .HasFilter(StockModelBuilding.LegacyIdFilter);
    }
}
