using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

// Tabelle warehouse.location_occupancies (Entwurf «Lager» 3.5): abgeleitete Zeilen, geschrieben nur vom
// Kundenlager (Gesamtplan G-W04).
internal sealed class LocationOccupancyConfiguration : IEntityTypeConfiguration<LocationOccupancy>
{
    public const string TableName = "location_occupancies";

    public void Configure(EntityTypeBuilder<LocationOccupancy> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_location_occupancies_source", "source IN (1, 2)"));

        builder.HasKey(occupancy => occupancy.Id);
        builder.Property(occupancy => occupancy.Id).ValueGeneratedNever();
        builder.Property(occupancy => occupancy.LocationId).IsGuidId();
        builder.Property(occupancy => occupancy.CustomerId);
        builder.Property(occupancy => occupancy.OrderId);
        builder.Property(occupancy => occupancy.OrderNumber);
        builder.Property(occupancy => occupancy.ItemId);
        builder.Property(occupancy => occupancy.Quantity).IsQuantity();
        builder.Property(occupancy => occupancy.Source).IsRequired();
        builder.Property(occupancy => occupancy.LegacyGoodsId);
        builder.ConfigureAudit();

        builder.Ignore(occupancy => occupancy.DomainEvents);

        builder.HasIndex(occupancy => occupancy.LocationId);

        // Ein Gut liegt an genau einem Ort (KE R-KL-19: je Gut eine Zeile): eine wiederholte Übernahme
        // oder ein doppelter Aufruf legt es nicht zweimal ab. Ohne alten Schlüssel (neue Güter) frei.
        builder.HasIndex(occupancy => new { occupancy.TenantId, occupancy.LegacyGoodsId })
            .IsUnique()
            .HasFilter("legacy_goods_id IS NOT NULL");
    }
}
