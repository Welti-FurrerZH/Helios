using Helios.Modules.Invoice.Domain.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>Tabelle <c>invoice.invoice_lines</c> (Entwurf 3.2, 3.5).</summary>
internal sealed class InvoiceLineConfiguration : IEntityTypeConfiguration<InvoiceLine>
{
    public const string TableName = "invoice_lines";

    public void Configure(EntityTypeBuilder<InvoiceLine> builder)
    {
        builder.ConfigureRow<InvoiceLine, InvoiceLineId>(TableName);

        builder.Property(line => line.InvoiceId).IsInvoiceReference();
        builder.Property(line => line.Sequence).IsRequired();
        builder.Property(line => line.Origin).IsRequired();

        // Auftrag, Etappe, Auftragsposition, Artikel, Buchungskonto und MwSt.-Code gehören anderen
        // Modulen: ohne Fremdschlüssel. Kein eindeutiger Index auf der Auftragsposition: Die Wahrheit
        // «Position gehört zu Rechnung» führt der Auftrag (Entwurf 3.5).
        builder.Property(line => line.OrderId);
        builder.Property(line => line.OrderNumber).IsRequired();
        builder.Property(line => line.OrderReference).IsText(InvoiceValues.OrderReferenceMaxLength);
        builder.Property(line => line.OrderTaskId);
        builder.Property(line => line.DocumentNumber).IsRequired();
        builder.Property(line => line.OrderPositionId);
        builder.Property(line => line.ItemId).IsRequired();
        builder.Property(line => line.ItemNumber).IsText(InvoiceValues.ItemNumberMaxLength);
        builder.Property(line => line.ItemName).IsText(InvoiceValues.ItemNameMaxLength);
        builder.Property(line => line.UnitNumber).IsRequired();
        builder.Property(line => line.IsOverwritable).IsRequired();
        builder.Property(line => line.IsDiscountAllowed).IsRequired();
        builder.Property(line => line.IsFlatPrice).IsRequired();
        builder.Property(line => line.Kind).IsRequired();
        builder.Property(line => line.TextBlock).IsRequired();
        builder.Property(line => line.LedgerAccountId);
        builder.Property(line => line.LedgerAccountNumber).IsText(InvoiceValues.LedgerAccountNumberMaxLength);

        builder.Property(line => line.Quantity).IsMoney();
        builder.Property(line => line.Factor).IsMoney();
        builder.Property(line => line.UnitPrice).IsMoney();
        builder.Property(line => line.UnitPriceForeign).IsMoney();
        builder.Property(line => line.DiscountPercent).IsPercent();
        builder.Property(line => line.VatCodeId);
        builder.Property(line => line.VatRatePercent).HasPrecision(InvoiceValues.PercentPrecision, InvoiceValues.PercentScale);
        builder.Property(line => line.VatKey).IsText(InvoiceValues.VatKeyMaxLength);
        builder.Property(line => line.ServiceDate);

        builder.Property(line => line.NetAmount).IsMoney();
        builder.Property(line => line.Discount1Amount).IsMoney();
        builder.Property(line => line.Discount2Amount).IsMoney();
        builder.Property(line => line.Discount3Amount).IsMoney();
        builder.Property(line => line.Discount4Amount).IsMoney();
        builder.Property(line => line.VatAmount).IsMoney();
        builder.Property(line => line.GrossAmount).IsMoney();
        builder.Property(line => line.NetAmountForeign).IsMoney();
        builder.Property(line => line.Discount1AmountForeign).IsMoney();
        builder.Property(line => line.Discount2AmountForeign).IsMoney();
        builder.Property(line => line.Discount3AmountForeign).IsMoney();
        builder.Property(line => line.Discount4AmountForeign).IsMoney();
        builder.Property(line => line.VatAmountForeign).IsMoney();
        builder.Property(line => line.GrossAmountForeign).IsMoney();

        builder.Property(line => line.DateFrom);
        builder.Property(line => line.DateTo);
        builder.Property(line => line.IsFinalInvoice).IsRequired();
        builder.Property(line => line.HasReturns).IsRequired();
        builder.Property(line => line.IsAdvance).IsRequired();
        builder.Property(line => line.LegacyId);

        builder.Ignore(line => line.TotalAmount);
        builder.Ignore(line => line.TotalAmountForeign);
        builder.Ignore(line => line.ReservesOrderPosition);

        // Die Mietperioden gehören zur Zeile und werden mit ihr geladen.
        builder.HasMany(line => line.Periods)
            .WithOne()
            .HasForeignKey(period => period.LineId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(line => line.Periods)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        builder.HasIndex(line => new { line.InvoiceId, line.Sequence });
        builder.HasIndex(line => line.OrderPositionId);
        builder.HasIndex(line => line.OrderId);
        builder.HasIndex(line => line.OrderTaskId);
        builder.HasIndex(line => line.LedgerAccountNumber);

        // Löschprüfung des MwSt.-Codes.
        builder.HasIndex(line => new { line.TenantId, line.VatCodeId });

        builder.HasIndex(line => new { line.TenantId, line.LegacyId })
            .IsUnique()
            .HasFilter(InvoiceModelBuilding.LegacyIdFilter);
    }
}
