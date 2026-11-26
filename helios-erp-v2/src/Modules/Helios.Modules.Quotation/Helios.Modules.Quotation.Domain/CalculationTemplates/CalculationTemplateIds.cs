using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.CalculationTemplates;

/// <summary>Identität eines Kalkulationsschemas in den Stammdaten.</summary>
public readonly record struct CalculationTemplateId(Guid Value) : IGuidStronglyTypedId<CalculationTemplateId>
{
    public static CalculationTemplateId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static CalculationTemplateId New() => new(Guid.CreateVersion7());

    public static CalculationTemplateId From(Guid value) => new(value);

    public static CalculationTemplateId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out CalculationTemplateId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new CalculationTemplateId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Zeile eines Kalkulationsschemas.</summary>
public readonly record struct CalculationTemplateLineId(Guid Value) : IGuidStronglyTypedId<CalculationTemplateLineId>
{
    public static CalculationTemplateLineId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static CalculationTemplateLineId New() => new(Guid.CreateVersion7());

    public static CalculationTemplateLineId From(Guid value) => new(value);

    public static CalculationTemplateLineId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out CalculationTemplateLineId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new CalculationTemplateLineId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
