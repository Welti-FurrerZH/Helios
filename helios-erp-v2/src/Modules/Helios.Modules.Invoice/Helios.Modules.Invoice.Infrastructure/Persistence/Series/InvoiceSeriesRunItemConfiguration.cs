using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Series;

/// <summary>Tabelle <c>invoice.invoice_series_run_items</c> (Entwurf 3.4): eindeutig je Lauf und Auftrag.</summary>
internal sealed class InvoiceSeriesRunItemConfiguration : IEntityTypeConfiguration<InvoiceSeriesRunItem>
{
    public const string TableName = "invoice_series_run_items";

    public void Configure(EntityTypeBuilder<InvoiceSeriesRunItem> builder)
    {
        builder.ConfigureRow<InvoiceSeriesRunItem, InvoiceSeriesRunItemId>(TableName);

        builder.Property(item => item.RunId).HasConversion(new GuidIdConverter<InvoiceSeriesRunId>()).IsRequired();
        builder.Property(item => item.OrderId).IsRequired();

        // Die Rechnung entsteht in ihrer eigenen Transaktion (R-84): bewusst ohne Fremdschlüssel.
        builder.Property(item => item.InvoiceId);
        builder.Property(item => item.State).IsRequired();
        builder.Property(item => item.Message).IsText(InvoiceValues.SeriesMessageMaxLength);

        builder.HasIndex(item => new { item.RunId, item.OrderId })
            .IsUnique()
            .HasFilter(InvoiceModelBuilding.NotDeletedFilter);

        builder.HasIndex(item => item.InvoiceId);
    }
}
