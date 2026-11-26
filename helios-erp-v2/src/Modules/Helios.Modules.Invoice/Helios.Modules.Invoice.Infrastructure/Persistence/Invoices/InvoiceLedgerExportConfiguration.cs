using Helios.Modules.Invoice.Domain.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>Tabelle <c>invoice.invoice_ledger_exports</c> (Entwurf 3.3, 4.13): je Rechnung höchstens ein Übergabesatz.</summary>
internal sealed class InvoiceLedgerExportConfiguration : IEntityTypeConfiguration<InvoiceLedgerExport>
{
    public const string TableName = "invoice_ledger_exports";

    public void Configure(EntityTypeBuilder<InvoiceLedgerExport> builder)
    {
        builder.ConfigureRow<InvoiceLedgerExport, InvoiceLedgerExportId>(TableName);

        builder.Property(export => export.InvoiceId).IsInvoiceReference();
        builder.Property(export => export.State).IsRequired();
        builder.Property(export => export.QueuedAt).IsRequired();
        builder.Property(export => export.ExportedAt);
        builder.Property(export => export.Attempts).IsRequired();
        builder.Property(export => export.LastError).IsText(InvoiceValues.LedgerErrorMaxLength);
        builder.Property(export => export.ExternalReference).IsText(InvoiceValues.ExternalReferenceMaxLength);

        // Die Beziehung 1 : 0..1 zur Rechnung legt den eindeutigen Index auf invoice_id an.

        // Liste der wartenden Sätze, älteste zuerst (ListLedgerExports).
        builder.HasIndex(export => new { export.TenantId, export.State, export.QueuedAt });
    }
}
