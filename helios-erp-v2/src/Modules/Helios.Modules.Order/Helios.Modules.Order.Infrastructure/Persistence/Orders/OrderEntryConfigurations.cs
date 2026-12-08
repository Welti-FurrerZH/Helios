using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>Kopf des Auftrags, Tabelle <c>orders.orders</c> (Entwurf Auftrag 3.2, 3.8).</summary>
internal sealed class OrderEntryConfiguration : IEntityTypeConfiguration<OrderEntry>
{
    public const string TableName = "orders";

    public void Configure(EntityTypeBuilder<OrderEntry> builder)
    {
        builder.ConfigureRow<OrderEntry, OrderEntryId>(TableName);

        builder.Property(order => order.Number).IsRequired();
        builder.Property(order => order.DossierId);
        builder.Property(order => order.QuotationId);
        builder.Property(order => order.QuotationVersion).IsRequired();
        builder.Property(order => order.ParentOrderId).HasConversion(new GuidIdConverter<OrderEntryId>());
        builder.Property(order => order.SourceOrderId).HasConversion(new GuidIdConverter<OrderEntryId>());
        builder.Property(order => order.DepartmentId).IsRequired();
        builder.Property(order => order.BranchId);
        builder.Property(order => order.Status).IsRequired();
        builder.Property(order => order.Language).HasMaxLength(OrderEntry.LanguageMaxLength).IsRequired();
        builder.Property(order => order.ExchangeRate).IsRate();

        builder.Property(order => order.OrderTypeNumber).IsRequired();
        builder.Property(order => order.CustomerId);
        builder.Property(order => order.CustomerAddressId);
        builder.Property(order => order.CustomerContactId);
        builder.Property(order => order.AccountAddressId);
        builder.Property(order => order.AccountContactId);
        builder.Property(order => order.BookingAgentAddressId);
        builder.Property(order => order.BookingAgentContactId);
        builder.Property(order => order.OriginAgentAddressId);
        builder.Property(order => order.OriginAgentContactId);
        builder.Property(order => order.DestinationAgentAddressId);
        builder.Property(order => order.DestinationAgentContactId);
        builder.Property(order => order.Title).IsText(OrderEntry.TitleMaxLength);
        builder.Property(order => order.OrderDate).IsRequired();
        builder.Property(order => order.FirstContactDate);
        builder.Property(order => order.SurveyDate);
        builder.Property(order => order.IsVisitRequired).IsRequired();
        builder.Property(order => order.CustomerReference).IsText(OrderEntry.CustomerReferenceMaxLength);
        builder.Property(order => order.ResponsibleUserId);
        builder.Property(order => order.ExternalUserId);
        builder.Property(order => order.AccountManagerUserId);
        builder.Property(order => order.ResponsiblePerson).IsText(OrderEntry.ResponsiblePersonMaxLength);
        builder.Property(order => order.Contact1).IsText(OrderEntry.ContactMaxLength);
        builder.Property(order => order.Contact2).IsText(OrderEntry.ContactMaxLength);
        builder.Property(order => order.Phone1).IsText(OrderEntry.PhoneMaxLength);
        builder.Property(order => order.Phone2).IsText(OrderEntry.PhoneMaxLength);
        builder.Property(order => order.Mobile).IsText(OrderEntry.PhoneMaxLength);
        builder.Property(order => order.InternalCostCenter).IsText(OrderEntry.PhoneMaxLength);
        builder.Property(order => order.Email).IsText(OrderEntry.EmailMaxLength);
        builder.Property(order => order.ReachableFrom);
        builder.Property(order => order.ReachableTo);
        builder.Property(order => order.ContactTypeNumber).IsRequired();
        builder.Property(order => order.DeliveryTypeNumber).IsRequired();
        builder.Property(order => order.PaymentTermNumber).IsRequired();
        builder.Property(order => order.PriceListId);
        builder.Property(order => order.CurrencyId);
        builder.Property(order => order.IsFlatRate).IsRequired();
        builder.Property(order => order.FlatTotal).IsMoney();
        builder.Property(order => order.FlatTotalForeign).IsMoney();
        builder.Property(order => order.DiscountPercent).IsQuantity();
        builder.Property(order => order.Discount2Percent).IsQuantity();
        builder.Property(order => order.Discount3Percent).IsQuantity();
        builder.Property(order => order.Discount4Percent).IsQuantity();
        builder.Property(order => order.IsCashInvoice).IsRequired();
        builder.Property(order => order.TextIntroduction).IsText(OrderValues.RichTextMaxLength);
        builder.Property(order => order.TextOurServices).IsText(OrderValues.RichTextMaxLength);
        builder.Property(order => order.TextYourServices).IsText(OrderValues.RichTextMaxLength);
        builder.Property(order => order.TextSpecial).IsText(OrderValues.RichTextMaxLength);
        builder.Property(order => order.TextRemarks).IsText(OrderValues.RichTextMaxLength);
        builder.Property(order => order.TextClosing).IsText(OrderValues.RichTextMaxLength);
        builder.Property(order => order.TextFreight).IsText(OrderValues.RichTextMaxLength);
        builder.Property(order => order.InternalNotes).IsText(OrderValues.NotesMaxLength);
        builder.Property(order => order.ObjectDescription).IsText(OrderEntry.ObjectDescriptionMaxLength);
        builder.Property(order => order.Volume).IsText(OrderEntry.VolumeMaxLength);
        builder.Property(order => order.CleaningCompanyAddressId);
        builder.Property(order => order.CleaningStatusNumber).IsRequired();
        builder.Property(order => order.LegacyId);

        builder.Ignore(order => order.HasForeignCurrency);

        // Unterauftrag und Referenzauftrag: Verweise auf andere Aufträge derselben Tabelle.
        builder.HasOne<OrderEntry>()
            .WithMany()
            .HasForeignKey(order => order.ParentOrderId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderEntry>()
            .WithMany()
            .HasForeignKey(order => order.SourceOrderId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Entwurf 3.8: Nummer je Mandant eindeutig unter nicht gelöschten Aufträgen.
        builder.HasIndex(order => new { order.TenantId, order.Number })
            .IsUnique()
            .HasFilter(OrderModelBuilding.NotDeletedFilter);

        // Lager (W2, LZ): FindWarehouseTask sucht eine unbekannte Nummer auch unter gelöschten Aufträgen.
        builder.HasIndex(order => new { order.TenantId, order.Number }, "ix_orders_tenant_id_number_deleted")
            .HasFilter("is_deleted = true");

        builder.HasIndex(order => new { order.TenantId, order.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(order => order.DossierId);
        builder.HasIndex(order => order.CustomerId);
        builder.HasIndex(order => order.QuotationId);
        builder.HasIndex(order => new { order.TenantId, order.DepartmentId, order.OrderDate });
    }
}

/// <summary>Abgeleitete Summen, Tabelle <c>orders.order_totals</c>, eine Zeile je Auftrag (Entwurf Auftrag 3.7).</summary>
internal sealed class OrderTotalsConfiguration : IEntityTypeConfiguration<OrderTotals>
{
    public const string TableName = "order_totals";

    public void Configure(EntityTypeBuilder<OrderTotals> builder)
    {
        builder.ConfigureRow<OrderTotals, OrderEntryId>(TableName);

        // Schlüssel ist die Id des Auftrags.
        builder.Property(totals => totals.Id).HasColumnName("order_id");
        builder.Ignore(totals => totals.OrderId);
        builder.Ignore(totals => totals.HomeAmounts);
        builder.Ignore(totals => totals.ForeignAmounts);

        builder.Property(totals => totals.NetAmount).IsMoney();
        builder.Property(totals => totals.Discount1Amount).IsMoney();
        builder.Property(totals => totals.Discount2Amount).IsMoney();
        builder.Property(totals => totals.Discount3Amount).IsMoney();
        builder.Property(totals => totals.Discount4Amount).IsMoney();
        builder.Property(totals => totals.DiscountAmount).IsMoney();
        builder.Property(totals => totals.TotalAmount).IsMoney();
        builder.Property(totals => totals.NetAmountForeign).IsMoney();
        builder.Property(totals => totals.Discount1AmountForeign).IsMoney();
        builder.Property(totals => totals.Discount2AmountForeign).IsMoney();
        builder.Property(totals => totals.Discount3AmountForeign).IsMoney();
        builder.Property(totals => totals.Discount4AmountForeign).IsMoney();
        builder.Property(totals => totals.DiscountAmountForeign).IsMoney();
        builder.Property(totals => totals.TotalAmountForeign).IsMoney();
        builder.Property(totals => totals.CalculatedAt);

        builder.HasOne<OrderEntry>()
            .WithOne()
            .HasForeignKey<OrderTotals>(totals => totals.Id)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
