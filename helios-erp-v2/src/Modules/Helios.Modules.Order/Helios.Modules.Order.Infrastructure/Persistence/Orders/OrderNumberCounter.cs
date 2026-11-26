using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>
/// Zähler der Auftragsnummern je Mandant und Bereichsnummer (Tabelle
/// <c>orders.order_number_counters</c>; Entwurf Auftrag 3.7, 3.10; Vertrag 5, V-06). Er hält die
/// zuletzt vergebene volle Auftragsnummer, nicht den Zählerstand des Altsystems.
/// </summary>
/// <remarks>
/// <para>
/// Der Schlüssel ist die Bereichs<b>nummer</b> (Altsystem <c>xst_AutoId</c> mit dem Schlüssel
/// <c>ORDER_NO_&lt;intDepNumber&gt;</c>, <c>P/usp_ORDE_NO_GetOrderNo.sql:33-45</c>), nicht das Kürzel:
/// Bereiche mit gleicher Nummer teilen den Zähler.
/// </para>
/// <para>
/// Im Betrieb schreibt nur die eine Anweisung in <see cref="OrderNumberAllocator"/> die Zeile. Die
/// Datenübernahme (Befehl <c>order-number-counters</c>, Paket 8) legt sie mit <see cref="Create"/>
/// an oder hebt sie mit <see cref="RaiseTo"/> an; der Stand des Altsystems wird dazu vorher mit
/// <c>OrderNumbering.Compose</c> in eine volle Nummer umgerechnet.
/// </para>
/// </remarks>
public sealed class OrderNumberCounter
{
    private OrderNumberCounter()
    {
    }

    /// <summary>Mandant, dem der Zähler gehört.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Nummer des Bereichs (Altsystem <c>intDepNumber</c>).</summary>
    public int DepartmentNumber { get; private set; }

    /// <summary>Die zuletzt vergebene volle Auftragsnummer.</summary>
    public int LastNumber { get; private set; }

    /// <summary>Nur für die Datenübernahme: legt einen Zähler mit dem Stand des Altsystems an.</summary>
    public static OrderNumberCounter Create(Guid tenantId, int departmentNumber, int lastNumber)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Der Zähler braucht einen Mandanten.", nameof(tenantId));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(departmentNumber);
        ArgumentOutOfRangeException.ThrowIfNegative(lastNumber);
        return new OrderNumberCounter { TenantId = tenantId, DepartmentNumber = departmentNumber, LastNumber = lastNumber };
    }

    /// <summary>Nur für die Datenübernahme: hebt den Stand an; er sinkt nie.</summary>
    public void RaiseTo(int lastNumber) => LastNumber = Math.Max(LastNumber, lastNumber);
}

internal sealed class OrderNumberCounterConfiguration : IEntityTypeConfiguration<OrderNumberCounter>
{
    public const string TableName = "order_number_counters";

    public void Configure(EntityTypeBuilder<OrderNumberCounter> builder)
    {
        builder.ToTable(TableName);

        builder.HasKey(counter => new { counter.TenantId, counter.DepartmentNumber });
        builder.Property(counter => counter.TenantId).ValueGeneratedNever();
        builder.Property(counter => counter.DepartmentNumber).ValueGeneratedNever();
        builder.Property(counter => counter.LastNumber).IsRequired();
    }
}
