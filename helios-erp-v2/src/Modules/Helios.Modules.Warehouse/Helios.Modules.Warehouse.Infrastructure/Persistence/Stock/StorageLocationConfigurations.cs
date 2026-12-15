using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

// Tabelle warehouse.storage_locations (Entwurf «Lager» 3.1): Lagerhaus, Stockwerk, Gestell, Fach,
// Container, Liftvan in einer Tabelle. Der übergeordnete Ort ohne Fremdschlüssel: Ein gelöschter Ort
// bleibt als Zeile stehen (weich), und die Regeln R-L01 bis R-L03 prüft die Domäne. Bereich, Kunde und
// Land gehören anderen Modulen (nur Ids).
internal sealed class StorageLocationConfiguration : IEntityTypeConfiguration<StorageLocation>
{
    public const string TableName = "storage_locations";

    public void Configure(EntityTypeBuilder<StorageLocation> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_storage_locations_kind", "kind BETWEEN 1 AND 6"));

        builder.HasKey(location => location.Id);
        builder.Property(location => location.Id).IsGuidId();
        builder.Property(location => location.Version).IsRowVersionToken();

        builder.Property(location => location.Kind).IsRequired();
        builder.Property(location => location.ParentId).HasConversion(new GuidIdConverter<StorageLocationId>());
        builder.Property(location => location.IsCheckedIn).IsRequired();
        builder.Property(location => location.Name).IsText(WarehouseValues.LocationNameMaxLength);
        builder.Property(location => location.Number).IsText(WarehouseValues.LocationNumberMaxLength);
        builder.Property(location => location.VolumeM3).IsMeasure();
        builder.Property(location => location.DepartmentId);
        builder.Property(location => location.CustomerId);
        builder.Property(location => location.Street1).IsText(WarehouseValues.StreetMaxLength);
        builder.Property(location => location.Street2).IsText(WarehouseValues.StreetMaxLength);
        builder.Property(location => location.PostalCode).IsText(WarehouseValues.PostalCodeMaxLength);
        builder.Property(location => location.City).IsText(WarehouseValues.CityMaxLength);
        builder.Property(location => location.CountryId);
        builder.Property(location => location.Phone).IsText(WarehouseValues.PhoneMaxLength);
        builder.Property(location => location.Fax).IsText(WarehouseValues.PhoneMaxLength);
        builder.Property(location => location.IsRepair).IsRequired();
        builder.Property(location => location.IsBonded).IsRequired();
        builder.Property(location => location.IsFreeZone).IsRequired();
        builder.Property(location => location.IsReserved).IsRequired();
        builder.Property(location => location.LengthM).IsMeasure();
        builder.Property(location => location.BreadthM).IsMeasure();
        builder.Property(location => location.HeightM).IsMeasure();
        builder.Property(location => location.IsRented).IsRequired();
        builder.Property(location => location.LegacyMappingId);
        builder.Property(location => location.LegacyElementId);

        // Felder des WMS (Entwurf «WMS-Kern» 3.7, WR-31; gesetzt nur über SetWmsAttributes).
        builder.Property(location => location.Abbreviation).IsText(WmsValues.AbbreviationMaxLength);
        builder.Property(location => location.BinLengthCm).HasPrecision(WmsValues.MeasurePrecision, WmsValues.Scale);
        builder.Property(location => location.BinWidthCm).HasPrecision(WmsValues.MeasurePrecision, WmsValues.Scale);
        builder.Property(location => location.BinHeightCm).HasPrecision(WmsValues.MeasurePrecision, WmsValues.Scale);
        builder.Property(location => location.PalletCapacity);
        builder.Property(location => location.IsWmsWarehouse).IsRequired();

        builder.Property(location => location.CreatedBy).HasMaxLength(WarehouseValues.AuditUserMaxLength).IsRequired();
        builder.Property(location => location.ModifiedBy).HasMaxLength(WarehouseValues.AuditUserMaxLength);
        builder.Property(location => location.DeletedBy).HasMaxLength(WarehouseValues.AuditUserMaxLength);

        builder.Ignore(location => location.DomainEvents);
        builder.Ignore(location => location.IsStockLocation);
        builder.Ignore(location => location.Label);

        builder.HasMany(location => location.Shares)
            .WithOne()
            .HasForeignKey(share => share.LocationId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        // Die Freigaben gehören zum Aggregat (R-L06) und werden immer mitgeladen.
        builder.Navigation(location => location.Shares)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Kinder eines Orts (Inhaltsliste, Löschsperre R-L04).
        builder.HasIndex(location => new { location.TenantId, location.ParentId });

        // Listen Container und Liftvan (R-L05).
        builder.HasIndex(location => new { location.TenantId, location.Kind });

        // Lagerhäuser eines Bereichs (Sichtbereich R-L05).
        builder.HasIndex(location => new { location.TenantId, location.DepartmentId })
            .HasFilter("kind = 1");

        // Schlüssel des Altsystems (intMappingID): je Mandant eindeutig, auch über gelöschte Zeilen.
        builder.HasIndex(location => new { location.TenantId, location.LegacyMappingId })
            .IsUnique()
            .HasFilter("legacy_mapping_id IS NOT NULL");

        // Platzcode des WMS (WR-32, WR-33): Kürzel unter den Geschwistern; nicht eindeutig (übernommene Doppel bleiben).
        builder.HasIndex(location => new { location.TenantId, location.ParentId, location.Abbreviation })
            .HasFilter("abbreviation <> '' AND is_deleted = false");
    }
}

// Tabelle warehouse.storage_location_shares (R-L06): Freigabe eines Fachs, Containers oder Liftvans
// für einen Bereich. Hart gelöscht, wenn die Freigabe entfällt.
internal sealed class StorageLocationShareConfiguration : IEntityTypeConfiguration<StorageLocationShare>
{
    public const string TableName = "storage_location_shares";

    public void Configure(EntityTypeBuilder<StorageLocationShare> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(share => share.Id);
        builder.Property(share => share.Id).ValueGeneratedNever();
        builder.Property(share => share.LocationId).IsGuidId();
        builder.Property(share => share.DepartmentId).IsRequired();
        builder.ConfigureAudit();

        builder.Ignore(share => share.DomainEvents);

        builder.HasIndex(share => new { share.LocationId, share.DepartmentId }).IsUnique();

        // Verfügbar im Bereich (R-L51): Orte mit Freigabe für den Bereich.
        builder.HasIndex(share => new { share.TenantId, share.DepartmentId });
    }
}
