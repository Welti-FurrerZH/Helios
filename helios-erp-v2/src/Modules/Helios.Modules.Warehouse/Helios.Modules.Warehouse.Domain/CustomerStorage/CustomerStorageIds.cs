using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage;

/// <summary>Identität eines Kundenguts (Altsystem <c>tblCustRentGoods.intCustGoodsID</c>; Entwurf Kundenlager 3.6).</summary>
public readonly record struct CustomerGoodId(Guid Value) : IGuidStronglyTypedId<CustomerGoodId>
{
    public static CustomerGoodId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static CustomerGoodId New() => new(Guid.CreateVersion7());

    public static CustomerGoodId From(Guid value) => new(value);

    public static CustomerGoodId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out CustomerGoodId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new CustomerGoodId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Zeile des Güterjournals (Altsystem <c>tblCustRentGoodsJournal.intGoodsJournalID</c>).</summary>
public readonly record struct GoodsJournalEntryId(Guid Value) : IGuidStronglyTypedId<GoodsJournalEntryId>
{
    public static GoodsJournalEntryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static GoodsJournalEntryId New() => new(Guid.CreateVersion7());

    public static GoodsJournalEntryId From(Guid value) => new(value);

    public static GoodsJournalEntryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out GoodsJournalEntryId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new GoodsJournalEntryId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Zuordnung Lagermiete-Position → Mietkonto-Zeile (Entwurf Kundenlager 3.6).</summary>
public readonly record struct CustomerStoragePositionId(Guid Value) : IGuidStronglyTypedId<CustomerStoragePositionId>
{
    public static CustomerStoragePositionId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static CustomerStoragePositionId New() => new(Guid.CreateVersion7());

    public static CustomerStoragePositionId From(Guid value) => new(value);

    public static CustomerStoragePositionId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out CustomerStoragePositionId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new CustomerStoragePositionId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
