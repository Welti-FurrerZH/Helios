using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Domain.TextDocuments;

/// <summary>Identität einer Gruppe von Dokumenten.</summary>
public readonly record struct TextDocumentGroupId(Guid Value) : IGuidStronglyTypedId<TextDocumentGroupId>
{
    public static TextDocumentGroupId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static TextDocumentGroupId New() => new(Guid.CreateVersion7());

    public static TextDocumentGroupId From(Guid value) => new(value);

    public static TextDocumentGroupId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out TextDocumentGroupId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new TextDocumentGroupId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Dokuments.</summary>
public readonly record struct TextDocumentId(Guid Value) : IGuidStronglyTypedId<TextDocumentId>
{
    public static TextDocumentId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static TextDocumentId New() => new(Guid.CreateVersion7());

    public static TextDocumentId From(Guid value) => new(value);

    public static TextDocumentId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out TextDocumentId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new TextDocumentId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
