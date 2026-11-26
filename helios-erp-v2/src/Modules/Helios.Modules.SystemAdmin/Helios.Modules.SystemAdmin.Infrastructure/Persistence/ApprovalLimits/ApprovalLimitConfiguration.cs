using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.ApprovalLimits;

internal sealed class ApprovalLimitConfiguration : IEntityTypeConfiguration<ApprovalLimit>
{
    public void Configure(EntityTypeBuilder<ApprovalLimit> builder)
    {
        // Der Betrag ist nie negativ; die Domäne prüft dasselbe (ApprovalLimit.Change).
        builder.ToTable(
            "approval_limits",
            table => table.HasCheckConstraint("ck_approval_limits_amount", "amount >= 0"));

        builder.HasKey(limit => limit.Id);
        builder.Property(limit => limit.Id).IsGuidId();
        builder.Property(limit => limit.Version).IsRowVersionToken();

        // Modul als Zahl des Altsystems (78 = Offerte).
        builder.Property(limit => limit.Module).HasConversion<int>();

        builder.Property(limit => limit.UserId).HasConversion(new GuidIdConverter<UserId>());
        builder.Property(limit => limit.DepartmentId).HasConversion(new GuidIdConverter<DepartmentId>());

        builder.Property(limit => limit.Amount).HasPrecision(ApprovalLimit.AmountPrecision, ApprovalLimit.AmountDecimals);
        builder.Property(limit => limit.Description).HasMaxLength(ApprovalLimit.DescriptionMaxLength).IsRequired();

        builder.Property(limit => limit.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(limit => limit.ModifiedBy).HasMaxLength(100);
        builder.Property(limit => limit.DeletedBy).HasMaxLength(100);

        builder.Ignore(limit => limit.DomainEvents);

        // Benutzer und Bereiche werden nur logisch gelöscht; ein physisches Löschen mit
        // abhängigen Zeilen ist ausgeschlossen.
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(limit => limit.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Department>()
            .WithMany()
            .HasForeignKey(limit => limit.DepartmentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Je Firma höchstens eine nicht gelöschte Grenze je Modul, Benutzer und Bereich. Für
        // PostgreSQL sind zwei leere Bereiche verschieden; darum sichert ein zweiter Index die
        // Zeilen «ohne Bereich». Der erste Index dient zugleich der Abfrage der wirksamen Grenze.
        builder.HasIndex(limit => new { limit.TenantId, limit.Module, limit.UserId, limit.DepartmentId })
            .IsUnique()
            .HasDatabaseName("ix_approval_limits_tenant_module_user_department")
            .HasFilter("is_deleted = false AND department_id IS NOT NULL");

        builder.HasIndex(limit => new { limit.TenantId, limit.Module, limit.UserId })
            .IsUnique()
            .HasDatabaseName("ix_approval_limits_tenant_module_user_without_department")
            .HasFilter("is_deleted = false AND department_id IS NULL");

        // Löschsperre der Maske «Bereich»: Anzahl der Grenzen eines Bereichs.
        builder.HasIndex(limit => new { limit.TenantId, limit.DepartmentId });

        // Schlüssel des Altsystems: je Firma eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(limit => new { limit.TenantId, limit.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
