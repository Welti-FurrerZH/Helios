using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Groups;

/// <summary>
/// Artikelgruppe der Stammdaten (Altsystem: <c>tblItemGroup</c>, Maske «Artikelgruppe»).
/// </summary>
/// <remarks>
/// <para>
/// Ein Artikel verweist auf eine Gruppe (<c>tblItem.intItemGrpID</c>). Über den Typ der Gruppe
/// unterscheiden Auftrag, Lager, Mietkonto und Fakturierung des Altsystems Verkaufs-, Miet- und
/// weitere Artikel (feste Vergleiche mit den Nummern 1, 2, 3, 4, 5 und 9 des Typs 1078); der
/// Schalter «Lagermiete» trennt dort die Lagermiete von der übrigen Miete.
/// </para>
/// <para>
/// Im Altsystem liegt die Beschreibung als mehrsprachiger Text in <c>tblTextDetail</c>
/// (<c>intText1_tx_key</c>). Hier ist sie ein einsprachiges Feld der Gruppe.
/// </para>
/// </remarks>
public sealed class ItemGroup : AuditableEntity<ItemGroupId>
{
    public const int NumberMaxLength = 50;
    public const int NameMaxLength = 200;

    /// <summary>Typnummer einer Gruppe ohne Typ (das Altsystem bietet in der Auswahl eine Zeile 0 an).</summary>
    public const int NoType = 0;

    private ItemGroup(ItemGroupId id)
        : base(id)
    {
        Number = string.Empty;
        Name = string.Empty;
        NameKey = string.Empty;
    }

    private ItemGroup()
    {
        Number = string.Empty;
        Name = string.Empty;
        NameKey = string.Empty;
    }

    /// <summary>
    /// Typ der Gruppe: die Nummer eines Werts des zentralen Typs «Artikelgruppentyp»
    /// (Gruppenschlüssel 1078; Altsystem: <c>intType</c> = <c>tblTypeMaster.intValue</c>).
    /// <see cref="NoType"/> bedeutet «kein Typ».
    /// </summary>
    public int TypeNumber { get; private set; }

    /// <summary>Nummer der Gruppe (Feld «Nr.»). Frei wählbar, darf leer sein.</summary>
    public string Number { get; private set; }

    /// <summary>Beschreibung der Gruppe, einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; }

    /// <summary>
    /// Beschreibung in Grossbuchstaben. Über sie ist die Beschreibung innerhalb eines Typs ohne
    /// Rücksicht auf Gross- und Kleinschreibung eindeutig (siehe <see cref="NormalizeNameKey"/>).
    /// </summary>
    public string NameKey { get; private set; }

    /// <summary>Reihenfolge in Listen (Feld «Sortierung»); bei gleichem Wert zählt die Beschreibung.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Schalter «Bestellbar».</summary>
    public bool IsOrderable { get; private set; }

    /// <summary>Schalter «Zubehör».</summary>
    public bool IsAccessories { get; private set; }

    /// <summary>Schalter «Lagermiete»: Artikel der Gruppe werden als Lagermiete abgerechnet.</summary>
    public bool IsWarehouseRent { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblItemGroup.intItemGrpID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static ItemGroup Create(
        ItemGroupId id,
        int typeNumber,
        string? number,
        string? name,
        int sortOrder,
        bool isOrderable,
        bool isAccessories,
        bool isWarehouseRent,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Artikelgruppe darf nicht leer sein.", nameof(id));
        }

        var group = new ItemGroup(id) { LegacyId = legacyId };
        group.Change(typeNumber, number, name, sortOrder, isOrderable, isAccessories, isWarehouseRent);
        return group;
    }

    /// <summary>Ändert alle Angaben der Gruppe.</summary>
    public void Change(
        int typeNumber,
        string? number,
        string? name,
        int sortOrder,
        bool isOrderable,
        bool isAccessories,
        bool isWarehouseRent)
    {
        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt die Gruppe unverändert.
        if (typeNumber < 0)
        {
            throw new BusinessRuleViolationException(
                "item.group.type_negative",
                "Der Typ der Artikelgruppe darf nicht negativ sein.");
        }

        var newNumber = Limit(
            (number ?? string.Empty).Trim(), NumberMaxLength, "item.group.number_too_long", "Die Nummer");
        var newName = Limit(
            NormalizeName(name), NameMaxLength, "item.group.name_too_long", "Die Beschreibung");

        TypeNumber = typeNumber;
        Number = newNumber;
        Name = newName;
        NameKey = NormalizeNameKey(newName);
        SortOrder = sortOrder;
        IsOrderable = isOrderable;
        IsAccessories = isAccessories;
        IsWarehouseRent = isWarehouseRent;
    }

    /// <summary>
    /// Bringt eine Beschreibung in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche
    /// und mehrfacher Leerraum werden zu einem Leerzeichen (im Altsystem war das Feld mehrzeilig).
    /// </summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Vergleichsschlüssel einer Beschreibung: normalisiert und in Grossbuchstaben.</summary>
    public static string NormalizeNameKey(string? name) => NormalizeName(name).ToUpperInvariant();

    private static string Limit(string value, int maxLength, string rule, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return value;
    }
}
