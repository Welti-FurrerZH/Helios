using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Disposition.Infrastructure.Persistence.AgencyOrders;

// Tabelle disposition.agency_order_papers (Entwurf Disposition 3.2): Unterzeilen der Bestellung.
// Auftrag und Etappe ohne Fremdschlüssel: Sie gehören dem Modul Auftrag.

internal sealed class AgencyOrderPaperConfiguration : IEntityTypeConfiguration<AgencyOrderPaper>
{
    public const string TableName = "agency_order_papers";

    /// <summary>Fremdschlüssel auf die Bestellung; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string AgencyOrderIdProperty = "AgencyOrderId";

    public void Configure(EntityTypeBuilder<AgencyOrderPaper> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(paper => paper.Id);
        builder.Property(paper => paper.Id).IsGuidId();
        builder.Property<AgencyOrderId>(AgencyOrderIdProperty).HasConversion(new GuidIdConverter<AgencyOrderId>());

        builder.Property(paper => paper.OrderId).IsRequired();
        builder.Property(paper => paper.TaskId).IsRequired();
        builder.Property(paper => paper.Label).HasMaxLength(AgencyOrderPaper.LabelMaxLength).IsRequired();
        builder.Property(paper => paper.IsIncluded).IsRequired();
        builder.Property(paper => paper.LegacyId);

        builder.Ignore(paper => paper.DomainEvents);

        // Je Bestellung höchstens ein Papier je Etappe.
        builder.HasIndex(AgencyOrderIdProperty, nameof(AgencyOrderPaper.TaskId)).IsUnique();

        // Die Übernahme sucht Papiere nach dem Schlüssel des Altsystems.
        builder.HasIndex(paper => paper.LegacyId).HasFilter("legacy_id IS NOT NULL");
    }
}
