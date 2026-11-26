using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.AgencyVehicles;

/// <summary>Identität eines Agenturfahrzeugs.</summary>
public readonly record struct AgencyVehicleId(Guid Value) : IGuidStronglyTypedId<AgencyVehicleId>
{
    public static AgencyVehicleId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static AgencyVehicleId New() => new(Guid.CreateVersion7());

    public static AgencyVehicleId From(Guid value) => new(value);

    public static AgencyVehicleId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out AgencyVehicleId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new AgencyVehicleId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Zeitraums, in dem ein Agenturfahrzeug zur Verfügung steht.</summary>
public readonly record struct AgencyVehiclePeriodId(Guid Value) : IGuidStronglyTypedId<AgencyVehiclePeriodId>
{
    public static AgencyVehiclePeriodId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static AgencyVehiclePeriodId New() => new(Guid.CreateVersion7());

    public static AgencyVehiclePeriodId From(Guid value) => new(value);

    public static AgencyVehiclePeriodId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out AgencyVehiclePeriodId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new AgencyVehiclePeriodId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
