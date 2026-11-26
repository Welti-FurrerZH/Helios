using Helios.Modules.Item.Domain.Categories;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Item.Infrastructure.Persistence.Categories;

internal sealed class ItemCategoryConfiguration : IEntityTypeConfiguration<ItemCategory>
{
    public void Configure(EntityTypeBuilder<ItemCategory> builder)
    {
        builder.ToTable("categories");

        builder.HasKey(category => category.Id);
        builder.Property(category => category.Id).IsGuidId();
        builder.Property(category => category.Version).IsRowVersionToken();

        builder.Property(category => category.Number).HasMaxLength(ItemCategory.NumberMaxLength).IsRequired();
        builder.Property(category => category.Name).HasMaxLength(ItemCategory.NameMaxLength).IsRequired();
        builder.Property(category => category.NameKey).HasMaxLength(ItemCategory.NameMaxLength).IsRequired();

        builder.Property(category => category.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(category => category.ModifiedBy).HasMaxLength(100);
        builder.Property(category => category.DeletedBy).HasMaxLength(100);

        builder.Ignore(category => category.DomainEvents);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(category => new { category.TenantId, category.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Eine Bezeichnung kommt unter den aktiven Kategorien eines Mandanten nur einmal vor,
        // ohne Rücksicht auf Gross- und Kleinschreibung (name_key = Bezeichnung in Grossbuchstaben).
        // Leere Bezeichnungen gibt es nur bei migrierten Altdaten; sie sind ausgenommen.
        builder.HasIndex(category => new { category.TenantId, category.NameKey })
            .IsUnique()
            .HasFilter("is_deleted = false AND name_key <> ''");
    }
}
