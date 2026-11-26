using Helios.Modules.Invoice.Domain.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>Tabelle <c>invoice.invoice_vat_totals</c> (Entwurf 3.3): eindeutig je Rechnung, Code und Satz.</summary>
internal sealed class InvoiceVatTotalConfiguration : IEntityTypeConfiguration<InvoiceVatTotal>
{
    public const string TableName = "invoice_vat_totals";

    public void Configure(EntityTypeBuilder<InvoiceVatTotal> builder)
    {
        builder.ConfigureRow<InvoiceVatTotal, InvoiceVatTotalId>(TableName);

        builder.Property(total => total.InvoiceId).IsInvoiceReference();
        builder.Property(total => total.VatCodeId);
        builder.Property(total => total.RatePercent).HasPrecision(InvoiceValues.PercentPrecision, InvoiceValues.PercentScale);
        builder.Property(total => total.VatKey).IsText(InvoiceValues.VatKeyMaxLength);
        builder.Property(total => total.BaseAmount).IsMoney();
        builder.Property(total => total.VatAmount).IsMoney();
        builder.Property(total => total.BaseAmountForeign).IsMoney();
        builder.Property(total => total.VatAmountForeign).IsMoney();

        // Unter den nicht gelöschten Zeilen je Rechnung, Code und Satz höchstens eine. Die Gruppen ohne
        // Code oder ohne Satz tragen leere Werte, die PostgreSQL nicht als gleich ansieht: Dafür sorgt
        // das Aggregat.
        builder.HasIndex(total => new { total.InvoiceId, total.VatCodeId, total.RatePercent })
            .IsUnique()
            .HasFilter(InvoiceModelBuilding.NotDeletedFilter);
    }
}
