using Helios.Modules.SystemAdmin.Domain.Departments;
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

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        builder.ToTable("memberships");

        builder.HasKey(membership => membership.Id);
        builder.Property(membership => membership.Id).IsGuidId();
        builder.Property(membership => membership.Version).IsRowVersionToken();

        // Die Fremdschlüssel auf Benutzer und Rolle stehen in deren Konfiguration.
        builder.Property(membership => membership.UserId).HasConversion(new GuidIdConverter<UserId>());
        builder.Property(membership => membership.RoleId).HasConversion(new GuidIdConverter<RoleId>());

        // Bereich der Zuordnung; leer bei Zeilen ohne Bereich. Der Fremdschlüssel steht hier und
        // nicht in der Konfiguration des Bereichs, weil er mit dieser Spalte entstanden ist; er
        // nennt beide Seiten ausdrücklich und hängt deshalb nicht von der Reihenfolge ab, in der
        // EF Core die Konfigurationen anwendet. Bereiche werden nur logisch gelöscht; ein
        // physisches Löschen mit abhängigen Zuordnungen ist ausgeschlossen.
        builder.Property(membership => membership.DepartmentId).HasConversion(new GuidIdConverter<DepartmentId>());
        builder.HasOne<Department>()
            .WithMany()
            .HasForeignKey(membership => membership.DepartmentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Drucker des Benutzers in dieser Firma; leer bedeutet «Drucker der Firma».
        builder.Property(membership => membership.Printer1).HasMaxLength(Membership.PrinterMaxLength).IsRequired();
        builder.Property(membership => membership.Printer2).HasMaxLength(Membership.PrinterMaxLength).IsRequired();
        builder.Property(membership => membership.Printer3).HasMaxLength(Membership.PrinterMaxLength).IsRequired();

        builder.Property(membership => membership.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(membership => membership.ModifiedBy).HasMaxLength(100);
        builder.Property(membership => membership.DeletedBy).HasMaxLength(100);

        builder.Ignore(membership => membership.DomainEvents);

        // Ein Benutzer hat je Firma höchstens eine nicht gelöschte Zuordnung.
        builder.HasIndex(membership => new { membership.TenantId, membership.UserId })
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Löschsperre der Maske «Bereich»: Anzahl der Zuordnungen eines Bereichs.
        builder.HasIndex(membership => new { membership.TenantId, membership.DepartmentId });

        // Schlüssel des Altsystems: je Firma eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(membership => new { membership.TenantId, membership.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
