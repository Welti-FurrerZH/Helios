using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>Verkehrsträger, Tabelle <c>orders.order_carriers</c> (Entwurf Auftrag 3.6).</summary>
internal sealed class OrderCarrierConfiguration : IEntityTypeConfiguration<OrderCarrier>
{
    public const string TableName = "order_carriers";

    public void Configure(EntityTypeBuilder<OrderCarrier> builder)
    {
        builder.ConfigureRow<OrderCarrier, OrderCarrierId>(TableName);

        builder.Property(carrier => carrier.OrderId).HasConversion(new GuidIdConverter<OrderEntryId>()).IsRequired();
        builder.Property(carrier => carrier.SortOrder).IsRequired();
        builder.Property(carrier => carrier.CarrierTypeNumber).IsRequired();
        builder.Property(carrier => carrier.ShippingAddressId);
        builder.Property(carrier => carrier.ShippingContactId);
        builder.Property(carrier => carrier.Duration).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.VolumeM3).IsQuantity();
        builder.Property(carrier => carrier.VolumeCuft).IsQuantity();
        builder.Property(carrier => carrier.WeightKg).IsQuantity();
        builder.Property(carrier => carrier.WeightLbs).IsQuantity();
        builder.Property(carrier => carrier.WeightCuft).IsQuantity();
        builder.Property(carrier => carrier.PieceCount).IsRequired();
        builder.Property(carrier => carrier.PickupDate);
        builder.Property(carrier => carrier.DeliveryDate);
        builder.Property(carrier => carrier.PackingDate);
        builder.Property(carrier => carrier.Airline).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.ShipName).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.Awb).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.BillOfLadingNo).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.SealNo).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.ContainerNo).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.EtsDate);
        builder.Property(carrier => carrier.EtsCity).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.EtaDate);
        builder.Property(carrier => carrier.EtaCity).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.ChargeableWeightText).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.MotorVehicleText).IsText(OrderCarrier.TextMaxLength);
        builder.Property(carrier => carrier.LiftvanCount).IsRequired();
        builder.Property(carrier => carrier.SkyboxCount).IsRequired();
        builder.Property(carrier => carrier.Description).IsText(OrderCarrier.DescriptionMaxLength);
        builder.Property(carrier => carrier.CurrencyId);
        builder.Property(carrier => carrier.AmountForeign).IsMoney();
        builder.Property(carrier => carrier.Amount).IsMoney();
        builder.Property(carrier => carrier.ProfitPercent).IsQuantity();
        builder.Property(carrier => carrier.ProfitAmount).IsMoney();
        builder.Property(carrier => carrier.SellPrice).IsMoney();
        builder.Property(carrier => carrier.SellAmount).IsMoney();
        builder.Property(carrier => carrier.VatCodeId);
        builder.Property(carrier => carrier.ActualQuantity).IsQuantity();
        builder.Property(carrier => carrier.ActualAmount).IsMoney();
        builder.Property(carrier => carrier.IsPrint).IsRequired();
        builder.Property(carrier => carrier.IsActive).IsRequired();
        builder.Property(carrier => carrier.IsApproved).IsRequired();
        builder.Property(carrier => carrier.SourceCarrierId).HasConversion(new GuidIdConverter<OrderCarrierId>());
        builder.Property(carrier => carrier.LegacyId);

        builder.Ignore(carrier => carrier.OrderedCalculationLines);

        builder.HasOne<OrderEntry>()
            .WithMany()
            .HasForeignKey(carrier => carrier.OrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderCarrier>()
            .WithMany()
            .HasForeignKey(carrier => carrier.SourceCarrierId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Die Kalkulationszeilen gehören zum Aggregat und werden immer mitgeladen.
        builder.HasMany(carrier => carrier.CalculationLines)
            .WithOne()
            .HasForeignKey(line => line.CarrierId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(carrier => carrier.CalculationLines)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        builder.HasIndex(carrier => new { carrier.TenantId, carrier.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(carrier => carrier.OrderId);
    }
}

/// <summary>Kalkulationszeile eines Verkehrsträgers, Tabelle <c>orders.order_carrier_calculation_lines</c>.</summary>
internal sealed class OrderCarrierCalculationLineConfiguration : IEntityTypeConfiguration<OrderCarrierCalculationLine>
{
    public const string TableName = "order_carrier_calculation_lines";

    public void Configure(EntityTypeBuilder<OrderCarrierCalculationLine> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).IsGuidId();
        builder.Property(line => line.CarrierId).HasConversion(new GuidIdConverter<OrderCarrierId>()).IsRequired();
        builder.Property(line => line.TenantId).IsRequired();

        builder.Property(line => line.Kind).IsRequired();
        builder.Property(line => line.TemplateLineId);
        builder.Property(line => line.SortOrder).IsRequired();
        builder.Property(line => line.Description).IsText(OrderCarrierCalculationLine.DescriptionMaxLength);
        builder.Property(line => line.AgentCustomerId);
        builder.Property(line => line.CurrencyId);
        builder.Property(line => line.ExchangeRate).IsRate();
        builder.Property(line => line.CalcCode).IsText(OrderCarrierCalculationLine.CalcCodeMaxLength);
        builder.Property(line => line.Quantity).IsQuantity();
        builder.Property(line => line.PriceForeign).HasPrecision(OrderValues.MoneyPrecision, OrderCarrierCalculationLine.PriceScale).IsRequired();
        builder.Property(line => line.AmountForeign).IsMoney();
        builder.Property(line => line.Price).HasPrecision(OrderValues.MoneyPrecision, OrderCarrierCalculationLine.PriceScale).IsRequired();
        builder.Property(line => line.Amount).IsMoney();
        builder.Property(line => line.MarginPercent).IsQuantity();
        builder.Property(line => line.MarginAmount).IsMoney();
        builder.Property(line => line.IsMarginPercentManual).IsRequired();
        builder.Property(line => line.IsMarginAmountManual).IsRequired();
        builder.Property(line => line.SalesPrice).HasPrecision(OrderValues.MoneyPrecision, OrderCarrierCalculationLine.PriceScale).IsRequired();
        builder.Property(line => line.SalesAmount).IsMoney();
        builder.Property(line => line.VatCodeId);
        builder.Property(line => line.VatRatePercent).IsQuantity();
        builder.Property(line => line.VatAmount).IsMoney();
        builder.Property(line => line.ActualQuantity).IsQuantity();
        builder.Property(line => line.ActualAmount).IsMoney();
        builder.Property(line => line.IsIncluded).IsRequired();
        builder.Property(line => line.CostSource).IsRequired();
        builder.Property(line => line.LegacyId);

        builder.Property(line => line.CreatedBy).HasMaxLength(OrderValues.AuditUserMaxLength).IsRequired();
        builder.Property(line => line.ModifiedBy).HasMaxLength(OrderValues.AuditUserMaxLength);

        builder.Ignore(line => line.DomainEvents);

        builder.HasIndex(line => new { line.TenantId, line.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);
    }
}

/// <summary>Schadenfall, Tabelle <c>orders.order_claims</c> (Entwurf Auftrag 3.6).</summary>
internal sealed class OrderClaimConfiguration : IEntityTypeConfiguration<OrderClaim>
{
    public const string TableName = "order_claims";

    public void Configure(EntityTypeBuilder<OrderClaim> builder)
    {
        builder.ConfigureRow<OrderClaim, OrderClaimId>(TableName);

        builder.Property(claim => claim.OrderId).HasConversion(new GuidIdConverter<OrderEntryId>()).IsRequired();
        builder.Property(claim => claim.InsuranceReferenceNo).IsText(OrderClaim.ReferenceMaxLength);
        builder.Property(claim => claim.ClaimTypeNumber).IsRequired();
        builder.Property(claim => claim.OriginatorNumber).IsRequired();
        builder.Property(claim => claim.InsuranceTypeNumber).IsRequired();
        builder.Property(claim => claim.FranchiseTypeNumber).IsRequired();
        builder.Property(claim => claim.CoverageTypeNumber).IsRequired();
        builder.Property(claim => claim.ClaimDate);
        builder.Property(claim => claim.InsuranceSum).IsMoney();
        builder.Property(claim => claim.ClaimAmount).IsMoney();
        builder.Property(claim => claim.Compensation).IsMoney();
        builder.Property(claim => claim.PaymentDate);
        builder.Property(claim => claim.ClaimPayment).IsMoney();
        builder.Property(claim => claim.StatusDate);
        builder.Property(claim => claim.StatusNumber).IsRequired();
        builder.Property(claim => claim.Description).IsText(OrderClaim.DescriptionMaxLength);
        builder.Property(claim => claim.LegacyId);

        builder.Ignore(claim => claim.OrderedJournal);

        builder.HasOne<OrderEntry>()
            .WithMany()
            .HasForeignKey(claim => claim.OrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Das Journal gehört zum Aggregat und wird immer mitgeladen.
        builder.HasMany(claim => claim.Journal)
            .WithOne()
            .HasForeignKey(entry => entry.ClaimId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(claim => claim.Journal)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        builder.HasIndex(claim => new { claim.TenantId, claim.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(claim => claim.OrderId);
    }
}

/// <summary>Journal eines Schadenfalls, Tabelle <c>orders.order_claim_journal</c> (R-40).</summary>
internal sealed class OrderClaimJournalEntryConfiguration : IEntityTypeConfiguration<OrderClaimJournalEntry>
{
    public const string TableName = "order_claim_journal";

    public void Configure(EntityTypeBuilder<OrderClaimJournalEntry> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).IsGuidId();
        builder.Property(entry => entry.ClaimId).HasConversion(new GuidIdConverter<OrderClaimId>()).IsRequired();
        builder.Property(entry => entry.TenantId).IsRequired();
        builder.Property(entry => entry.Sequence).IsRequired();
        builder.Property(entry => entry.StatusDate);
        builder.Property(entry => entry.StatusNumber).IsRequired();
        builder.Property(entry => entry.PaymentDate);
        builder.Property(entry => entry.ClaimPayment).IsMoney();
        builder.Property(entry => entry.LegacyId);

        builder.Property(entry => entry.CreatedBy).HasMaxLength(OrderValues.AuditUserMaxLength).IsRequired();
        builder.Property(entry => entry.ModifiedBy).HasMaxLength(OrderValues.AuditUserMaxLength);

        builder.Ignore(entry => entry.DomainEvents);

        builder.HasIndex(entry => new { entry.ClaimId, entry.Sequence }).IsUnique();
        builder.HasIndex(entry => new { entry.TenantId, entry.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);
    }
}
