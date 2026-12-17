using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Tabelle warehouse.serial_numbers (Entwurf «WMS-Kern» 3.6): Seriennummern und Artikelcodes beider Herkünfte.
internal sealed class SerialNumberConfiguration : IEntityTypeConfiguration<SerialNumber>
{
    public const string TableName = "serial_numbers";

    /// <summary>Name des Suchindex nach Nummer (beide Arten; der eindeutige Index gilt nur für Seriennummern).</summary>
    public const string LookupIndexName = "ix_serial_numbers_lookup";

    public void Configure(EntityTypeBuilder<SerialNumber> builder)
    {
        builder.ConfigureWmsRow<SerialNumber, SerialNumberId>(TableName);

        builder.Property(serial => serial.Origin).IsRequired();
        builder.Property(serial => serial.Kind).IsRequired();
        builder.Property(serial => serial.Number).IsWmsText(WmsValues.SerialNumberMaxLength);
        builder.Property(serial => serial.ItemId).IsRequired();
        builder.Property(serial => serial.ClientId).IsOptionalWmsReference();
        builder.Property(serial => serial.State).IsRequired();
        builder.Property(serial => serial.LocationId).IsOptionalWmsReference();
        builder.Property(serial => serial.IsPrinted).IsRequired();
        builder.Ignore(serial => serial.IsInStock);

        // Das Journal hängt an der Seriennummer; neue Zeilen speichert die Seriennummer mit. Nie automatisch geladen.
        builder.HasMany(serial => serial.JournalEntries)
            .WithOne()
            .HasForeignKey(entry => entry.SerialNumberId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(serial => serial.JournalEntries).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Eine Seriennummer je Herkunft unter nicht gelöschten (WR-20); Artikelcodes dürfen doppelt sein.
        builder.HasIndex(serial => new { serial.TenantId, serial.Origin, serial.Number })
            .IsUnique()
            .HasFilter("kind = 1 AND " + WmsModelBuilding.NotDeletedFilter);

        // Suche nach Nummern beider Arten (FindByNumbers: Gerät, Handbuchung).
        builder.HasIndex(serial => new { serial.TenantId, serial.Origin, serial.Number }, LookupIndexName)
            .HasFilter(WmsModelBuilding.NotDeletedFilter);

        // Seriennummern und Artikelcode eines Artikels (WR-13, WR-24).
        builder.HasIndex(serial => new { serial.TenantId, serial.ItemId });

        // Inhalt eines Fachs.
        builder.HasIndex(serial => serial.LocationId).HasFilter("location_id IS NOT NULL");

        // Seriennummern der Kundenartikel-Zeilen eines Auftrags (WL, ListByLinesAsync). Die Präfix-Suche nach Nummern
        // (text_pattern_ops) legt die Migration WarehouseWms von Hand an.
        builder.HasIndex(serial => new { serial.TenantId, serial.OrderLineId }).HasFilter("order_line_id IS NOT NULL");

        // Listen je Lagerkunde und Zustand (Historie WR-80, Abweichungen).
        builder.HasIndex(serial => new { serial.TenantId, serial.ClientId, serial.State });

        builder.HasIndex(serial => new { serial.TenantId, serial.Origin, serial.LegacyId })
            .IsUnique()
            .HasFilter(WmsModelBuilding.LegacyIdFilter);
    }
}

// Tabelle warehouse.serial_number_journal (3.6): nur anhängen.
internal sealed class SerialJournalEntryConfiguration : IEntityTypeConfiguration<SerialJournalEntry>
{
    public const string TableName = "serial_number_journal";

    /// <summary>Index der Journalzeilen je Kundenartikel-Zeile (L12; 48 Zeichen).</summary>
    public const string OrderLineIndexName = "ix_serial_number_journal_tenant_id_order_line_id";

    public void Configure(EntityTypeBuilder<SerialJournalEntry> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.SerialNumberId).IsWmsReference();
        builder.Property(entry => entry.Origin).IsRequired();
        builder.Property(entry => entry.ItemId).IsRequired();
        builder.Property(entry => entry.Move).IsRequired();
        builder.Property(entry => entry.State).IsRequired();
        builder.Property(entry => entry.Quantity).IsWmsQuantity();
        builder.Property(entry => entry.LocationId).IsOptionalWmsReference<StorageLocationId>();
        builder.Property(entry => entry.AssetNumber).IsWmsText(WmsValues.ShortTextMaxLength);
        builder.Property(entry => entry.Remarks).IsLongText();
        builder.Property(entry => entry.ReadCount).IsRequired();
        builder.Property(entry => entry.CreatedByName).IsWmsText(WmsValues.UserNameMaxLength);
        builder.ConfigureAppendAudit();
        builder.Ignore(entry => entry.DomainEvents);

        // Journal einer Seriennummer in zeitlicher Folge (deckt auch den Fremdschlüssel).
        builder.HasIndex(entry => new { entry.SerialNumberId, entry.CreatedAt });

        // Zeilen des Mietkontos (IRentSerialNumbers).
        builder.HasIndex(entry => entry.RentAccountLineId).HasFilter("rent_account_line_id IS NOT NULL");

        // Bewegungen eines Vorgangs.
        builder.HasIndex(entry => entry.BookingId).HasFilter("booking_id IS NOT NULL");

        // Auslagerungen auf Kundenartikel-Zeilen: Liste L12 «Artikel – Serien-Nr Auslagerung» (Abgleich T2, Nachzug W6).
        builder.HasIndex(entry => new { entry.TenantId, entry.OrderLineId })
            .HasDatabaseName(OrderLineIndexName)
            .HasFilter("order_line_id IS NOT NULL");

        builder.HasIndex(entry => new { entry.TenantId, entry.Origin, entry.LegacyId })
            .IsUnique()
            .HasFilter(WmsModelBuilding.LegacyIdFilter);
    }
}
