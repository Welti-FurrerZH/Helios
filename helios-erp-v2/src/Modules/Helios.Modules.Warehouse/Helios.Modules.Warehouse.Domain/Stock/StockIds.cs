using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Stock;

/// <summary>Identität einer Bestandszeile (Altsystem <c>tblWarehouseDetail.intDetailID</c>).</summary>
public readonly record struct StockBalanceId(Guid Value) : IGuidStronglyTypedId<StockBalanceId>
{
    public static StockBalanceId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static StockBalanceId New() => new(Guid.CreateVersion7());

    public static StockBalanceId From(Guid value) => new(value);

    public static StockBalanceId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out StockBalanceId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new StockBalanceId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Lagerbewegung (Altsystem <c>tblWarehouseJournal.intJournalID</c>).</summary>
public readonly record struct StockMovementId(Guid Value) : IGuidStronglyTypedId<StockMovementId>
{
    public static StockMovementId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static StockMovementId New() => new(Guid.CreateVersion7());

    public static StockMovementId From(Guid value) => new(value);

    public static StockMovementId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out StockMovementId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new StockMovementId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
