using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Domain.Checklists;

/// <summary>Identität einer Projektcheckliste.</summary>
public readonly record struct ProjectChecklistId(Guid Value) : IGuidStronglyTypedId<ProjectChecklistId>
{
    public static ProjectChecklistId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ProjectChecklistId New() => new(Guid.CreateVersion7());

    public static ProjectChecklistId From(Guid value) => new(value);

    public static ProjectChecklistId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ProjectChecklistId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ProjectChecklistId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Punktes innerhalb einer Projektcheckliste.</summary>
public readonly record struct ProjectChecklistStepId(Guid Value) : IGuidStronglyTypedId<ProjectChecklistStepId>
{
    public static ProjectChecklistStepId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ProjectChecklistStepId New() => new(Guid.CreateVersion7());

    public static ProjectChecklistStepId From(Guid value) => new(value);

    public static ProjectChecklistStepId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ProjectChecklistStepId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ProjectChecklistStepId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
