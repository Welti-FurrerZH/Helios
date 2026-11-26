using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Domain.Dossiers;

/// <summary>Identität eines Dossiers (Altsystem: <c>tblProject.intProjectID</c>).</summary>
public readonly record struct DossierId(Guid Value) : IGuidStronglyTypedId<DossierId>
{
    public static DossierId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static DossierId New() => new(Guid.CreateVersion7());

    public static DossierId From(Guid value) => new(value);

    public static DossierId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out DossierId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new DossierId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
