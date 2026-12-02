using Helios.Modules.Warehouse.Domain.Counters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

/// <summary>
/// Zählerstand je Mandant und Schlüssel (Tabelle <c>warehouse.warehouse_counters</c>; Gesamtplan 3.3,
/// G-W08, G-W23). Steht im Modell, damit die Migration die Tabelle anlegt; geschrieben nur über
/// <see cref="WarehouseCounterStore"/> und von den Übernahmen (Muster <c>InvoiceNumberCounterImport</c>):
/// eine Anweisung hebt den Stand auf das Grösste aus altem Stand, höchster übernommener Nummer und
/// Stand im Modul.
/// </summary>
public sealed class WarehouseCounter
{
    private WarehouseCounter()
    {
    }

    /// <summary>Der Mandant.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Der Schlüssel (<see cref="WarehouseCounterKeys"/>).</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>Die zuletzt vergebene Nummer.</summary>
    public long Value { get; private set; }
}

internal sealed class WarehouseCounterConfiguration : IEntityTypeConfiguration<WarehouseCounter>
{
    public const string TableName = "warehouse_counters";

    public void Configure(EntityTypeBuilder<WarehouseCounter> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(counter => new { counter.TenantId, counter.Key });
        builder.Property(counter => counter.TenantId).ValueGeneratedNever();
        builder.Property(counter => counter.Key).HasMaxLength(WarehouseCounterKeys.MaxLength).ValueGeneratedNever();
        builder.Property(counter => counter.Value).IsRequired();
    }
}
