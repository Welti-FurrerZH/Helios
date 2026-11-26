using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.AgencyEmployees;

/// <summary>Identität eines Agenturmitarbeiters.</summary>
public readonly record struct AgencyEmployeeId(Guid Value) : IGuidStronglyTypedId<AgencyEmployeeId>
{
    public static AgencyEmployeeId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static AgencyEmployeeId New() => new(Guid.CreateVersion7());

    public static AgencyEmployeeId From(Guid value) => new(value);

    public static AgencyEmployeeId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out AgencyEmployeeId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new AgencyEmployeeId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Zeitraums, in dem ein Agenturmitarbeiter zur Verfügung steht.</summary>
public readonly record struct AgencyEmployeePeriodId(Guid Value) : IGuidStronglyTypedId<AgencyEmployeePeriodId>
{
    public static AgencyEmployeePeriodId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static AgencyEmployeePeriodId New() => new(Guid.CreateVersion7());

    public static AgencyEmployeePeriodId From(Guid value) => new(value);

    public static AgencyEmployeePeriodId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out AgencyEmployeePeriodId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new AgencyEmployeePeriodId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
