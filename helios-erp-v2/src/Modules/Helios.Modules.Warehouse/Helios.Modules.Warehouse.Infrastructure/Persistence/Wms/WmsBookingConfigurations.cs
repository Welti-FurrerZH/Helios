using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Tabelle warehouse.wms_bookings (Entwurf «WMS-Kern» 3.8): Buchungsvorgang mit Ergebnis (jsonb); nur anhängen.
internal sealed class WmsBookingConfiguration : IEntityTypeConfiguration<WmsBooking>
{
    public const string TableName = "wms_bookings";

    public void Configure(EntityTypeBuilder<WmsBooking> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(booking => booking.Id);
        builder.Property(booking => booking.Id).ValueGeneratedNever();
        builder.Property(booking => booking.BookingId).IsRequired();
        builder.Property(booking => booking.Kind).IsRequired();
        builder.Property(booking => booking.ClientId).IsOptionalWmsReference();
        builder.Property(booking => booking.Origin).IsRequired();
        builder.Property(booking => booking.BookedAt).IsRequired();
        builder.Property(booking => booking.LineCount).IsRequired();
        builder.Property(booking => booking.ResultJson)
            .HasColumnName("result")
            .HasColumnType(WmsModelBuilding.JsonColumnType)
            .IsRequired();
        builder.ConfigureAppendAudit();
        builder.Ignore(booking => booking.DomainEvents);

        // Vorgangsschlüssel des Aufrufers: Wiederholung liefert das gespeicherte Ergebnis (WR-40).
        builder.HasIndex(booking => new { booking.TenantId, booking.BookingId }).IsUnique();
    }
}

// Tabelle warehouse.wms_relocations (3.8): offene und abgeschlossene Umlagerungen.
internal sealed class WmsRelocationConfiguration : IEntityTypeConfiguration<WmsRelocation>
{
    public const string TableName = "wms_relocations";

    public void Configure(EntityTypeBuilder<WmsRelocation> builder)
    {
        builder.ConfigureWmsRow<WmsRelocation, WmsRelocationId>(TableName);

        builder.Property(relocation => relocation.OutBookingId).IsRequired();
        builder.Property(relocation => relocation.ItemId).IsRequired();
        builder.Property(relocation => relocation.SerialNumberId).IsOptionalWmsReference();
        builder.Property(relocation => relocation.Quantity).IsWmsQuantity();
        builder.Property(relocation => relocation.OpenQuantity).IsWmsQuantity();
        builder.Property(relocation => relocation.FromLocationId).IsWmsReference();
        builder.Property(relocation => relocation.StartedAt).IsRequired();
        builder.Property(relocation => relocation.State).IsRequired();

        // Offene Umlagerungen eines Artikels (WR-46).
        builder.HasIndex(relocation => new { relocation.TenantId, relocation.State, relocation.ItemId });

        // Offene Umlagerung einer Seriennummer.
        builder.HasIndex(relocation => relocation.SerialNumberId).HasFilter("state = 1");

        // Liste der offenen Umlagerungen nach Beginn (WB, Warnung nach OpenRelocationWarnDays).
        builder.HasIndex(relocation => new { relocation.TenantId, relocation.State, relocation.StartedAt });
    }
}
