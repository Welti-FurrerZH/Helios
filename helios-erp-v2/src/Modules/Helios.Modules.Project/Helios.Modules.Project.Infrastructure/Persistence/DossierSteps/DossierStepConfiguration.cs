using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Project.Infrastructure.Persistence.DossierSteps;

/// <summary>Tabelle <c>project.dossier_steps</c> (Entwurf «Dossier», 3.4 und 3.7).</summary>
internal sealed class DossierStepConfiguration : IEntityTypeConfiguration<DossierStep>
{
    public void Configure(EntityTypeBuilder<DossierStep> builder)
    {
        builder.ToTable("dossier_steps");

        builder.HasKey(step => step.Id);
        builder.Property(step => step.Id).IsGuidId();
        builder.Property(step => step.Version).IsRowVersionToken();

        builder.Property(step => step.DossierId).HasConversion(new GuidIdConverter<DossierId>()).IsRequired();
        builder.Property(step => step.DossierOrderId).HasConversion(new GuidIdConverter<DossierOrderId>());
        builder.Property(step => step.ChecklistStepId).HasConversion(new GuidIdConverter<ProjectChecklistStepId>()).IsRequired();
        builder.Property(step => step.MarkedBy).HasMaxLength(DossierStep.MarkedByMaxLength);

        builder.Property(step => step.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(step => step.ModifiedBy).HasMaxLength(100);
        builder.Property(step => step.DeletedBy).HasMaxLength(100);

        builder.Ignore(step => step.DomainEvents);
        builder.Ignore(step => step.IsOrderStep);

        // Ein Dossier wird nie hart gelöscht; seine Schritte bleiben als Historie.
        builder.HasOne<Dossier>()
            .WithMany()
            .HasForeignKey(step => step.DossierId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Der Punkt liegt im selben Schema. Ohne Kaskade: Gelöschte Punkte bleiben als Zeile
        // bestehen und beschriften die Schritte weiter (R-14, Entwurf 3.8).
        builder.HasOne<ProjectChecklistStep>()
            .WithMany()
            .HasForeignKey(step => step.ChecklistStepId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Der Fremdschlüssel auf project.dossier_orders steht in DossierOrderConfiguration (D3).

        // Schritte einer Ebene (Dossier bzw. ein Auftrag).
        builder.HasIndex(step => new { step.TenantId, step.DossierId, step.DossierOrderId });

        // Je Punkt höchstens ein nicht gelöschter Schritt je Ebene (usp_PROJ_InitNewProjectDetailStep.sql:253-263).
        builder.HasIndex(step => new { step.DossierId, step.ChecklistStepId })
            .IsUnique()
            .HasFilter("is_deleted = false AND dossier_order_id IS NULL")
            .HasDatabaseName("ux_dossier_steps_dossier_point");
        builder.HasIndex(step => new { step.DossierOrderId, step.ChecklistStepId })
            .IsUnique()
            .HasFilter("is_deleted = false AND dossier_order_id IS NOT NULL")
            .HasDatabaseName("ux_dossier_steps_order_point");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(step => new { step.TenantId, step.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
