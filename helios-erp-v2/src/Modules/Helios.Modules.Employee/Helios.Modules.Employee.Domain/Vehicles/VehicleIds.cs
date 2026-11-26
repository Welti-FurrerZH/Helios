using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Vehicles;

/// <summary>Identität eines Fahrzeugs.</summary>
public readonly record struct VehicleId(Guid Value) : IGuidStronglyTypedId<VehicleId>
{
    public static VehicleId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static VehicleId New() => new(Guid.CreateVersion7());

    public static VehicleId From(Guid value) => new(value);

    public static VehicleId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out VehicleId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new VehicleId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Führerscheins, den ein Fahrzeug verlangt.</summary>
public readonly record struct VehicleLicenseId(Guid Value) : IGuidStronglyTypedId<VehicleLicenseId>
{
    public static VehicleLicenseId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static VehicleLicenseId New() => new(Guid.CreateVersion7());

    public static VehicleLicenseId From(Guid value) => new(value);

    public static VehicleLicenseId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out VehicleLicenseId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new VehicleLicenseId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Ausfalls eines Fahrzeugs.</summary>
public readonly record struct VehicleLeaveId(Guid Value) : IGuidStronglyTypedId<VehicleLeaveId>
{
    public static VehicleLeaveId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static VehicleLeaveId New() => new(Guid.CreateVersion7());

    public static VehicleLeaveId From(Guid value) => new(value);

    public static VehicleLeaveId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out VehicleLeaveId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new VehicleLeaveId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
