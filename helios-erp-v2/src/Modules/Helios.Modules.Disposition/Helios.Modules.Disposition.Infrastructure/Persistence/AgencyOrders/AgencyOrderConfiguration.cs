using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Disposition.Infrastructure.Persistence.AgencyOrders;

// Tabelle disposition.agency_orders (Entwurf Disposition 3.2). Gelöschte Zeilen und Zeilen anderer
// Mandanten blendet der Abfragefilter des Kontexts aus (HeliosDbContext); Namen in snake_case.
// Verweise auf Agentur, Bereich und Benutzer ohne Fremdschlüssel: Sie gehören anderen Modulen.

internal sealed class AgencyOrderConfiguration : IEntityTypeConfiguration<AgencyOrder>
{
    public const string TableName = "agency_orders";

    public void Configure(EntityTypeBuilder<AgencyOrder> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_agency_orders_status", "status IN (1, 9, 54)"));

        builder.HasKey(order => order.Id);
        builder.Property(order => order.Id).IsGuidId();
        builder.Property(order => order.Version).IsRowVersionToken();

        // Zähler der Änderungen am Aggregat: Er schreibt die Zeile der Bestellung auch dann, wenn sich
        // nur ein Arbeitspapier ändert, und wechselt so die Versionsmarke (xmin).
        builder.Property(order => order.Revision).IsRequired();

        builder.Property(order => order.AgencyId).IsRequired();
        builder.Property(order => order.Date).HasColumnName("order_date").IsRequired();
        builder.Property(order => order.DepartmentId).IsRequired();
        builder.Property(order => order.Status).IsRequired();
        builder.Property(order => order.SentAt);
        builder.Property(order => order.SentByUserId);
        builder.Property(order => order.SendNote).HasMaxLength(AgencyOrder.SendNoteMaxLength).IsRequired();
        builder.Property(order => order.Remarks).HasMaxLength(AgencyOrder.RemarksMaxLength).IsRequired();
        builder.Property(order => order.LegacyId);

        builder.Property(order => order.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(order => order.ModifiedBy).HasMaxLength(100);
        builder.Property(order => order.DeletedBy).HasMaxLength(100);

        builder.Ignore(order => order.DomainEvents);
        builder.Ignore(order => order.IsSent);

        builder.HasMany(order => order.Papers)
            .WithOne()
            .HasForeignKey(AgencyOrderPaperConfiguration.AgencyOrderIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        // Die Arbeitspapiere gehören zum Aggregat und werden immer mitgeladen.
        builder.Navigation(order => order.Papers)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Je Agentur, Tag und Bereich höchstens eine nicht gelöschte Bestellung (das Original prüfte
        // ohne Bereich und zählte gelöschte Zeilen mit, F-07).
        builder.HasIndex(order => new { order.TenantId, order.AgencyId, order.Date, order.DepartmentId })
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Die Liste der Maske liest die Bestellungen eines Tages und Bereichs.
        builder.HasIndex(order => new { order.TenantId, order.Date, order.DepartmentId });

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für übernommene Zeilen gesetzt.
        builder.HasIndex(order => new { order.TenantId, order.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
