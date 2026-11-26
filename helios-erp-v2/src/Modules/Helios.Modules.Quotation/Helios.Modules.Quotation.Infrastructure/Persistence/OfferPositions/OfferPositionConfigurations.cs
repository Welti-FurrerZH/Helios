using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.OfferPositions;

/// <summary>Tabelle <c>quotation.offer_positions</c> (Altsystem <c>tblQuotationDetail</c>).</summary>
internal sealed class OfferPositionConfiguration : IEntityTypeConfiguration<OfferPosition>
{
    public void Configure(EntityTypeBuilder<OfferPosition> builder)
    {
        builder.ToTable("offer_positions", table =>
            table.HasCheckConstraint("ck_offer_positions_kind", "kind IN (0, 1, 2, 3, 4, 6, 7, 31)"));

        builder.HasKey(position => position.Id);
        builder.Property(position => position.Id).IsGuidId();
        builder.Property(position => position.Version).IsRowVersionToken();

        builder.Property(position => position.ItemNumber).HasMaxLength(OfferPosition.ItemNumberMaxLength).IsRequired();
        builder.Property(position => position.ItemName).HasMaxLength(OfferPosition.ItemNameMaxLength).IsRequired();

        builder.Property(position => position.Period).HasPrecision(10, 2);
        builder.Property(position => position.Quantity).HasPrecision(10, 2);
        builder.Property(position => position.UnitPrice).HasPrecision(18, 2);
        builder.Property(position => position.UnitPriceForeign).HasPrecision(18, 2);
        builder.Property(position => position.DiscountPercent).HasPrecision(5, 2);
        builder.Property(position => position.NetAmount).HasPrecision(18, 2);
        builder.Property(position => position.DiscountAmount).HasPrecision(18, 2);
        builder.Property(position => position.TotalAmount).HasPrecision(18, 2);
        builder.Property(position => position.NetAmountForeign).HasPrecision(18, 2);
        builder.Property(position => position.DiscountAmountForeign).HasPrecision(18, 2);
        builder.Property(position => position.TotalAmountForeign).HasPrecision(18, 2);

        builder.Property(position => position.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(position => position.ModifiedBy).HasMaxLength(100);
        builder.Property(position => position.DeletedBy).HasMaxLength(100);

        builder.Ignore(position => position.UsesFactor);
        builder.Ignore(position => position.DomainEvents);

        // Positionen einer Offerte (Liste, Rechnung) und einer Etappe (Unterreiter, Kopie, Löschen).
        builder.HasIndex(position => new { position.TenantId, position.OfferId, position.StageId })
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für übernommene Zeilen gesetzt.
        builder.HasIndex(position => new { position.TenantId, position.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

/// <summary>Tabelle <c>quotation.offer_totals</c>: eine Zeile je Offerte; der Schlüssel ist die Id der Offerte.</summary>
internal sealed class OfferTotalsConfiguration : IEntityTypeConfiguration<OfferTotals>
{
    /// <summary>Fremdschlüssel der MwSt.-Zeilen auf die Summen; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string OfferIdProperty = "OfferId";

    public void Configure(EntityTypeBuilder<OfferTotals> builder)
    {
        builder.ToTable("offer_totals");

        builder.HasKey(totals => totals.Id);
        builder.Property(totals => totals.Id).IsGuidId().HasColumnName("offer_id");
        builder.Property(totals => totals.Version).IsRowVersionToken();

        builder.Property(totals => totals.SubtotalAmount).HasPrecision(18, 2);
        builder.Property(totals => totals.DiscountAmount).HasPrecision(18, 2);
        builder.Property(totals => totals.TotalExclVat).HasPrecision(18, 2);
        builder.Property(totals => totals.VatAmount).HasPrecision(18, 2);
        builder.Property(totals => totals.TotalInclVat).HasPrecision(18, 2);
        builder.Property(totals => totals.SubtotalForeign).HasPrecision(18, 2);
        builder.Property(totals => totals.DiscountForeign).HasPrecision(18, 2);
        builder.Property(totals => totals.TotalExclVatForeign).HasPrecision(18, 2);
        builder.Property(totals => totals.OptionTotalAmount).HasPrecision(18, 2);
        builder.Property(totals => totals.OptionTotalForeign).HasPrecision(18, 2);
        builder.Property(totals => totals.CalculatedExchangeRate).HasPrecision(10, 4);
        builder.Property(totals => totals.CalculatedDiscountPercent).HasPrecision(5, 2);

        // uuid[]: die MwSt.-Codes ohne Satz am Offertdatum (Meldung, Register A-022).
        builder.Property(totals => totals.VatCodesWithoutRate).IsRequired();

        builder.Property(totals => totals.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(totals => totals.ModifiedBy).HasMaxLength(100);
        builder.Property(totals => totals.DeletedBy).HasMaxLength(100);

        builder.Ignore(totals => totals.OfferId);
        builder.Ignore(totals => totals.HasCalculation);
        builder.Ignore(totals => totals.DomainEvents);

        // Abgeleitete Zeilen: Eine Rechnung ersetzt sie; entfernte Zeilen werden gelöscht, nicht weich gelöscht.
        builder.HasMany(totals => totals.VatTotals)
            .WithOne()
            .HasForeignKey(OfferIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        // Die MwSt.-Zeilen gehören zu den Summen und werden immer mitgeladen.
        builder.Navigation(totals => totals.VatTotals)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();
    }
}

/// <summary>Tabelle <c>quotation.offer_vat_totals</c>: MwSt. je Code einer Offerte; bei jeder Rechnung ersetzt.</summary>
internal sealed class OfferVatTotalConfiguration : IEntityTypeConfiguration<OfferVatTotal>
{
    public void Configure(EntityTypeBuilder<OfferVatTotal> builder)
    {
        builder.ToTable("offer_vat_totals");

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property<OfferTotalsId>(OfferTotalsConfiguration.OfferIdProperty).HasConversion(new GuidIdConverter<OfferTotalsId>());

        builder.Property(line => line.RatePercent).HasPrecision(5, 2);
        builder.Property(line => line.BaseAmount).HasPrecision(18, 2);
        builder.Property(line => line.VatAmount).HasPrecision(18, 2);

        // Kein eindeutiger Index auf (Offerte, Code): Eine Rechnung löscht und schreibt die Zeilen im selben Zug.
        builder.HasIndex(OfferTotalsConfiguration.OfferIdProperty);
    }
}
