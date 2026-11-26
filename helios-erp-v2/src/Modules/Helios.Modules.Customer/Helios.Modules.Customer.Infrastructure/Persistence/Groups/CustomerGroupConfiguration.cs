using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Customer.Infrastructure.Persistence.Groups;

internal sealed class CustomerGroupConfiguration : IEntityTypeConfiguration<CustomerGroup>
{
    public void Configure(EntityTypeBuilder<CustomerGroup> builder)
    {
        builder.ToTable("groups");

        builder.HasKey(group => group.Id);
        builder.Property(group => group.Id).IsGuidId();
        builder.Property(group => group.Version).IsRowVersionToken();

        builder.Property(group => group.Name).HasMaxLength(CustomerGroup.NameMaxLength).IsRequired();
        builder.Property(group => group.NameKey).HasMaxLength(CustomerGroup.NameMaxLength).IsRequired();
        builder.Property(group => group.TypeNumber).IsRequired();
        builder.Property(group => group.Grade).HasMaxLength(CustomerGroup.GradeMaxLength).IsRequired();

        // Der Bereich gehört zum Modul Systemverwaltung (anderes Schema): bewusst ohne Fremdschlüssel.
        builder.Property(group => group.DepartmentId);

        builder.Property(group => group.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(group => group.ModifiedBy).HasMaxLength(100);
        builder.Property(group => group.DeletedBy).HasMaxLength(100);

        builder.Ignore(group => group.DomainEvents);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(group => new { group.TenantId, group.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Ein Name kommt unter den aktiven Gruppen eines Mandanten nur einmal vor, ohne Rücksicht
        // auf Gross- und Kleinschreibung (name_key = Name in Grossbuchstaben). Leere Namen gibt es
        // nur bei migrierten Altdaten; sie sind ausgenommen.
        builder.HasIndex(group => new { group.TenantId, group.NameKey })
            .IsUnique()
            .HasFilter("is_deleted = false AND name_key <> ''");
    }
}
