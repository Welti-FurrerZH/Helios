using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.OfferCalculations;

/// <summary>
/// Tabellen <c>offer_carriers</c> (Angaben, Versionsmarke des Verkehrsträgers) und
/// <c>offer_carrier_totals</c> (Summen und Handwert der Kalkulation, eigene Zeile, damit eine
/// Änderung an der Kalkulation das Formular des Verkehrsträgers nicht veralten lässt).
/// </summary>
internal sealed class OfferCarrierConfiguration : IEntityTypeConfiguration<OfferCarrier>
{
    /// <summary>Fremdschlüssel der Summen auf den Verkehrsträger.</summary>
    public const string TotalsCarrierIdProperty = "CarrierId";

    public void Configure(EntityTypeBuilder<OfferCarrier> builder)
    {
        builder.ToTable("offer_carriers", table =>
        {
            table.HasCheckConstraint("ck_offer_carriers_sort_order", "sort_order >= 0");
            table.HasCheckConstraint("ck_offer_carriers_carrier_type_number", "carrier_type_number >= 0");
            table.HasCheckConstraint(
                "ck_offer_carriers_counts",
                "collis_count >= 0 AND liftvan_count >= 0 AND skybox_count >= 0");
        });

        builder.HasKey(carrier => carrier.Id);
        builder.Property(carrier => carrier.Id).IsGuidId();
        builder.Property(carrier => carrier.Version).IsRowVersionToken();
        builder.Property(carrier => carrier.OfferId).HasConversion(new GuidIdConverter<OfferId>()).IsRequired();

        builder.Property(carrier => carrier.Description).HasMaxLength(OfferCalculationLimits.CarrierDescriptionMaxLength).IsRequired();
        foreach (var name in new[]
                 {
                     nameof(OfferCarrier.Duration), nameof(OfferCarrier.Airline), nameof(OfferCarrier.ShipName),
                     nameof(OfferCarrier.Awb), nameof(OfferCarrier.BillOfLadingNo), nameof(OfferCarrier.SealNo),
                     nameof(OfferCarrier.ContainerNo), nameof(OfferCarrier.EtsCity), nameof(OfferCarrier.EtaCity),
                     nameof(OfferCarrier.ChargeableWeightText), nameof(OfferCarrier.MotorVehicleText),
                 })
        {
            builder.Property<string>(name).HasMaxLength(OfferCalculationLimits.TextMaxLength).IsRequired();
        }

        foreach (var name in new[]
                 {
                     nameof(OfferCarrier.VolumeM3), nameof(OfferCarrier.VolumeCuft), nameof(OfferCarrier.WeightCuft),
                     nameof(OfferCarrier.WeightKg), nameof(OfferCarrier.WeightLbs),
                 })
        {
            builder.Property<decimal>(name).HasPrecision(10, 2);
        }

        builder.Property(carrier => carrier.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(carrier => carrier.ModifiedBy).HasMaxLength(100);
        builder.Property(carrier => carrier.DeletedBy).HasMaxLength(100);

        builder.Ignore(carrier => carrier.Lines);
        builder.Ignore(carrier => carrier.CostAmount);
        builder.Ignore(carrier => carrier.MarginPercent);
        builder.Ignore(carrier => carrier.MarginAmount);
        builder.Ignore(carrier => carrier.SalesAmount);
        builder.Ignore(carrier => carrier.ExtrasSalesAmount);
        builder.Ignore(carrier => carrier.VatAmount);
        builder.Ignore(carrier => carrier.IsCalculationLocked);
        builder.Ignore(carrier => carrier.ApprovalAmount);
        builder.Ignore(carrier => carrier.DomainEvents);

        builder.OwnsOne(carrier => carrier.Totals, totals =>
        {
            totals.ToTable("offer_carrier_totals");
            totals.Property<OfferCarrierId>(TotalsCarrierIdProperty).HasConversion(new GuidIdConverter<OfferCarrierId>());
            totals.WithOwner().HasForeignKey(TotalsCarrierIdProperty);
            totals.HasKey(TotalsCarrierIdProperty);
            totals.Property(entry => entry.MarginOverrideKind).HasConversion<int>();
            totals.Property(entry => entry.MarginOverrideValue).HasPrecision(18, 2);
            totals.Property(entry => entry.CostAmountForeign).HasPrecision(18, 2);
            totals.Property(entry => entry.CostAmount).HasPrecision(18, 2);
            totals.Property(entry => entry.MarginPercent).HasPrecision(18, 2);
            totals.Property(entry => entry.MarginAmount).HasPrecision(18, 2);
            totals.Property(entry => entry.SalesAmount).HasPrecision(18, 2);
            totals.Property(entry => entry.ExtrasSalesAmount).HasPrecision(18, 2);
            totals.Property(entry => entry.VatAmount).HasPrecision(18, 2);

            // Jede Änderung an der Kalkulation zählt den Wert hoch; zwei gleichzeitige Änderungen
            // derselben Kalkulation ergeben beim Speichern einen Konflikt statt einer verlorenen Änderung.
            totals.Property(entry => entry.Revision).IsConcurrencyToken();
        });
        builder.Navigation(carrier => carrier.Totals).IsRequired();

        builder.HasMany(carrier => carrier.AllLines)
            .WithOne()
            .HasForeignKey(OfferCalculationLineConfiguration.CarrierIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Zeilen gehören zum Aggregat und werden immer mitgeladen.
        builder.Navigation(carrier => carrier.AllLines)
            .HasField("_lines")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Die Verkehrsträger einer Offerte, nicht gelöschte.
        builder.HasIndex(carrier => new { carrier.TenantId, carrier.OfferId, carrier.SortOrder })
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(carrier => new { carrier.TenantId, carrier.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

/// <summary>Tabellen <c>offer_calculation_lines</c> und <c>offer_calculation_line_stages</c>.</summary>
internal sealed class OfferCalculationLineConfiguration : IEntityTypeConfiguration<OfferCalculationLine>
{
    /// <summary>Fremdschlüssel auf den Verkehrsträger; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string CarrierIdProperty = "CarrierId";

    /// <summary>Fremdschlüssel der Zuordnung zu Etappen auf die Zeile.</summary>
    public const string StageLineIdProperty = "LineId";

    public void Configure(EntityTypeBuilder<OfferCalculationLine> builder)
    {
        builder.ToTable("offer_calculation_lines", table =>
            table.HasCheckConstraint("ck_offer_calculation_lines_kind", "kind IN (0, 1, 2)"));

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).IsGuidId();
        builder.Property(line => line.Version).IsRowVersionToken();
        builder.Property<OfferCarrierId>(CarrierIdProperty).HasConversion(new GuidIdConverter<OfferCarrierId>());
        builder.Property(line => line.TemplateLineId).HasConversion(new GuidIdConverter<CalculationTemplateLineId>());
        builder.Property(line => line.Kind).HasConversion<int>();
        builder.Property(line => line.CostSource).HasConversion<int>();

        builder.Property(line => line.Description).HasMaxLength(OfferCalculationLine.DescriptionMaxLength).IsRequired();
        builder.Property(line => line.CalcCode).HasMaxLength(OfferCalculationLine.CalcCodeMaxLength).IsRequired();

        builder.Property(line => line.ExchangeRate).HasPrecision(18, OfferCalculationLimits.RateDecimals);
        builder.Property(line => line.Quantity).HasPrecision(10, 2);
        builder.Property(line => line.ActualQuantity).HasPrecision(10, 2);
        builder.Property(line => line.PriceForeign).HasPrecision(18, OfferCostCalculator.PriceDecimals);
        builder.Property(line => line.Price).HasPrecision(18, OfferCostCalculator.PriceDecimals);
        builder.Property(line => line.SalesPrice).HasPrecision(18, OfferCostCalculator.PriceDecimals);
        builder.Property(line => line.AmountForeign).HasPrecision(18, 2);
        builder.Property(line => line.Amount).HasPrecision(18, 2);
        builder.Property(line => line.MarginPercent).HasPrecision(18, 2);
        builder.Property(line => line.MarginAmount).HasPrecision(18, 2);
        builder.Property(line => line.SalesAmount).HasPrecision(18, 2);
        builder.Property(line => line.VatRatePercent).HasPrecision(9, 4);
        builder.Property(line => line.VatAmount).HasPrecision(18, 2);
        builder.Property(line => line.ActualAmount).HasPrecision(18, 2);

        builder.Property(line => line.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(line => line.ModifiedBy).HasMaxLength(100);
        builder.Property(line => line.DeletedBy).HasMaxLength(100);

        builder.Ignore(line => line.IsPriceLocked);
        builder.Ignore(line => line.DomainEvents);

        // Welche Etappen eine Zeile mit Betrag aus den Positionen füllen (ersetzt strSupplier).
        builder.OwnsMany(line => line.Stages, stages =>
        {
            stages.ToTable("offer_calculation_line_stages");
            stages.Property<OfferCalculationLineId>(StageLineIdProperty).HasConversion(new GuidIdConverter<OfferCalculationLineId>());
            stages.WithOwner().HasForeignKey(StageLineIdProperty);
            stages.Property(stage => stage.StageId).HasConversion(new GuidIdConverter<OfferStageId>());
            stages.HasKey(StageLineIdProperty, nameof(OfferCalculationLineStage.StageId));
            stages.HasIndex(stage => stage.StageId);
        });
        builder.Navigation(line => line.Stages).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Gelöschte Zeilen bleiben als Historie in der Tabelle, werden aber nicht geladen.
        builder.HasQueryFilter(line => !line.IsDeleted);

        builder.HasIndex(CarrierIdProperty, nameof(OfferCalculationLine.SortOrder));

        // Schlüssel des Altsystems: je Verkehrsträger eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(CarrierIdProperty, nameof(OfferCalculationLine.LegacyId))
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
