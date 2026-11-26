using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Item.Infrastructure.Persistence.Prices;

internal sealed class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> builder)
    {
        builder.ToTable("price_lists");

        builder.HasKey(list => list.Id);
        builder.Property(list => list.Id).IsGuidId();
        builder.Property(list => list.Version).IsRowVersionToken();

        builder.Property(list => list.Name).HasMaxLength(PriceList.NameMaxLength).IsRequired();

        // Verweis auf ein anderes Modul (Systemverwaltung): nur die Id, ohne Fremdschlüssel.
        builder.Property(list => list.DepartmentId);

        builder.Property(list => list.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(list => list.ModifiedBy).HasMaxLength(100);
        builder.Property(list => list.DeletedBy).HasMaxLength(100);

        builder.Ignore(list => list.DomainEvents);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        // Bereich, Firma und Kunde finden ihre Preisliste vorläufig über diesen Schlüssel.
        builder.HasIndex(list => new { list.TenantId, list.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class PriceListPeriodConfiguration : IEntityTypeConfiguration<PriceListPeriod>
{
    public void Configure(EntityTypeBuilder<PriceListPeriod> builder)
    {
        builder.ToTable("price_list_periods", table =>
            table.HasCheckConstraint("ck_price_list_periods_validity", "valid_from <= valid_to"));

        builder.HasKey(period => period.Id);
        builder.Property(period => period.Id).IsGuidId();
        builder.Property(period => period.Version).IsRowVersionToken();

        builder.Property(period => period.PriceListId).HasConversion(new GuidIdConverter<PriceListId>()).IsRequired();
        builder.Property(period => period.Name).HasMaxLength(PriceListPeriod.NameMaxLength).IsRequired();
        builder.Property(period => period.ValidFrom).IsRequired();
        builder.Property(period => period.ValidTo).IsRequired();

        builder.Property(period => period.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(period => period.ModifiedBy).HasMaxLength(100);
        builder.Property(period => period.DeletedBy).HasMaxLength(100);

        builder.Ignore(period => period.DomainEvents);

        // Die Preisliste wird nur als gelöscht markiert, nie entfernt; der Fremdschlüssel schützt
        // vor einem Verweis ins Leere.
        builder.HasOne<PriceList>()
            .WithMany()
            .HasForeignKey(period => period.PriceListId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(period => new { period.TenantId, period.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Die Preisfindung liest die Perioden einer Liste nach ihrem Von-Datum.
        builder.HasIndex(period => new { period.TenantId, period.PriceListId, period.ValidFrom });
    }
}

internal sealed class ItemPriceConfiguration : IEntityTypeConfiguration<ItemPrice>
{
    public void Configure(EntityTypeBuilder<ItemPrice> builder)
    {
        builder.ToTable("item_prices");

        builder.HasKey(price => price.Id);
        builder.Property(price => price.Id).IsGuidId();
        builder.Property(price => price.Version).IsRowVersionToken();

        builder.Property(price => price.PeriodId).HasConversion(new GuidIdConverter<PriceListPeriodId>()).IsRequired();
        builder.Property(price => price.ItemId).HasConversion(new GuidIdConverter<ItemId>()).IsRequired();
        builder.Property(price => price.Price).HasPrecision(10, 2).IsRequired();

        builder.Property(price => price.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(price => price.ModifiedBy).HasMaxLength(100);
        builder.Property(price => price.DeletedBy).HasMaxLength(100);

        builder.Ignore(price => price.DomainEvents);

        // Periode und Artikel gehören zum selben Modul. Sie werden nur als gelöscht markiert, nie
        // entfernt; die Fremdschlüssel schützen vor einem Verweis ins Leere.
        builder.HasOne<PriceListPeriod>()
            .WithMany()
            .HasForeignKey(price => price.PeriodId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ItemDefinition>()
            .WithMany()
            .HasForeignKey(price => price.ItemId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(price => new { price.TenantId, price.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Je Periode hat ein Artikel höchstens einen (nicht gelöschten) Preis. Der Index dient
        // zugleich der Liste der Maske (Preise einer Periode).
        builder.HasIndex(price => new { price.TenantId, price.PeriodId, price.ItemId })
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Die Preisfindung liest alle Preise eines Artikels.
        builder.HasIndex(price => new { price.TenantId, price.ItemId });
    }
}
