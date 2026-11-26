using Helios.Modules.Employee.Domain.Agencies;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Employee.Infrastructure.Persistence.Agencies;

internal sealed class AgencyConfiguration : IEntityTypeConfiguration<Agency>
{
    public void Configure(EntityTypeBuilder<Agency> builder)
    {
        builder.ToTable("agencies");

        builder.HasKey(agency => agency.Id);
        builder.Property(agency => agency.Id).IsGuidId();
        builder.Property(agency => agency.Version).IsRowVersionToken();

        builder.Property(agency => agency.Name).HasMaxLength(Agency.NameMaxLength).IsRequired();
        builder.Property(agency => agency.NameKey).HasMaxLength(Agency.NameMaxLength).IsRequired();
        builder.Property(agency => agency.ContactName).HasMaxLength(Agency.ContactNameMaxLength).IsRequired();
        builder.Property(agency => agency.Street).HasMaxLength(Agency.StreetMaxLength).IsRequired();
        builder.Property(agency => agency.PostalCode).HasMaxLength(Agency.PostalCodeMaxLength).IsRequired();
        builder.Property(agency => agency.City).HasMaxLength(Agency.CityMaxLength).IsRequired();
        builder.Property(agency => agency.Phone).HasMaxLength(Agency.PhoneMaxLength).IsRequired();
        builder.Property(agency => agency.Fax).HasMaxLength(Agency.PhoneMaxLength).IsRequired();
        builder.Property(agency => agency.Email).HasMaxLength(Agency.EmailMaxLength).IsRequired();
        builder.Property(agency => agency.MailText).HasMaxLength(Agency.MailTextMaxLength).IsRequired();
        builder.Property(agency => agency.SendTime);
        builder.Property(agency => agency.IsActive).IsRequired();

        // Verweise in andere Module (Adresse: Land; Systemverwaltung: Bereich): nur die Id, ohne Fremdschlüssel.
        builder.Property(agency => agency.CountryId);
        builder.Property(agency => agency.DepartmentId);

        builder.Property(agency => agency.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(agency => agency.ModifiedBy).HasMaxLength(100);
        builder.Property(agency => agency.DeletedBy).HasMaxLength(100);

        builder.Ignore(agency => agency.DomainEvents);
        builder.Ignore(agency => agency.CanReceiveOrders);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(agency => new { agency.TenantId, agency.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Ein Name kommt unter den nicht gelöschten Agenturen eines Bereichs nur einmal vor, ohne
        // Rücksicht auf Gross- und Kleinschreibung (name_key = Name in Grossbuchstaben). Leere
        // Namen gibt es nur bei migrierten Altdaten; sie sind ausgenommen. Agenturen ohne Bereich
        // (ebenfalls nur Altdaten) erfasst der Index nicht, weil NULL-Werte als verschieden gelten;
        // dort prüft allein der Handler.
        builder.HasIndex(agency => new { agency.TenantId, agency.DepartmentId, agency.NameKey })
            .IsUnique()
            .HasFilter("is_deleted = false AND name_key <> ''");
    }
}
