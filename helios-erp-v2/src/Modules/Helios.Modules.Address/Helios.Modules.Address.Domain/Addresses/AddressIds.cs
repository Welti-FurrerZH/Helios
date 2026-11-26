using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Domain.Addresses;

/// <summary>
/// Identität einer Adresse der Stammdaten. Kunde, Mitarbeiter, Offerte, Auftrag und Rechnung
/// speichern diese Id; sie ändert sich nie.
/// </summary>
public readonly record struct AddressEntryId(Guid Value) : IGuidStronglyTypedId<AddressEntryId>
{
    public static AddressEntryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static AddressEntryId New() => new(Guid.CreateVersion7());

    public static AddressEntryId From(Guid value) => new(value);

    public static AddressEntryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out AddressEntryId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new AddressEntryId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>
/// Identität einer Kontaktperson einer Adresse. Dokumente (Offerte, Rechnung) speichern diese
/// Id; sie bleibt auch bestehen, wenn die Kontaktperson gelöscht wird.
/// </summary>
public readonly record struct AddressContactId(Guid Value) : IGuidStronglyTypedId<AddressContactId>
{
    public static AddressContactId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static AddressContactId New() => new(Guid.CreateVersion7());

    public static AddressContactId From(Guid value) => new(value);

    public static AddressContactId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out AddressContactId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new AddressContactId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
