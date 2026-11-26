using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Domain.DossierSteps;

/// <summary>Identität eines Schritts einer Dossier- oder Auftrags-Checkliste.</summary>
public readonly record struct DossierStepId(Guid Value) : IGuidStronglyTypedId<DossierStepId>
{
    public static DossierStepId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static DossierStepId New() => new(Guid.CreateVersion7());

    public static DossierStepId From(Guid value) => new(value);

    public static DossierStepId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out DossierStepId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new DossierStepId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
