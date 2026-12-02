using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Inventory;

/// <summary>Identität eines Inventurlaufs (Altsystem <c>tblWarehouseInventory.intWarehouseInventoryID</c>).</summary>
public readonly record struct InventoryRunId(Guid Value) : IGuidStronglyTypedId<InventoryRunId>
{
    public static InventoryRunId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InventoryRunId New() => new(Guid.CreateVersion7());

    public static InventoryRunId From(Guid value) => new(value);

    public static InventoryRunId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InventoryRunId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new InventoryRunId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Status eines Inventurlaufs (Liste 1376; Entwurf «Lager» 3.4, 3.6).</summary>
public enum InventoryStatus
{
    /// <summary>Erfasst: Zählungen werden gesammelt.</summary>
    Captured = 1,

    /// <summary>Komprimiert: Inventurzeilen bestehen (erneut komprimierbar, F-L23).</summary>
    Compressed = 2,

    /// <summary>Verbucht: unveränderlich ausser der Bezeichnung.</summary>
    Booked = 3,

    /// <summary>Abgeschlossen ohne Verbuchung (nur aus Altdaten).</summary>
    ClosedWithoutBooking = 4,
}

/// <summary>Herkunft einer Zählung.</summary>
public enum InventoryCountOrigin
{
    /// <summary>Von Hand in der Maske erfasst (neu, A-L12).</summary>
    Hand = 1,

    /// <summary>Vom Handscanner (später mit dem WMS).</summary>
    Scanner = 2,

    /// <summary>Übernahme aus dem Altsystem.</summary>
    Migration = 9,
}
