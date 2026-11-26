using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Departments;

/// <summary>Identität eines Bereichs.</summary>
public readonly record struct DepartmentId(Guid Value) : IGuidStronglyTypedId<DepartmentId>
{
    public static DepartmentId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static DepartmentId New() => new(Guid.CreateVersion7());

    public static DepartmentId From(Guid value) => new(value);

    public static DepartmentId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out DepartmentId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new DepartmentId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Sparte innerhalb eines Bereichs.</summary>
public readonly record struct DepartmentBranchId(Guid Value) : IGuidStronglyTypedId<DepartmentBranchId>
{
    public static DepartmentBranchId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static DepartmentBranchId New() => new(Guid.CreateVersion7());

    public static DepartmentBranchId From(Guid value) => new(value);

    public static DepartmentBranchId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out DepartmentBranchId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new DepartmentBranchId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Standorts innerhalb eines Bereichs.</summary>
public readonly record struct DepartmentLocationId(Guid Value) : IGuidStronglyTypedId<DepartmentLocationId>
{
    public static DepartmentLocationId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static DepartmentLocationId New() => new(Guid.CreateVersion7());

    public static DepartmentLocationId From(Guid value) => new(value);

    public static DepartmentLocationId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out DepartmentLocationId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new DepartmentLocationId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
