using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Project.Infrastructure.Persistence.Dossiers;

/// <summary>Tabelle <c>project.dossiers</c> (Entwurf «Dossier» 3.2 und 3.7).</summary>
internal sealed class DossierConfiguration : IEntityTypeConfiguration<Dossier>
{
    public const string TableName = "dossiers";

    public void Configure(EntityTypeBuilder<Dossier> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_dossiers_number", "number IS NULL OR number > 0"));

        builder.HasKey(dossier => dossier.Id);
        builder.Property(dossier => dossier.Id).IsGuidId();
        builder.Property(dossier => dossier.Version).IsRowVersionToken();

        builder.Property(dossier => dossier.Number);
        builder.Property(dossier => dossier.IsNumberAmbiguous).IsRequired();

        // Bereich, Sparte, Kunde, Benutzer und Offerte gehören zu anderen Modulen (andere Schemas):
        // bewusst ohne Fremdschlüssel (Entwurf 3.8). Die Checkliste liegt im selben Schema, aber
        // ebenfalls ohne Fremdschlüssel: gelöschte Checklisten bleiben lesbar.
        builder.Property(dossier => dossier.DepartmentId).IsRequired();
        builder.Property(dossier => dossier.BranchId);
        builder.Property(dossier => dossier.CustomerId);
        builder.Property(dossier => dossier.ResponsibleUserId);
        builder.Property(dossier => dossier.ConsultantUserId);
        builder.Property(dossier => dossier.SalesUserId);
        builder.Property(dossier => dossier.QuotationId);
        builder.Property(dossier => dossier.ChecklistId);

        builder.Property(dossier => dossier.CustomerName).HasMaxLength(Dossier.CustomerNameMaxLength).IsRequired();
        builder.Property(dossier => dossier.CustomerNumber);
        builder.Property(dossier => dossier.Name1).HasMaxLength(Dossier.NameMaxLength).IsRequired();
        builder.Property(dossier => dossier.Name2).HasMaxLength(Dossier.NameMaxLength).IsRequired();
        builder.Property(dossier => dossier.Name3).HasMaxLength(Dossier.NameMaxLength).IsRequired();
        builder.Property(dossier => dossier.QuotationNumber).HasMaxLength(Dossier.QuotationNumberMaxLength).IsRequired();

        builder.Property(dossier => dossier.CreatedOn).IsRequired();
        builder.Property(dossier => dossier.OrderDate);
        builder.Property(dossier => dossier.ClosingDate);

        builder.Property(dossier => dossier.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(dossier => dossier.ModifiedBy).HasMaxLength(100);
        builder.Property(dossier => dossier.DeletedBy).HasMaxLength(100);

        builder.Ignore(dossier => dossier.DomainEvents);

        // Die Nummer ist je Mandant eindeutig (Entwurf 3.6, A-Dos-01). Ausgenommen: Altdaten ohne
        // Nummer, gelöschte Dossiers und die übernommenen Doppel (is_number_ambiguous).
        builder.HasIndex(dossier => new { dossier.TenantId, dossier.Number })
            .IsUnique()
            .HasFilter("number IS NOT NULL AND is_deleted = false AND is_number_ambiguous = false");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für übernommene Zeilen gesetzt.
        builder.HasIndex(dossier => new { dossier.TenantId, dossier.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Suche: Bereich, «Aktiv», «nur offene».
        builder.HasIndex(dossier => new { dossier.TenantId, dossier.DepartmentId, dossier.IsActive, dossier.ClosingDate });

        // Suche nach Kunde und Sachbearbeiter; «Dossier zur Offerte» (Vertrag 2.3, P-8).
        builder.HasIndex(dossier => new { dossier.TenantId, dossier.CustomerId });
        builder.HasIndex(dossier => new { dossier.TenantId, dossier.QuotationId });
        builder.HasIndex(dossier => new { dossier.TenantId, dossier.ResponsibleUserId });
    }
}
