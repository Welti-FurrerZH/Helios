using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Domain.Templates;

/// <summary>Identität einer Druckvorlage.</summary>
public readonly record struct TemplateId(Guid Value) : IGuidStronglyTypedId<TemplateId>
{
    public static TemplateId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static TemplateId New() => new(Guid.CreateVersion7());

    public static TemplateId From(Guid value) => new(value);

    public static TemplateId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out TemplateId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new TemplateId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
