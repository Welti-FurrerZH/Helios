using Helios.Modules.Invoice.Domain.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>Tabelle <c>invoice.invoice_advance_deductions</c> (Entwurf 3.3, R-52).</summary>
internal sealed class InvoiceAdvanceDeductionConfiguration : IEntityTypeConfiguration<InvoiceAdvanceDeduction>
{
    public const string TableName = "invoice_advance_deductions";

    public void Configure(EntityTypeBuilder<InvoiceAdvanceDeduction> builder)
    {
        builder.ConfigureRow<InvoiceAdvanceDeduction, InvoiceAdvanceDeductionId>(TableName);

        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_invoice_advance_deductions_other_invoice", "invoice_id <> advance_invoice_id"));

        builder.Property(deduction => deduction.InvoiceId).IsInvoiceReference();
        builder.Property(deduction => deduction.AdvanceInvoiceId).IsInvoiceReference();
        builder.Property(deduction => deduction.Amount).IsMoney();
        builder.Property(deduction => deduction.AmountForeign).IsMoney();

        // Die Akontorechnung ist definitiv und wird nie gelöscht.
        builder.HasOne<InvoiceDocument>()
            .WithMany()
            .HasForeignKey(deduction => deduction.AdvanceInvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Je Rechnung jede Akontorechnung höchstens einmal.
        builder.HasIndex(deduction => new { deduction.InvoiceId, deduction.AdvanceInvoiceId })
            .IsUnique()
            .HasFilter(InvoiceModelBuilding.NotDeletedFilter);

        // «Bereits angerechnet» einer Akontorechnung (R-52).
        builder.HasIndex(deduction => deduction.AdvanceInvoiceId);
    }
}
