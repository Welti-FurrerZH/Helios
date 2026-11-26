using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>Tabelle <c>invoice.invoice_line_periods</c> (Entwurf 3.3; F-23: Periode mit zwei Stellen).</summary>
internal sealed class InvoiceLinePeriodConfiguration : IEntityTypeConfiguration<InvoiceLinePeriod>
{
    public const string TableName = "invoice_line_periods";

    public const string RentAccountLineFilter = "rent_account_line_id IS NOT NULL";

    public void Configure(EntityTypeBuilder<InvoiceLinePeriod> builder)
    {
        builder.ConfigureRow<InvoiceLinePeriod, InvoiceLinePeriodId>(TableName);

        builder.Property(period => period.InvoiceId).IsInvoiceReference();
        builder.Property(period => period.LineId).HasConversion(new GuidIdConverter<InvoiceLineId>()).IsRequired();
        builder.Property(period => period.OrderId);
        builder.Property(period => period.ItemId).IsRequired();
        builder.Property(period => period.RentAccountLineId);
        builder.Property(period => period.LegacyRentAccountLineId);
        builder.Property(period => period.Period).IsPeriod();
        builder.Property(period => period.Quantity).IsPeriod();
        builder.Property(period => period.DateFrom).IsRequired();
        builder.Property(period => period.DateTo).IsRequired();
        builder.Property(period => period.IsFinalInvoice).IsRequired();
        builder.Property(period => period.LegacyId);

        builder.HasOne<InvoiceDocument>()
            .WithMany()
            .HasForeignKey(period => period.InvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(period => period.LineId);
        builder.HasIndex(period => period.InvoiceId);

        // R-86: Perioden, die auf einer Rechnung stehen, schlägt das Mietkonto nicht erneut vor.
        builder.HasIndex(period => period.RentAccountLineId).HasFilter(RentAccountLineFilter);

        builder.HasIndex(period => new { period.TenantId, period.LegacyId })
            .IsUnique()
            .HasFilter(InvoiceModelBuilding.LegacyIdFilter);
    }
}
