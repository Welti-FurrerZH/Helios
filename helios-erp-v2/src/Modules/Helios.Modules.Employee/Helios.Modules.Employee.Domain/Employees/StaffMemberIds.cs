using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Employees;

/// <summary>Identität eines Mitarbeiters.</summary>
public readonly record struct StaffMemberId(Guid Value) : IGuidStronglyTypedId<StaffMemberId>
{
    public static StaffMemberId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static StaffMemberId New() => new(Guid.CreateVersion7());

    public static StaffMemberId From(Guid value) => new(value);

    public static StaffMemberId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out StaffMemberId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new StaffMemberId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Führerscheins oder einer Bewilligung eines Mitarbeiters.</summary>
public readonly record struct StaffLicenseId(Guid Value) : IGuidStronglyTypedId<StaffLicenseId>
{
    public static StaffLicenseId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static StaffLicenseId New() => new(Guid.CreateVersion7());

    public static StaffLicenseId From(Guid value) => new(value);

    public static StaffLicenseId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out StaffLicenseId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new StaffLicenseId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Qualifikation (Funktion, Fähigkeit oder Beurteilung) eines Mitarbeiters.</summary>
public readonly record struct StaffQualificationId(Guid Value) : IGuidStronglyTypedId<StaffQualificationId>
{
    public static StaffQualificationId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static StaffQualificationId New() => new(Guid.CreateVersion7());

    public static StaffQualificationId From(Guid value) => new(value);

    public static StaffQualificationId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out StaffQualificationId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new StaffQualificationId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Absenz eines Mitarbeiters.</summary>
public readonly record struct StaffLeaveId(Guid Value) : IGuidStronglyTypedId<StaffLeaveId>
{
    public static StaffLeaveId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static StaffLeaveId New() => new(Guid.CreateVersion7());

    public static StaffLeaveId From(Guid value) => new(value);

    public static StaffLeaveId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out StaffLeaveId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new StaffLeaveId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
