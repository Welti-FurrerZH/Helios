using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Feedback;

/// <summary>Identität der Rückmeldung einer Etappe (Altsystem <c>tblPostOrderTask.intPostOrderTaskID</c>).</summary>
public readonly record struct OrderTaskReportId(Guid Value) : IGuidStronglyTypedId<OrderTaskReportId>
{
    public static OrderTaskReportId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderTaskReportId New() => new(Guid.CreateVersion7());

    public static OrderTaskReportId From(Guid value) => new(value);

    public static OrderTaskReportId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderTaskReportId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderTaskReportId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Ist-Zeile je Ressource (Altsystem <c>tblPostOrderTaskResource.intPostTaskResourceID</c>).</summary>
public readonly record struct OrderTaskReportResourceId(Guid Value) : IGuidStronglyTypedId<OrderTaskReportResourceId>
{
    public static OrderTaskReportResourceId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderTaskReportResourceId New() => new(Guid.CreateVersion7());

    public static OrderTaskReportResourceId From(Guid value) => new(value);

    public static OrderTaskReportResourceId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderTaskReportResourceId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderTaskReportResourceId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Amortisationszeile (Altsystem <c>tblPostOrderDetail.intPostOrderDID</c>).</summary>
public readonly record struct OrderPositionReportId(Guid Value) : IGuidStronglyTypedId<OrderPositionReportId>
{
    public static OrderPositionReportId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderPositionReportId New() => new(Guid.CreateVersion7());

    public static OrderPositionReportId From(Guid value) => new(value);

    public static OrderPositionReportId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderPositionReportId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderPositionReportId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
