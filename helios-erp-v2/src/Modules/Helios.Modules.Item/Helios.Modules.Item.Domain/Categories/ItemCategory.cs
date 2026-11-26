using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Categories;

/// <summary>
/// Artikelkategorie der Stammdaten (Altsystem: <c>tblItemCategory</c>, Maske «Artikelkategorie»).
/// </summary>
/// <remarks>
/// <para>
/// Ein Artikel verweist auf höchstens eine Kategorie (<c>tblItem.intItemCatID</c>); die
/// Kategorie erscheint dort in der Auswahlliste und in der Rechnungsauswertung nach Kategorie
/// mit ihrer Bezeichnung.
/// </para>
/// <para>
/// Im Altsystem liegt die Bezeichnung als mehrsprachiger Text in <c>tblTextDetail</c>
/// (<c>intText1_tx_key</c>). Hier ist sie ein einsprachiges Feld der Kategorie.
/// </para>
/// </remarks>
public sealed class ItemCategory : AuditableEntity<ItemCategoryId>
{
    public const int NumberMaxLength = 50;
    public const int NameMaxLength = 200;

    private ItemCategory(ItemCategoryId id)
        : base(id)
    {
        Number = string.Empty;
        Name = string.Empty;
        NameKey = string.Empty;
    }

    private ItemCategory()
    {
        Number = string.Empty;
        Name = string.Empty;
        NameKey = string.Empty;
    }

    /// <summary>Nummer der Kategorie (Feld «Nr.»). Frei wählbar, darf leer sein.</summary>
    public string Number { get; private set; }

    /// <summary>Bezeichnung der Kategorie, einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; }

    /// <summary>
    /// Bezeichnung in Grossbuchstaben. Über sie ist die Bezeichnung ohne Rücksicht auf
    /// Gross- und Kleinschreibung eindeutig (siehe <see cref="NormalizeNameKey"/>).
    /// </summary>
    public string NameKey { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblItemCategory.intItemCatID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static ItemCategory Create(ItemCategoryId id, string? number, string? name, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Artikelkategorie darf nicht leer sein.", nameof(id));
        }

        var category = new ItemCategory(id) { LegacyId = legacyId };
        category.Change(number, name);
        return category;
    }

    /// <summary>Ändert Nummer und Bezeichnung.</summary>
    public void Change(string? number, string? name)
    {
        // Erst beide Werte prüfen, dann zuweisen: Bei einem Fehler bleibt die Kategorie unverändert.
        var newNumber = Limit(
            (number ?? string.Empty).Trim(), NumberMaxLength, "item.category.number_too_long", "Die Nummer");
        var newName = Limit(
            NormalizeName(name), NameMaxLength, "item.category.name_too_long", "Die Bezeichnung");

        Number = newNumber;
        Name = newName;
        NameKey = NormalizeNameKey(newName);
    }

    /// <summary>
    /// Bringt eine Bezeichnung in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche
    /// und mehrfacher Leerraum werden zu einem Leerzeichen (im Altsystem war das Feld mehrzeilig).
    /// </summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Vergleichsschlüssel einer Bezeichnung: normalisiert und in Grossbuchstaben.</summary>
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
