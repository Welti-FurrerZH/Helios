using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>
/// Zähler der Rechnungsnummern: je Mandant und Schlüssel eine Zeile mit der zuletzt vergebenen
/// Nummer (Tabelle <c>invoice.invoice_number_counters</c>; Altsystem <c>xst_AutoId</c>, Schlüssel
/// <c>INVOICE_NO</c>; Entwurf 3.3, R-60, Reg. C-019).
/// </summary>
/// <remarks>
/// Die Zeile wird nie über EF Core geschrieben, nur über die eine Anweisung in
/// <see cref="InvoiceNumberAllocator"/> (und einmalig von der Übernahme). Die Klasse steht im Modell,
/// damit die Migration die Tabelle anlegt.
/// </remarks>
public sealed class InvoiceNumberCounter
{
    /// <summary>Schlüssel des Zählers der Rechnungsnummern.</summary>
    public const string InvoiceNumberKey = "INVOICE_NO";

    public const int KeyMaxLength = 50;

    /// <summary>Mandant, dem der Zähler gehört.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Schlüssel des Zählers.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>Die zuletzt vergebene Nummer.</summary>
    public long LastNumber { get; private set; }
}

internal sealed class InvoiceNumberCounterConfiguration : IEntityTypeConfiguration<InvoiceNumberCounter>
{
    public const string TableName = "invoice_number_counters";

    public void Configure(EntityTypeBuilder<InvoiceNumberCounter> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(counter => new { counter.TenantId, counter.Key });
        builder.Property(counter => counter.TenantId).ValueGeneratedNever();
        builder.Property(counter => counter.Key).HasMaxLength(InvoiceNumberCounter.KeyMaxLength).ValueGeneratedNever();
        builder.Property(counter => counter.LastNumber).IsRequired();
    }
}
