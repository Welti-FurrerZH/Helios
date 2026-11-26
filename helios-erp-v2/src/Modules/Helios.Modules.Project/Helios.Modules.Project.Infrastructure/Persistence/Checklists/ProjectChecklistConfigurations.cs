using Helios.Modules.Project.Domain.Checklists;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Project.Infrastructure.Persistence.Checklists;

internal sealed class ProjectChecklistConfiguration : IEntityTypeConfiguration<ProjectChecklist>
{
    public void Configure(EntityTypeBuilder<ProjectChecklist> builder)
    {
        builder.ToTable("checklists");

        builder.HasKey(checklist => checklist.Id);
        builder.Property(checklist => checklist.Id).IsGuidId();
        builder.Property(checklist => checklist.Version).IsRowVersionToken();

        builder.Property(checklist => checklist.Name).HasMaxLength(ProjectChecklist.NameMaxLength).IsRequired();

        // Bereich und Sparte gehören zum Modul Systemverwaltung (anderes Schema): bewusst ohne Fremdschlüssel.
        builder.Property(checklist => checklist.DepartmentId);
        builder.Property(checklist => checklist.BranchId);

        builder.Property(checklist => checklist.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(checklist => checklist.ModifiedBy).HasMaxLength(100);
        builder.Property(checklist => checklist.DeletedBy).HasMaxLength(100);

        builder.Ignore(checklist => checklist.ActiveSteps);
        builder.Ignore(checklist => checklist.AllStepsInOrder);
        builder.Ignore(checklist => checklist.DomainEvents);

        builder.HasMany(checklist => checklist.Steps)
            .WithOne()
            .HasForeignKey(ProjectChecklistStepConfiguration.ChecklistIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Punkte gehören zum Aggregat und werden immer mitgeladen, auch die gelöschten:
        // Schritte bestehender Dossiers verweisen weiterhin darauf.
        builder.Navigation(checklist => checklist.Steps)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Liste der Maske und Auswahl im Dossier: die nicht gelöschten Checklisten je Bereich.
        builder.HasIndex(checklist => new { checklist.TenantId, checklist.DepartmentId, checklist.IsProject })
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(checklist => new { checklist.TenantId, checklist.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class ProjectChecklistStepConfiguration : IEntityTypeConfiguration<ProjectChecklistStep>
{
    /// <summary>Fremdschlüssel auf die Checkliste; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string ChecklistIdProperty = "ChecklistId";

    public void Configure(EntityTypeBuilder<ProjectChecklistStep> builder)
    {
        builder.ToTable("checklist_steps", table =>
        {
            table.HasCheckConstraint("ck_checklist_steps_sort_order", "sort_order >= 0");
            table.HasCheckConstraint("ck_checklist_steps_order_status", "order_status >= 0");
            table.HasCheckConstraint("ck_checklist_steps_context_type", "context_type >= 0 AND reference_context_type >= 0");
        });

        builder.HasKey(step => step.Id);
        builder.Property(step => step.Id).IsGuidId();
        builder.Property<ProjectChecklistId>(ChecklistIdProperty).HasConversion(new GuidIdConverter<ProjectChecklistId>());

        builder.Property(step => step.Name).HasMaxLength(ProjectChecklistStep.NameMaxLength).IsRequired();
        builder.Property(step => step.DeletedBy).HasMaxLength(100);

        // Das Dokument gehört zum Modul Dokumente (anderes Schema): nur die Id, bewusst ohne
        // Fremdschlüssel. Die alte Nummer (text_document_legacy_id) bleibt daneben erhalten.
        builder.Property(step => step.TextDocumentId);

        builder.Ignore(step => step.DomainEvents);

        // Bewusst kein Löschfilter: gelöschte Punkte werden mit ihrer Checkliste geladen.

        // Schlüssel des Altsystems (intChecklistDID): je Checkliste eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(ChecklistIdProperty, nameof(ProjectChecklistStep.LegacyId))
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
