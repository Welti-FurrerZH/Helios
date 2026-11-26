using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Employee.Infrastructure.Persistence.Functions;

internal sealed class ResourceFunctionConfiguration : IEntityTypeConfiguration<ResourceFunction>
{
    public void Configure(EntityTypeBuilder<ResourceFunction> builder)
    {
        builder.ToTable("functions");

        builder.HasKey(function => function.Id);
        builder.Property(function => function.Id).IsGuidId();
        builder.Property(function => function.Version).IsRowVersionToken();

        builder.Property(function => function.Name).HasMaxLength(ResourceFunction.NameMaxLength).IsRequired();
        builder.Property(function => function.NameKey).HasMaxLength(ResourceFunction.NameMaxLength).IsRequired();
        builder.Property(function => function.Description).HasMaxLength(ResourceFunction.DescriptionMaxLength).IsRequired();
        builder.Property(function => function.Kind).IsRequired();
        builder.Property(function => function.Specification);
        builder.Property(function => function.SortOrder).IsRequired();
        builder.Property(function => function.IsActive).IsRequired();

        builder.Property(function => function.SubstituteFunctionId).HasConversion(new GuidIdConverter<ResourceFunctionId>());

        builder.Property(function => function.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(function => function.ModifiedBy).HasMaxLength(100);
        builder.Property(function => function.DeletedBy).HasMaxLength(100);

        builder.Ignore(function => function.DomainEvents);
        builder.Ignore(function => function.IsForVehicles);

        // Ersatzfunktion: Verweis auf eine andere Funktion derselben Tabelle.
        builder.HasOne<ResourceFunction>()
            .WithMany()
            .HasForeignKey(function => function.SubstituteFunctionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(function => new { function.TenantId, function.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Ein Name kommt unter den nicht gelöschten Funktionen einer Art nur einmal vor, ohne
        // Rücksicht auf Gross- und Kleinschreibung (name_key = Name in Grossbuchstaben).
        // Leere Namen gibt es nur bei migrierten Altdaten; sie sind ausgenommen.
        builder.HasIndex(function => new { function.TenantId, function.Kind, function.NameKey })
            .IsUnique()
            .HasFilter("is_deleted = false AND name_key <> ''");

        // Auswahllisten und Einsatzplanung lesen je Art in der Reihenfolge der Sortierung.
        builder.HasIndex(function => new { function.TenantId, function.Kind, function.SortOrder });
    }
}
