using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Item.Infrastructure.Persistence.Groups;

internal sealed class ItemGroupConfiguration : IEntityTypeConfiguration<ItemGroup>
{
    public void Configure(EntityTypeBuilder<ItemGroup> builder)
    {
        builder.ToTable("groups");

        builder.HasKey(group => group.Id);
        builder.Property(group => group.Id).IsGuidId();
        builder.Property(group => group.Version).IsRowVersionToken();

        builder.Property(group => group.TypeNumber).IsRequired();
        builder.Property(group => group.Number).HasMaxLength(ItemGroup.NumberMaxLength).IsRequired();
        builder.Property(group => group.Name).HasMaxLength(ItemGroup.NameMaxLength).IsRequired();
        builder.Property(group => group.NameKey).HasMaxLength(ItemGroup.NameMaxLength).IsRequired();
        builder.Property(group => group.SortOrder).IsRequired();
        builder.Property(group => group.IsOrderable).IsRequired();
        builder.Property(group => group.IsAccessories).IsRequired();
        builder.Property(group => group.IsWarehouseRent).IsRequired();

        builder.Property(group => group.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(group => group.ModifiedBy).HasMaxLength(100);
        builder.Property(group => group.DeletedBy).HasMaxLength(100);

        builder.Ignore(group => group.DomainEvents);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(group => new { group.TenantId, group.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Eine Beschreibung kommt unter den aktiven Gruppen eines Typs nur einmal vor, ohne
        // Rücksicht auf Gross- und Kleinschreibung (name_key = Beschreibung in Grossbuchstaben).
        // Leere Beschreibungen gibt es nur bei migrierten Altdaten; sie sind ausgenommen.
        builder.HasIndex(group => new { group.TenantId, group.TypeNumber, group.NameKey })
            .IsUnique()
            .HasFilter("is_deleted = false AND name_key <> ''");
    }
}
