using Helios.Modules.Invoice.Domain.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>Tabelle <c>invoice.invoice_journal</c> (Entwurf 3.3).</summary>
internal sealed class InvoiceJournalEntryConfiguration : IEntityTypeConfiguration<InvoiceJournalEntry>
{
    public const string TableName = "invoice_journal";

    public void Configure(EntityTypeBuilder<InvoiceJournalEntry> builder)
    {
        builder.ConfigureRow<InvoiceJournalEntry, InvoiceJournalEntryId>(TableName);

        builder.Property(entry => entry.InvoiceId).IsInvoiceReference();
        builder.Property(entry => entry.Kind).IsRequired();
        builder.Property(entry => entry.At).IsRequired();
        builder.Property(entry => entry.UserId);
        builder.Property(entry => entry.Text).IsText(InvoiceValues.JournalTextMaxLength);

        builder.HasIndex(entry => new { entry.InvoiceId, entry.At });
    }
}
