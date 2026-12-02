using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Locations;

/// <summary>Identität eines Lagerorts (Altsystem <c>tblWarehouseMapping.intMappingID</c> der Typen 1 bis 6).</summary>
public readonly record struct StorageLocationId(Guid Value) : IGuidStronglyTypedId<StorageLocationId>
{
    public static StorageLocationId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static StorageLocationId New() => new(Guid.CreateVersion7());

    public static StorageLocationId From(Guid value) => new(value);

    public static StorageLocationId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out StorageLocationId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new StorageLocationId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
