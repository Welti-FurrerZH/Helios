using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.OfferMailing;

// Tabelle des Nachfassens (Paket 5): quotation.offer_follow_ups, Ausgang und Protokoll. Gelöschte
// Zeilen und Zeilen anderer Mandanten blendet der Abfragefilter des Kontexts aus (HeliosDbContext);
// Namen in snake_case. Verweise auf Offerten ohne Fremdschlüssel, wie im übrigen Modul.

internal sealed class OfferFollowUpConfiguration : IEntityTypeConfiguration<OfferFollowUp>
{
    public const string TableName = "offer_follow_ups";

    public void Configure(EntityTypeBuilder<OfferFollowUp> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_offer_follow_ups_discount_percent", "discount_percent >= 0 AND discount_percent <= 100");
            table.HasCheckConstraint("ck_offer_follow_ups_attempts", "attempts >= 0");
        });

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).IsGuidId();
        builder.Property(entry => entry.Version).IsRowVersionToken();

        builder.Property(entry => entry.SourceOfferId).HasConversion(new GuidIdConverter<OfferId>());
        builder.Property(entry => entry.CopyOfferId).HasConversion(new GuidIdConverter<OfferId>());
        builder.Property(entry => entry.SourceNumber).HasMaxLength(OfferFollowUp.NumberMaxLength).IsRequired();
        builder.Property(entry => entry.CopyNumber).HasMaxLength(OfferFollowUp.NumberMaxLength).IsRequired();
        builder.Property(entry => entry.DiscountPercent).HasPrecision(5, 2);
        builder.Property(entry => entry.Language).HasMaxLength(OfferFollowUp.LanguageMaxLength).IsRequired();

        builder.Property(entry => entry.Sender).HasMaxLength(OfferFollowUp.AddressMaxLength).IsRequired();
        builder.Property(entry => entry.ReplyTo).HasMaxLength(OfferFollowUp.AddressMaxLength);
        builder.Property(entry => entry.Recipient).HasMaxLength(OfferFollowUp.AddressMaxLength).IsRequired();
        builder.Property(entry => entry.Subject).HasMaxLength(OfferFollowUp.SubjectMaxLength).IsRequired();
        builder.Property(entry => entry.Body).HasMaxLength(OfferFollowUp.BodyMaxLength).IsRequired();

        // Gespeichert wird der Name des Status, nicht seine Zahl.
        builder.Property(entry => entry.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(entry => entry.LastError).HasMaxLength(OfferFollowUp.MessageMaxLength).IsRequired();
        builder.Property(entry => entry.Warnings).HasMaxLength(OfferFollowUp.MessageMaxLength).IsRequired();

        builder.Property(entry => entry.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(entry => entry.ModifiedBy).HasMaxLength(100);
        builder.Property(entry => entry.DeletedBy).HasMaxLength(100);

        builder.Ignore(entry => entry.DomainEvents);
        builder.Ignore(entry => entry.CanSend);

        builder.HasIndex(entry => new { entry.TenantId, entry.SourceOfferId });
        builder.HasIndex(entry => new { entry.TenantId, entry.CopyOfferId });
        builder.HasIndex(entry => new { entry.TenantId, entry.Status }).HasFilter("is_deleted = false");
    }
}
