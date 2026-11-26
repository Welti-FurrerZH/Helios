using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

// Hinweis zu den Fremdschlüsseln ohne Navigation (Zuordnung -> Rolle, Zuordnung -> Benutzer,
// Sitzung -> Benutzer): sie sind jeweils in der Konfiguration der Hauptseite (Rolle, Benutzer)
// hinterlegt, unmittelbar nach deren Schlüssel. So hängt das Modell nicht davon ab, in welcher
// Reihenfolge EF Core die Konfigurationen dieser Datei anwendet.

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");

        builder.HasKey(role => role.Id);
        builder.Property(role => role.Id).IsGuidId();
        builder.Property(role => role.Version).IsRowVersionToken();

        builder.Property(role => role.Name).HasMaxLength(Role.NameMaxLength).IsRequired();
        builder.Property(role => role.Description).HasMaxLength(Role.DescriptionMaxLength).IsRequired();

        builder.Property(role => role.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(role => role.ModifiedBy).HasMaxLength(100);
        builder.Property(role => role.DeletedBy).HasMaxLength(100);

        builder.Ignore(role => role.DomainEvents);

        builder.HasMany(role => role.Access)
            .WithOne()
            .HasForeignKey(ScreenAccessConfiguration.RoleIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        // Die Rechte-Einträge gehören zum Aggregat und werden immer mitgeladen.
        builder.Navigation(role => role.Access)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Zuordnungen verweisen auf die Rolle. Rollen werden nur logisch gelöscht; ein
        // physisches Löschen mit abhängigen Zuordnungen ist ausgeschlossen.
        builder.HasMany<Membership>()
            .WithOne()
            .HasForeignKey(membership => membership.RoleId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Ein Rollenname kommt unter den nicht gelöschten Rollen einer Firma nur einmal vor.
        builder.HasIndex(role => new { role.TenantId, role.Name })
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Firma eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(role => new { role.TenantId, role.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
