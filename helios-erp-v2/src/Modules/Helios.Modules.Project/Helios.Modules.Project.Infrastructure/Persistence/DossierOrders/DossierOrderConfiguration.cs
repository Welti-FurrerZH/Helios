using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Project.Infrastructure.Persistence.DossierOrders;

/// <summary>Tabelle <c>project.dossier_orders</c> (Entwurf «Dossier», 3.3 und 3.7).</summary>
internal sealed class DossierOrderConfiguration : IEntityTypeConfiguration<DossierOrder>
{
    public const string TableName = "dossier_orders";

    public void Configure(EntityTypeBuilder<DossierOrder> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_dossier_orders_order", "order_id IS NOT NULL OR order_legacy_id IS NOT NULL"));

        builder.HasKey(link => link.Id);
        builder.Property(link => link.Id).IsGuidId();
        builder.Property(link => link.Version).IsRowVersionToken();

        builder.Property(link => link.DossierId).HasConversion(new GuidIdConverter<DossierId>()).IsRequired();

        // Der Auftrag gehört zum Modul Aufträge (Schema orders): bewusst ohne Fremdschlüssel
        // (Entwurf 3.8). Die Checkliste liegt im selben Schema, aber ebenfalls ohne Fremdschlüssel:
        // gelöschte Checklisten bleiben lesbar.
        builder.Property(link => link.OrderId);
        builder.Property(link => link.OrderLegacyId);
        builder.Property(link => link.ChecklistId);

        builder.Property(link => link.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(link => link.ModifiedBy).HasMaxLength(100);
        builder.Property(link => link.DeletedBy).HasMaxLength(100);

        builder.Ignore(link => link.DomainEvents);
        builder.Ignore(link => link.IsOrderMissing);

        // Ein Dossier wird nie hart gelöscht; seine Verknüpfungen bleiben als Historie.
        builder.HasOne<Dossier>()
            .WithMany()
            .HasForeignKey(link => link.DossierId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Schritte einer Auftrags-Checkliste verweisen auf ihre Verknüpfung (project.dossier_steps,
        // Spalte dossier_order_id; die Tabelle der Schritte gehört dem Paket «Checkliste und
        // Schritte»). Ohne Kaskade: Gelöscht wird nur logisch, die Schritte bleiben als Historie.
        builder.HasMany<DossierStep>()
            .WithOne()
            .HasForeignKey(step => step.DossierOrderId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Ein Auftrag liegt in genau einem Dossier (Entwurf 3.7).
        builder.HasIndex(link => new { link.TenantId, link.OrderId })
            .IsUnique()
            .HasFilter("is_deleted = false AND order_id IS NOT NULL")
            .HasDatabaseName("ux_dossier_orders_order");

        // Auftragsliste des Dossiers.
        builder.HasIndex(link => new { link.TenantId, link.DossierId });

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für übernommene Zeilen gesetzt.
        builder.HasIndex(link => new { link.TenantId, link.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Nachtrag der Aufträge in der Übernahme (dossier-links): alte Nummer → Verknüpfung.
        builder.HasIndex(link => new { link.TenantId, link.OrderLegacyId })
            .HasFilter("order_legacy_id IS NOT NULL");
    }
}
