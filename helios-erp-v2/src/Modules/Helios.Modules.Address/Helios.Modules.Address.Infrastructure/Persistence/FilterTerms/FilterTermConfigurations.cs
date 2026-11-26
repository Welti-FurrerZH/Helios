using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Address.Infrastructure.Persistence.FilterTerms;

internal sealed class FilterTermGroupConfiguration : IEntityTypeConfiguration<FilterTermGroup>
{
    public void Configure(EntityTypeBuilder<FilterTermGroup> builder)
    {
        builder.ToTable("filter_term_groups", table =>
            table.HasCheckConstraint("ck_filter_term_groups_number", "number > 0"));

        builder.HasKey(group => group.Id);
        builder.Property(group => group.Id).IsGuidId();
        builder.Property(group => group.Version).IsRowVersionToken();

        builder.Property(group => group.Name).HasMaxLength(FilterTermGroup.NameMaxLength).IsRequired();

        builder.Property(group => group.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(group => group.ModifiedBy).HasMaxLength(100);
        builder.Property(group => group.DeletedBy).HasMaxLength(100);

        builder.Ignore(group => group.ActiveTerms);
        builder.Ignore(group => group.DomainEvents);

        builder.HasMany(group => group.Terms)
            .WithOne()
            .HasForeignKey(FilterTermConfiguration.GroupIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Begriffe gehören zum Aggregat und werden immer mitgeladen, auch die gelöschten:
        // Adressen verweisen weiterhin auf sie.
        builder.Navigation(group => group.Terms)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Die Nummer ist je Mandant eindeutig, auch unter gelöschten Gruppen: Die Maske «Adresse»
        // bezieht sich fest auf die Nummern 1 und 2.
        builder.HasIndex(group => new { group.TenantId, group.Number }).IsUnique();

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(group => new { group.TenantId, group.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class FilterTermConfiguration : IEntityTypeConfiguration<FilterTerm>
{
    /// <summary>Fremdschlüssel auf die Gruppe; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string GroupIdProperty = "FilterTermGroupId";

    public void Configure(EntityTypeBuilder<FilterTerm> builder)
    {
        builder.ToTable("filter_terms");

        builder.HasKey(term => term.Id);
        builder.Property(term => term.Id).IsGuidId();
        builder.Property<FilterTermGroupId>(GroupIdProperty).HasConversion(new GuidIdConverter<FilterTermGroupId>());
        builder.Property(term => term.Version).IsRowVersionToken();

        builder.Property(term => term.Name).HasMaxLength(FilterTerm.NameMaxLength).IsRequired();

        builder.Property(term => term.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(term => term.ModifiedBy).HasMaxLength(100);
        builder.Property(term => term.DeletedBy).HasMaxLength(100);

        builder.Ignore(term => term.DomainEvents);

        // Bewusst kein Löschfilter (die Entität ist nicht ISoftDeletable): Gelöschte Begriffe
        // werden mit ihrer Gruppe geladen. Der Mandantenfilter gilt wie bei der Gruppe.

        // Ein Text kommt unter den nicht gelöschten Begriffen einer Gruppe nur einmal vor. Die
        // Regel der Domäne achtet zusätzlich nicht auf Gross- und Kleinschreibung.
        builder.HasIndex(GroupIdProperty, nameof(FilterTerm.Name))
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        // Die Übernahme der Adressen ordnet darüber die alten Verweise zu.
        builder.HasIndex(term => new { term.TenantId, term.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
