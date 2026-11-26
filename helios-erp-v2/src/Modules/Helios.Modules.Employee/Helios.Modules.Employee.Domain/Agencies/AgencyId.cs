using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Agencies;

/// <summary>Identität einer Agentur.</summary>
public readonly record struct AgencyId(Guid Value) : IGuidStronglyTypedId<AgencyId>
{
    public static AgencyId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static AgencyId New() => new(Guid.CreateVersion7());

    public static AgencyId From(Guid value) => new(value);

    public static AgencyId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out AgencyId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new AgencyId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
