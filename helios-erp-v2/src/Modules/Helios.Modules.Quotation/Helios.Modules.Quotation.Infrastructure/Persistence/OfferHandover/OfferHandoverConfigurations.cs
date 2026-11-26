using Helios.Modules.Quotation.Domain.OfferHandover;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.OfferHandover;

/// <summary>
/// Tabelle <c>quotation.offer_order_links</c> (Paket 7): welche Aufträge aus einer Offerte
/// entstanden sind. Je Offerte und Auftrag höchstens eine nicht gelöschte Zeile; aufgehobene
/// Verknüpfungen bleiben weich gelöscht stehen.
/// </summary>
internal sealed class OfferOrderLinkConfiguration : IEntityTypeConfiguration<OfferOrderLink>
{
    public const string TableName = "offer_order_links";

    public void Configure(EntityTypeBuilder<OfferOrderLink> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(link => link.Id);
        builder.Property(link => link.Id).IsGuidId();
        builder.Property(link => link.Version).IsRowVersionToken();
        builder.Property(link => link.OfferId).HasConversion(new GuidIdConverter<OfferId>()).IsRequired();
        builder.Property(link => link.OrderId).IsRequired();
        builder.Property(link => link.LinkedAt).IsRequired();

        builder.Property(link => link.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(link => link.ModifiedBy).HasMaxLength(100);
        builder.Property(link => link.DeletedBy).HasMaxLength(100);

        builder.Ignore(link => link.DomainEvents);

        // Zwei gleichzeitige Meldungen desselben Auftrags: Die Datenbank lässt nur eine Zeile zu.
        builder.HasIndex(link => new { link.TenantId, link.OfferId, link.OrderId })
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Abgleich und Anzeige «Aufträge zu dieser Offerte» vom Auftrag her.
        builder.HasIndex(link => new { link.TenantId, link.OrderId }).HasFilter("is_deleted = false");
    }
}
