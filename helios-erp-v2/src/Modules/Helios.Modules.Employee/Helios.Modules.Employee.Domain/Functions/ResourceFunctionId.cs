using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Functions;

/// <summary>Identität einer Ressourcen-Funktion.</summary>
public readonly record struct ResourceFunctionId(Guid Value) : IGuidStronglyTypedId<ResourceFunctionId>
{
    public static ResourceFunctionId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ResourceFunctionId New() => new(Guid.CreateVersion7());

    public static ResourceFunctionId From(Guid value) => new(value);

    public static ResourceFunctionId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ResourceFunctionId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ResourceFunctionId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
