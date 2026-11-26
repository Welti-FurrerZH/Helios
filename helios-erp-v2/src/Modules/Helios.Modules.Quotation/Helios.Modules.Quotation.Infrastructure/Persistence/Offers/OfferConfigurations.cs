using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Offers;

// Tabellen der Offerte (Paket 1): quotation.offers, offer_stages, offer_stage_addresses,
// offer_events, offer_number_counters. Gelöschte Zeilen und Zeilen anderer Mandanten blendet der
// Abfragefilter des Kontexts aus (HeliosDbContext); Namen in snake_case.

internal sealed class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> builder)
    {
        builder.ToTable("offers", table =>
        {
            table.HasCheckConstraint("ck_offers_discount_percent", "discount_percent >= 0 AND discount_percent <= 100");
            table.HasCheckConstraint("ck_offers_exchange_rate", "exchange_rate > 0");
            table.HasCheckConstraint("ck_offers_language", "language IN ('de', 'fr', 'it', 'en')");
        });

        builder.HasKey(offer => offer.Id);
        builder.Property(offer => offer.Id).IsGuidId();
        builder.Property(offer => offer.Version).IsRowVersionToken();

        builder.Property(offer => offer.Number).HasMaxLength(Offer.NumberMaxLength).IsRequired();
        builder.Property(offer => offer.Title).HasMaxLength(Offer.TitleMaxLength).IsRequired();
        builder.Property(offer => offer.DeclineText).HasMaxLength(Offer.DeclineTextMaxLength).IsRequired();
        builder.Property(offer => offer.ContactPerson1).HasMaxLength(Offer.ContactPersonMaxLength).IsRequired();
        builder.Property(offer => offer.ContactPerson2).HasMaxLength(Offer.ContactPersonMaxLength).IsRequired();
        builder.Property(offer => offer.ContactPhone1).HasMaxLength(Offer.ContactPhoneMaxLength).IsRequired();
        builder.Property(offer => offer.ContactPhone2).HasMaxLength(Offer.ContactPhoneMaxLength).IsRequired();
        builder.Property(offer => offer.ContactMobile).HasMaxLength(Offer.ContactPhoneMaxLength).IsRequired();
        builder.Property(offer => offer.ContactFax).HasMaxLength(Offer.ContactPhoneMaxLength).IsRequired();
        builder.Property(offer => offer.ContactEmail).HasMaxLength(Offer.ContactEmailMaxLength).IsRequired();
        builder.Property(offer => offer.Reference).HasMaxLength(Offer.ReferenceMaxLength).IsRequired();
        builder.Property(offer => offer.VolumeText).HasMaxLength(Offer.LongTextMaxLength).IsRequired();
        builder.Property(offer => offer.ObjectText).HasMaxLength(Offer.LongTextMaxLength).IsRequired();
        builder.Property(offer => offer.Language).HasMaxLength(2).IsRequired();

        builder.Property(offer => offer.ExchangeRate).HasPrecision(10, Offer.ExchangeRateDecimals);
        builder.Property(offer => offer.FlatTotal).HasPrecision(18, Offer.AmountDecimals);
        builder.Property(offer => offer.FlatTotalForeign).HasPrecision(18, Offer.AmountDecimals);
        builder.Property(offer => offer.DiscountPercent).HasPrecision(5, 2);

        builder.Property(offer => offer.IntroText).HasMaxLength(Offer.RichTextMaxLength).IsRequired();
        builder.Property(offer => offer.OurServicesText).HasMaxLength(Offer.RichTextMaxLength).IsRequired();
        builder.Property(offer => offer.YourServicesText).HasMaxLength(Offer.RichTextMaxLength).IsRequired();
        builder.Property(offer => offer.SpecialText).HasMaxLength(Offer.RichTextMaxLength).IsRequired();
        builder.Property(offer => offer.RemarksText).HasMaxLength(Offer.RichTextMaxLength).IsRequired();
        builder.Property(offer => offer.ClosingText).HasMaxLength(Offer.RichTextMaxLength).IsRequired();
        builder.Property(offer => offer.FreightText).HasMaxLength(Offer.RichTextMaxLength).IsRequired();
        builder.Property(offer => offer.InternalNotes).HasMaxLength(Offer.InternalNotesMaxLength).IsRequired();

        builder.Property(offer => offer.FollowUpOfOfferId).HasConversion(new GuidIdConverter<OfferId>());

        builder.Property(offer => offer.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(offer => offer.ModifiedBy).HasMaxLength(100);
        builder.Property(offer => offer.DeletedBy).HasMaxLength(100);

        builder.Ignore(offer => offer.IsLocked);
        builder.Ignore(offer => offer.IsOrdered);
        builder.Ignore(offer => offer.DomainEvents);

        builder.HasMany(offer => offer.Stages)
            .WithOne()
            .HasForeignKey(stage => stage.OfferId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Etappen gehören zum Aggregat; das Repository lädt sie mit (kein AutoInclude, damit die
        // Suche ohne sie auskommt).
        builder.Navigation(offer => offer.Stages).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Offertnummer: je Mandant eindeutig unter den nicht gelöschten Offerten (Entwurf 3.8).
        builder.HasIndex(offer => new { offer.TenantId, offer.Number })
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für übernommene Zeilen gesetzt.
        builder.HasIndex(offer => new { offer.TenantId, offer.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Suche und Dashboard: nach Bereich und Datum, nach Kunde, Adresse und Sachbearbeiter.
        builder.HasIndex(offer => new { offer.TenantId, offer.DepartmentId, offer.OfferDate }).HasFilter("is_deleted = false");
        builder.HasIndex(offer => new { offer.TenantId, offer.OfferDate }).HasFilter("is_deleted = false");
        builder.HasIndex(offer => new { offer.TenantId, offer.AddressId }).HasFilter("address_id IS NOT NULL");
        builder.HasIndex(offer => new { offer.TenantId, offer.CustomerId }).HasFilter("customer_id IS NOT NULL");
        builder.HasIndex(offer => new { offer.TenantId, offer.ClerkUserId, offer.StatusNumber });

        // Nachfassen (Folge der Kopien, Löschverbot) und Löschsperre der Währung.
        builder.HasIndex(offer => new { offer.TenantId, offer.FollowUpOfOfferId }).HasFilter("follow_up_of_offer_id IS NOT NULL");
        builder.HasIndex(offer => new { offer.TenantId, offer.CurrencyId }).HasFilter("currency_id IS NOT NULL");
    }
}

internal sealed class OfferStageConfiguration : IEntityTypeConfiguration<OfferStage>
{
    public void Configure(EntityTypeBuilder<OfferStage> builder)
    {
        builder.ToTable("offer_stages");

        builder.HasKey(stage => stage.Id);
        builder.Property(stage => stage.Id).IsGuidId();
        builder.Property(stage => stage.OfferId).HasConversion(new GuidIdConverter<OfferId>());
        builder.Property(stage => stage.Version).IsRowVersionToken();

        builder.Property(stage => stage.Name).HasMaxLength(OfferStage.NameMaxLength).IsRequired();
        builder.Property(stage => stage.DescriptionText).HasMaxLength(OfferStage.DescriptionMaxLength).IsRequired();
        builder.Property(stage => stage.DateTimeText).HasMaxLength(OfferStage.DateTimeTextMaxLength).IsRequired();

        builder.Property(stage => stage.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(stage => stage.ModifiedBy).HasMaxLength(100);
        builder.Property(stage => stage.DeletedBy).HasMaxLength(100);

        builder.Ignore(stage => stage.DomainEvents);

        builder.HasMany(stage => stage.Addresses)
            .WithOne()
            .HasForeignKey(address => address.StageId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(stage => stage.Addresses).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Nummer der Etappe: je Offerte eindeutig unter den nicht gelöschten Etappen (Entwurf 3.8).
        builder.HasIndex(stage => new { stage.OfferId, stage.Number })
            .IsUnique()
            .HasFilter("is_deleted = false");

        builder.HasIndex(stage => new { stage.TenantId, stage.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class OfferStageAddressConfiguration : IEntityTypeConfiguration<OfferStageAddress>
{
    public void Configure(EntityTypeBuilder<OfferStageAddress> builder)
    {
        builder.ToTable("offer_stage_addresses");

        builder.HasKey(address => address.Id);
        builder.Property(address => address.Id).IsGuidId();
        builder.Property(address => address.StageId).HasConversion(new GuidIdConverter<OfferStageId>());
        builder.Property(address => address.Version).IsRowVersionToken();

        builder.Property(address => address.CompanyName).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.Name).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.FirstName).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.Street1).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.Street2).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.Zip).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.City).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.Phone1).HasMaxLength(OfferStageAddress.PhoneMaxLength).IsRequired();
        builder.Property(address => address.Phone2).HasMaxLength(OfferStageAddress.PhoneMaxLength).IsRequired();
        builder.Property(address => address.Mobile).HasMaxLength(OfferStageAddress.PhoneMaxLength).IsRequired();
        builder.Property(address => address.Floor).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.Distance).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.Elevator).HasMaxLength(OfferStageAddress.TextMaxLength).IsRequired();
        builder.Property(address => address.Remarks).HasMaxLength(OfferStageAddress.RemarksMaxLength).IsRequired();

        builder.Property(address => address.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(address => address.ModifiedBy).HasMaxLength(100);
        builder.Property(address => address.DeletedBy).HasMaxLength(100);

        builder.Ignore(address => address.DomainEvents);

        builder.HasIndex(address => new { address.StageId, address.SortOrder });

        builder.HasIndex(address => new { address.TenantId, address.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class OfferEventConfiguration : IEntityTypeConfiguration<OfferEvent>
{
    public void Configure(EntityTypeBuilder<OfferEvent> builder)
    {
        builder.ToTable("offer_events");

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).IsGuidId();
        builder.Property(entry => entry.OfferId).HasConversion(new GuidIdConverter<OfferId>());
        builder.Property(entry => entry.Version).IsRowVersionToken();

        // Gespeichert wird der Name der Art, nicht ihre Zahl.
        builder.Property(entry => entry.Kind).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(entry => entry.UserName).HasMaxLength(OfferEvent.UserNameMaxLength).IsRequired();
        builder.Property(entry => entry.Details).HasMaxLength(OfferEvent.DetailsMaxLength).IsRequired();

        builder.Property(entry => entry.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(entry => entry.ModifiedBy).HasMaxLength(100);
        builder.Property(entry => entry.DeletedBy).HasMaxLength(100);

        builder.Ignore(entry => entry.DomainEvents);

        builder.HasIndex(entry => new { entry.TenantId, entry.OfferId, entry.OccurredAt });
    }
}

internal sealed class OfferNumberCounterConfiguration : IEntityTypeConfiguration<OfferNumberCounter>
{
    public const string TableName = "offer_number_counters";

    public void Configure(EntityTypeBuilder<OfferNumberCounter> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(counter => new { counter.TenantId, counter.CounterName });
        builder.Property(counter => counter.TenantId).ValueGeneratedNever();
        builder.Property(counter => counter.CounterName).HasMaxLength(OfferNumbers.CounterNameMaxLength).IsRequired();
        builder.Property(counter => counter.LastNumber).IsRequired();
    }
}
