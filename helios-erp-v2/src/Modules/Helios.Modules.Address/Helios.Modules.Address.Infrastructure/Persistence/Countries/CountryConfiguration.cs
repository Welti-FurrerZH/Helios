using Helios.Modules.Address.Domain.Countries;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Address.Infrastructure.Persistence.Countries;

internal sealed class CountryConfiguration : IEntityTypeConfiguration<Country>
{
    public void Configure(EntityTypeBuilder<Country> builder)
    {
        builder.ToTable("countries");

        builder.HasKey(country => country.Id);
        builder.Property(country => country.Id).IsGuidId();
        builder.Property(country => country.Version).IsRowVersionToken();

        // Deutsch steht in name, die Übersetzungen in name_fr, name_it und name_en.
        builder.Property(country => country.Name).HasMaxLength(Country.NameMaxLength).IsRequired();
        builder.Property(country => country.NameFr).HasMaxLength(Country.NameMaxLength).IsRequired();
        builder.Property(country => country.NameIt).HasMaxLength(Country.NameMaxLength).IsRequired();
        builder.Property(country => country.NameEn).HasMaxLength(Country.NameMaxLength).IsRequired();

        // Die Codes sind bewusst nicht eindeutig: Altdaten mit fehlenden oder doppelten Codes
        // werden unverändert übernommen.
        builder.Property(country => country.IsoAlpha2).HasMaxLength(Country.IsoAlpha2MaxLength).IsRequired();
        builder.Property(country => country.IsoAlpha3).HasMaxLength(Country.IsoAlpha3MaxLength).IsRequired();
        builder.Property(country => country.AddressCode).HasMaxLength(Country.AddressCodeMaxLength).IsRequired();
        builder.Property(country => country.PhonePrefix).HasMaxLength(Country.PhonePrefixMaxLength).IsRequired();

        builder.Property(country => country.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(country => country.ModifiedBy).HasMaxLength(100);
        builder.Property(country => country.DeletedBy).HasMaxLength(100);

        builder.Ignore(country => country.DomainEvents);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(country => new { country.TenantId, country.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
