using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Tabelle warehouse.wms_stock_history_runs (Entwurf «WMS-Kern» 3.11): ein Lauf je Lagerkunde und Tag.
internal sealed class WmsStockHistoryRunConfiguration : IEntityTypeConfiguration<WmsStockHistoryRun>
{
    public const string TableName = "wms_stock_history_runs";

    public void Configure(EntityTypeBuilder<WmsStockHistoryRun> builder)
    {
        builder.ConfigureWmsRow<WmsStockHistoryRun, WmsStockHistoryRunId>(TableName);

        builder.Property(run => run.ClientId).IsWmsReference();
        builder.Property(run => run.RunDate).IsRequired();
        builder.Property(run => run.Pallets).IsWmsMoney();
        builder.Property(run => run.TotalQuantity).IsWmsMoney();
        builder.Property(run => run.Revision).IsRequired();

        // Die Detailzeilen gehören zum Lauf und werden mit ihm ersetzt (hart gelöscht).
        builder.HasMany(run => run.Lines)
            .WithOne()
            .HasForeignKey(line => line.RunId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(run => run.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Eindeutig je Lagerkunde und Tag (auch über gelöschte: der Nachtlauf ersetzt).
        builder.HasIndex(run => new { run.TenantId, run.ClientId, run.RunDate }).IsUnique();

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_stock_history_lines (3.11): Detailzeilen (Momentaufnahmen).
internal sealed class WmsStockHistoryLineConfiguration : IEntityTypeConfiguration<WmsStockHistoryLine>
{
    public const string TableName = "wms_stock_history_lines";

    public void Configure(EntityTypeBuilder<WmsStockHistoryLine> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.RunId).IsWmsReference();
        builder.Property(line => line.ItemId).IsRequired();
        builder.Property(line => line.LocationId).IsOptionalWmsReference();
        builder.Property(line => line.LocationCode).IsWmsText(WmsValues.ShortTextMaxLength);
        builder.Property(line => line.ItemNumber).IsWmsText(WmsValues.ItemNumberMaxLength);
        builder.Property(line => line.ItemName).IsWmsText(WmsValues.ItemNameMaxLength);
        builder.Property(line => line.Quantity).IsWmsQuantity();
        builder.ConfigureAppendAudit();
        builder.Ignore(line => line.DomainEvents);
    }
}

// Tabelle warehouse.wms_user_settings (3.12): Auftragsgruppe (Standort) je Benutzer.
internal sealed class WmsUserSettingConfiguration : IEntityTypeConfiguration<WmsUserSetting>
{
    public const string TableName = "wms_user_settings";

    public void Configure(EntityTypeBuilder<WmsUserSetting> builder)
    {
        builder.ConfigureWmsGuidRow(TableName);

        builder.Property(setting => setting.UserId).IsRequired();
        builder.Property(setting => setting.OrderGroup).IsWmsText(WmsValues.OrderGroupMaxLength);

        builder.HasIndex(setting => new { setting.TenantId, setting.UserId })
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);
    }
}

// Tabelle warehouse.wms_legacy_keys (3.12, E-4): Altschlüssel des WMS → Helios-Id.
internal sealed class WmsLegacyKeyConfiguration : IEntityTypeConfiguration<WmsLegacyKey>
{
    public const string TableName = "wms_legacy_keys";

    public void Configure(EntityTypeBuilder<WmsLegacyKey> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(key => new { key.TenantId, key.Entity, key.LegacyId });
        builder.Property(key => key.TenantId).ValueGeneratedNever();
        builder.Property(key => key.Entity).IsWmsText(WmsValues.LegacyEntityMaxLength);
        builder.Property(key => key.LegacyId).ValueGeneratedNever();
        builder.Property(key => key.TargetId).IsRequired();
    }
}
