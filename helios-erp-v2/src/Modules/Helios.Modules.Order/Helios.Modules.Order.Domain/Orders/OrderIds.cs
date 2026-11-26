using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>Identität eines Auftrags (Altsystem <c>tblOrder.intOrderID</c>).</summary>
public readonly record struct OrderEntryId(Guid Value) : IGuidStronglyTypedId<OrderEntryId>
{
    public static OrderEntryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderEntryId New() => new(Guid.CreateVersion7());

    public static OrderEntryId From(Guid value) => new(value);

    public static OrderEntryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderEntryId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderEntryId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Etappe (in der Maske «Bestellung»; Altsystem <c>tblOrderTask.intOrderTaskID</c>).</summary>
public readonly record struct OrderTaskId(Guid Value) : IGuidStronglyTypedId<OrderTaskId>
{
    public static OrderTaskId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderTaskId New() => new(Guid.CreateVersion7());

    public static OrderTaskId From(Guid value) => new(value);

    public static OrderTaskId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderTaskId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderTaskId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Position (Altsystem <c>tblOrderDetail.intOrderDID</c>).</summary>
public readonly record struct OrderPositionId(Guid Value) : IGuidStronglyTypedId<OrderPositionId>
{
    public static OrderPositionId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderPositionId New() => new(Guid.CreateVersion7());

    public static OrderPositionId From(Guid value) => new(value);

    public static OrderPositionId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderPositionId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderPositionId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Adresse einer Etappe (Altsystem <c>tblOrderAddress.intOrderAddressID</c>).</summary>
public readonly record struct OrderTaskAddressId(Guid Value) : IGuidStronglyTypedId<OrderTaskAddressId>
{
    public static OrderTaskAddressId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderTaskAddressId New() => new(Guid.CreateVersion7());

    public static OrderTaskAddressId From(Guid value) => new(value);

    public static OrderTaskAddressId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderTaskAddressId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderTaskAddressId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Bedarfs einer Etappe (Altsystem <c>tblOrderTaskFunctionLicense.intOrderTaskFuncLicID</c>).</summary>
public readonly record struct OrderTaskRequirementId(Guid Value) : IGuidStronglyTypedId<OrderTaskRequirementId>
{
    public static OrderTaskRequirementId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderTaskRequirementId New() => new(Guid.CreateVersion7());

    public static OrderTaskRequirementId From(Guid value) => new(value);

    public static OrderTaskRequirementId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderTaskRequirementId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderTaskRequirementId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Zuteilung einer Ressource (Altsystem <c>tblOrderTaskResource.intTaskResourceID</c>).</summary>
public readonly record struct OrderTaskAssignmentId(Guid Value) : IGuidStronglyTypedId<OrderTaskAssignmentId>
{
    public static OrderTaskAssignmentId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderTaskAssignmentId New() => new(Guid.CreateVersion7());

    public static OrderTaskAssignmentId From(Guid value) => new(value);

    public static OrderTaskAssignmentId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderTaskAssignmentId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderTaskAssignmentId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Verkehrsträgers (Altsystem <c>tblOrderCarrier.intOrderCarrierID</c>).</summary>
public readonly record struct OrderCarrierId(Guid Value) : IGuidStronglyTypedId<OrderCarrierId>
{
    public static OrderCarrierId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderCarrierId New() => new(Guid.CreateVersion7());

    public static OrderCarrierId From(Guid value) => new(value);

    public static OrderCarrierId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderCarrierId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderCarrierId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Kalkulationszeile eines Verkehrsträgers (Altsystem <c>tblOrderCalculation.intOrderCalculationID</c>).</summary>
public readonly record struct OrderCarrierCalculationLineId(Guid Value) : IGuidStronglyTypedId<OrderCarrierCalculationLineId>
{
    public static OrderCarrierCalculationLineId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderCarrierCalculationLineId New() => new(Guid.CreateVersion7());

    public static OrderCarrierCalculationLineId From(Guid value) => new(value);

    public static OrderCarrierCalculationLineId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderCarrierCalculationLineId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderCarrierCalculationLineId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Schadenfalls (Altsystem <c>tblOrderClaim.intOrderClaimID</c>).</summary>
public readonly record struct OrderClaimId(Guid Value) : IGuidStronglyTypedId<OrderClaimId>
{
    public static OrderClaimId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderClaimId New() => new(Guid.CreateVersion7());

    public static OrderClaimId From(Guid value) => new(value);

    public static OrderClaimId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderClaimId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderClaimId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Journaleintrags eines Schadenfalls (Altsystem <c>tblOrderClaimJournal.intOrderClaimJournalID</c>).</summary>
public readonly record struct OrderClaimJournalEntryId(Guid Value) : IGuidStronglyTypedId<OrderClaimJournalEntryId>
{
    public static OrderClaimJournalEntryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderClaimJournalEntryId New() => new(Guid.CreateVersion7());

    public static OrderClaimJournalEntryId From(Guid value) => new(value);

    public static OrderClaimJournalEntryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderClaimJournalEntryId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderClaimJournalEntryId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
