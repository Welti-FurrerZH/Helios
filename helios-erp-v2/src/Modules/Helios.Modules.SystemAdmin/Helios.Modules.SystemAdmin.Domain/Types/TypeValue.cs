using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Types;

/// <summary>
/// Wert eines Typs, z. B. «Dienstleistung» (Wert 2) im Typ «Artikelgruppentyp».
/// </summary>
/// <remarks>
/// <para>
/// Entspricht im Altsystem einer Zeile in <c>tblTypeMaster</c> mit <c>intParentID</c> = Id
/// des Typs. Andere Tabellen speichern nicht die Id der Zeile, sondern die Nummer
/// (<c>intValue</c>). Die Nummer steht deshalb nach dem Anlegen fest und wird auch nach dem
/// Löschen des Werts nicht neu vergeben: ein alter Beleg zeigt sonst einen falschen Text.
/// </para>
/// <para>
/// Gelöschte Werte bleiben erhalten (Altsystem: <c>dbStatus = 'D'</c>), damit sich die Nummer
/// in alten Datensätzen weiterhin auflösen lässt.
/// </para>
/// </remarks>
public sealed class TypeValue : Entity<TypeValueId>, IAuditable, IAuditStamp
{
    public const int NameMaxLength = 200;
    public const int AbbreviationMaxLength = 20;
    public const int LanguageMaxLength = 10;

    private static readonly IReadOnlyDictionary<string, string> NoTranslations =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    internal TypeValue(TypeValueId id, int number, string? name, string? abbreviation, int? legacyId)
        : base(id)
    {
        if (number < 0)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.type.value_number_negative",
                "Der Wert darf nicht negativ sein.");
        }

        Number = number;
        LegacyId = legacyId;
        Name = string.Empty;
        Abbreviation = string.Empty;
        Translations = NoTranslations;
        Change(name, abbreviation);
    }

    private TypeValue()
    {
        Name = string.Empty;
        Abbreviation = string.Empty;
        Translations = NoTranslations;
    }

    /// <summary>
    /// Nummer des Werts innerhalb seines Typs (Feld «Wert», Altsystem <c>intValue</c>). Diese
    /// Nummer speichern die Datensätze, die den Wert verwenden.
    /// </summary>
    public int Number { get; private set; }

    /// <summary>Beschreibung in Deutsch (Feld «Beschreibung»).</summary>
    public string Name { get; private set; }

    /// <summary>Abkürzung (Feld «Abk.»), z. B. «FE» für Ferien. Darf leer sein.</summary>
    public string Abbreviation { get; private set; }

    /// <summary>
    /// Beschreibung in weiteren Sprachen, je Sprachcode (z. B. «en-GB»). Die Oberfläche ist
    /// vorerst nur deutsch; die Texte werden für Dokumente in der Sprache des Empfängers gebraucht.
    /// </summary>
    public IReadOnlyDictionary<string, string> Translations { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTypeMaster.intTypeID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Versionsmarke der Zeile für die Erkennung gleichzeitiger Änderungen (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    // Jeder Wert trägt wie im Altsystem eigene Audit-Angaben.
    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>
    /// Beschreibung in der gewünschten Sprache. Fehlt der Text in dieser Sprache, gilt der
    /// deutsche (Altsystem: <c>udf_SYST_GetOneTypeMasterText</c>). Verglichen wird zuerst der
    /// ganze Sprachcode, dann nur die Sprache: «en» findet auch «en-GB».
    /// </summary>
    public string NameIn(string? language)
    {
        var wanted = (language ?? string.Empty).Trim();
        if (wanted.Length == 0 || Translations.Count == 0)
        {
            return Name;
        }

        if (Translations.TryGetValue(wanted, out var exact) && exact.Length > 0)
        {
            return exact;
        }

        var primary = PrimaryLanguage(wanted);
        foreach (var (code, text) in Translations.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (text.Length > 0 && string.Equals(PrimaryLanguage(code), primary, StringComparison.OrdinalIgnoreCase))
            {
                return text;
            }
        }

        return Name;
    }

    internal void Change(string? name, string? abbreviation)
    {
        Name = Text.Required(name, NameMaxLength, "systemadmin.type.value_name_invalid", "Die Beschreibung des Werts");
        Abbreviation = Text.Limit(abbreviation, AbbreviationMaxLength, "systemadmin.type.value_abbreviation_too_long", "Die Abkürzung");
    }

    /// <summary>Setzt den Text einer weiteren Sprache; ein leerer Text entfernt ihn.</summary>
    internal void SetTranslation(string? language, string? text)
    {
        var code = Text.Required(language, LanguageMaxLength, "systemadmin.type.language_invalid", "Der Sprachcode");
        var value = Text.Limit(text, NameMaxLength, "systemadmin.type.value_name_invalid", "Die Beschreibung des Werts");

        // Immer ein neues Verzeichnis: so erkennt der Speicher die Änderung zuverlässig.
        var next = new Dictionary<string, string>(Translations, StringComparer.OrdinalIgnoreCase);
        if (value.Length == 0)
        {
            next.Remove(code);
        }
        else
        {
            next[code] = value;
        }

        Translations = next;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    private static string PrimaryLanguage(string code)
    {
        var separator = code.Replace('_', '-').IndexOf('-', StringComparison.Ordinal);
        return separator < 0 ? code : code[..separator];
    }
}
