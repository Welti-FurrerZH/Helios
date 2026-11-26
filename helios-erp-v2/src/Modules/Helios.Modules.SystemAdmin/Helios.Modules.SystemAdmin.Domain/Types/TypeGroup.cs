using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Types;

/// <summary>
/// Typ der Stammdaten mit seinen Werten, z. B. «Artikelgruppentyp» mit «Verkauf»,
/// «Dienstleistung», «Miete».
/// </summary>
/// <remarks>
/// <para>
/// Im Altsystem liegen Typen und Werte gemeinsam in <c>tblTypeMaster</c>: Zeilen mit
/// <c>intParentID = -1</c> sind Typen, Zeilen mit <c>intParentID</c> = Id des Typs sind seine
/// Werte. Tiefer verschachtelt ist dort nichts. Hier sind es ein Aggregat und seine
/// Kind-Entitäten.
/// </para>
/// <para>
/// Andere Masken lesen die Werte eines Typs über dessen <see cref="Key"/>. Für übernommene
/// Typen ist das die Id des Altsystems (z. B. 1078), auf die sich dort Masken und Prozeduren
/// fest beziehen. Der Schlüssel ändert sich nie.
/// </para>
/// </remarks>
public sealed class TypeGroup : AuditableEntity<TypeGroupId>
{
    public const int NameMaxLength = 200;

    /// <summary>
    /// Erster Schlüssel für Typen, die im neuen System angelegt werden. Liegt weit über den
    /// Schlüsseln des Altsystems (dort vierstellig), damit sich beide nie überschneiden.
    /// </summary>
    public const int FirstNewKey = 100_000;

    private readonly List<TypeValue> _values = [];

    private TypeGroup(TypeGroupId id)
        : base(id)
    {
        Name = string.Empty;
    }

    private TypeGroup()
    {
        Name = string.Empty;
    }

    /// <summary>Fester Schlüssel des Typs; je Firma eindeutig, auch unter gelöschten Typen.</summary>
    public int Key { get; private set; }

    /// <summary>Beschreibung des Typs in Deutsch, z. B. «Mengeneinheit».</summary>
    public string Name { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTypeMaster.intTypeID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Werte einschliesslich der gelöschten (Historie).</summary>
    public IReadOnlyCollection<TypeValue> Values => _values.AsReadOnly();

    /// <summary>Die nicht gelöschten Werte.</summary>
    public IEnumerable<TypeValue> ActiveValues => _values.Where(value => !value.IsDeleted);

    public static TypeGroup Create(TypeGroupId id, int key, string? name, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Typs darf nicht leer sein.", nameof(id));
        }

        if (key <= 0)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.type.key_invalid",
                "Der Schlüssel des Typs muss grösser als 0 sein.");
        }

        var group = new TypeGroup(id) { Key = key, LegacyId = legacyId };
        group.Rename(name);
        return group;
    }

    /// <summary>Ändert die Beschreibung. Der Schlüssel bleibt.</summary>
    public void Rename(string? name)
    {
        Name = Text.Required(name, NameMaxLength, "systemadmin.type.name_invalid", "Die Beschreibung des Typs");
    }

    /// <summary>
    /// Nächste freie Nummer für einen neuen Wert: die höchste je vergebene plus 1, auch wenn
    /// der Wert mit der höchsten Nummer gelöscht ist.
    /// </summary>
    public int NextNumber() => _values.Count == 0 ? 1 : _values.Max(value => value.Number) + 1;

    /// <summary>Fügt einen Wert hinzu. Eine Nummer wird im Typ nur einmal vergeben.</summary>
    public TypeValue AddValue(TypeValueId id, int number, string? name, string? abbreviation, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Werts darf nicht leer sein.", nameof(id));
        }

        if (_values.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(
                "systemadmin.type.value_duplicate",
                "Dieser Wert ist bereits vorhanden.");
        }

        var taken = _values.FirstOrDefault(existing => existing.Number == number);
        if (taken is not null)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.type.value_number_taken",
                taken.IsDeleted
                    ? $"Der Wert {number} war in diesem Typ bereits vergeben (inzwischen gelöscht) und wird nicht neu vergeben."
                    : $"Der Wert {number} ist in diesem Typ bereits vergeben.");
        }

        var value = new TypeValue(id, number, name, abbreviation, legacyId);
        _values.Add(value);
        return value;
    }

    /// <summary>Ändert Beschreibung und Abkürzung eines nicht gelöschten Werts. Die Nummer bleibt.</summary>
    public void ChangeValue(TypeValueId valueId, string? name, string? abbreviation)
    {
        FindActiveValue(valueId).Change(name, abbreviation);
    }

    /// <summary>
    /// Setzt die Beschreibung eines Werts in einer weiteren Sprache (z. B. «en-GB»); ein leerer
    /// Text entfernt sie. Gilt auch für gelöschte Werte (Datenübernahme).
    /// </summary>
    public void SetValueTranslation(TypeValueId valueId, string? language, string? text)
    {
        var value = _values.FirstOrDefault(entry => entry.Id == valueId)
            ?? throw ValueNotFound();
        value.SetTranslation(language, text);
    }

    /// <summary>Löscht einen Wert. Er bleibt als Historie erhalten, seine Nummer bleibt belegt.</summary>
    public void RemoveValue(TypeValueId valueId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveValue(valueId).MarkDeleted(removedAt, removedBy);
    }

    /// <summary>Löscht alle aktiven Werte, z. B. wenn der Typ selbst gelöscht wird.</summary>
    public void RemoveAllValues(DateTimeOffset removedAt, string removedBy)
    {
        foreach (var value in _values.Where(entry => !entry.IsDeleted))
        {
            value.MarkDeleted(removedAt, removedBy);
        }
    }

    private TypeValue FindActiveValue(TypeValueId valueId) =>
        _values.FirstOrDefault(value => value.Id == valueId && !value.IsDeleted)
        ?? throw ValueNotFound();

    private static BusinessRuleViolationException ValueNotFound() =>
        new("systemadmin.type.value_not_found", "Der Wert wurde nicht gefunden oder ist bereits gelöscht.");
}
