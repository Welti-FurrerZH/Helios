using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Domain.Countries;

/// <summary>
/// Land der Stammdaten. Firma, Adressen, Lager, Mitarbeiter und Zollangaben verweisen darauf.
/// </summary>
/// <remarks>
/// <para>
/// Im Altsystem ist <c>tblCountry</c> eine Tabelle ohne Pflegemaske (keine Prozedur schreibt
/// sie); die Masken laden sie über <c>usp_COMM_GetCountry</c> als Auswahlliste. Auch hier gibt
/// es deshalb vorerst keine Anwendungsfälle zum Anlegen, Ändern oder Löschen: Länder kommen
/// über die Datenübernahme.
/// </para>
/// <para>
/// Das Altsystem führt je Land nur einen Namen (<c>strCountryName</c>, deutsch). Dokumente
/// nennen das Land in der Sprache des Empfängers; die Namen werden deshalb wie bei der Anrede
/// je Sprache geführt: Deutsch in <see cref="Name"/>, die übrigen Systemsprachen als Übersetzung.
/// </para>
/// <para>
/// Die Codes werden so geführt, wie sie sind: Sie dürfen fehlen und müssen nicht eindeutig
/// sein, damit Altdaten unverändert übernommen werden können. Ob der Alpha-2-Code gültig ist,
/// sagt <see cref="TryGetCode"/>.
/// </para>
/// </remarks>
public sealed class Country : AuditableEntity<CountryId>
{
    public const int NameMaxLength = 100;
    public const int IsoAlpha2MaxLength = 2;
    public const int IsoAlpha3MaxLength = 10;
    public const int AddressCodeMaxLength = 5;
    public const int PhonePrefixMaxLength = 50;

    private Country(CountryId id)
        : base(id)
    {
    }

    private Country()
    {
    }

    /// <summary>Sprachen, für die neben Deutsch ein Name geführt wird.</summary>
    public static IReadOnlyList<LanguageCode> TranslationLanguages { get; } = [LanguageCode.Fr, LanguageCode.It, LanguageCode.En];

    /// <summary>Name auf Deutsch, z. B. «Schweiz» (Altsystem: <c>strCountryName</c>).</summary>
    public string Name { get; private set; } = string.Empty;

    public string NameFr { get; private set; } = string.Empty;

    public string NameIt { get; private set; } = string.Empty;

    public string NameEn { get; private set; } = string.Empty;

    /// <summary>
    /// Ländercode nach ISO 3166-1 Alpha-2, z. B. «CH» (Altsystem: <c>strISOCode2</c>). Steht im
    /// Adressblock vor der Postleitzahl («CH-8000 Zürich»). Leer, wenn keiner erfasst ist.
    /// </summary>
    public string IsoAlpha2 { get; private set; } = string.Empty;

    /// <summary>
    /// Ländercode nach ISO 3166-1 Alpha-3, z. B. «CHE» (Altsystem: <c>strISOCode</c>). Steht in
    /// den Auswahllisten neben dem Namen und auf den Zolllisten. Das Altsystem lässt bis zu zehn
    /// Zeichen zu; der Wert wird nicht auf drei Buchstaben geprüft.
    /// </summary>
    public string IsoAlpha3 { get; private set; } = string.Empty;

    /// <summary>
    /// Länderkennzeichen für die Anschrift, z. B. «CH» oder «D» (Altsystem: <c>strAddrCode</c>).
    /// </summary>
    public string AddressCode { get; private set; } = string.Empty;

    /// <summary>Numerischer Ländercode nach ISO 3166-1, z. B. 756 (Altsystem: <c>intISONo</c>).</summary>
    public int? IsoNumeric { get; private set; }

    /// <summary>Telefonvorwahl des Landes, z. B. «+41» (Altsystem: <c>strCountryCode</c>).</summary>
    public string PhonePrefix { get; private set; } = string.Empty;

    /// <summary>Schlüssel im Altsystem (<c>tblCountry.intCountryID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// Legt ein Land an. Leere Namen und Codes sind zulässig, damit Altdaten unverändert
    /// übernommen werden können. Codes werden in Grossbuchstaben geführt.
    /// </summary>
    public static Country Create(
        CountryId id,
        string? name,
        string? isoAlpha2,
        string? isoAlpha3,
        string? addressCode = null,
        int? isoNumeric = null,
        string? phonePrefix = null,
        IEnumerable<CountryName>? translations = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Landes darf nicht leer sein.", nameof(id));
        }

        var byLanguage = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var translation in translations ?? [])
        {
            var language = translation.Language.Value;
            if (language == LanguageCode.Default.Value)
            {
                throw new BusinessRuleViolationException(
                    "address.country.translation_in_default_language",
                    "Der deutsche Name steht im Feld «Name», nicht bei den Übersetzungen.");
            }

            var text = Limit(translation.Name, NameMaxLength, "address.country.name_too_long", $"Der Name ({language})");
            if (!byLanguage.TryAdd(language, text))
            {
                throw new BusinessRuleViolationException(
                    "address.country.translation_duplicate",
                    $"Für die Sprache «{language}» ist mehr als ein Name angegeben.");
            }
        }

        return new Country(id)
        {
            Name = Limit(name, NameMaxLength, "address.country.name_too_long", "Der Name"),
            NameFr = byLanguage.GetValueOrDefault(LanguageCode.Fr.Value, string.Empty),
            NameIt = byLanguage.GetValueOrDefault(LanguageCode.It.Value, string.Empty),
            NameEn = byLanguage.GetValueOrDefault(LanguageCode.En.Value, string.Empty),
            IsoAlpha2 = Code(isoAlpha2, IsoAlpha2MaxLength, "address.country.iso_alpha2_too_long", "Der ISO-Code (2 Buchstaben)"),
            IsoAlpha3 = Code(isoAlpha3, IsoAlpha3MaxLength, "address.country.iso_alpha3_too_long", "Der ISO-Code (3 Buchstaben)"),
            AddressCode = Code(addressCode, AddressCodeMaxLength, "address.country.address_code_too_long", "Das Länderkennzeichen"),
            IsoNumeric = isoNumeric is > 0 ? isoNumeric : null,
            PhonePrefix = Limit(phonePrefix, PhonePrefixMaxLength, "address.country.phone_prefix_too_long", "Die Vorwahl"),
            LegacyId = legacyId,
        };
    }

    /// <summary>
    /// Der Alpha-2-Code als Wert des gemeinsamen Kerns. <c>false</c>, wenn keiner erfasst ist
    /// oder der erfasste nicht aus zwei Buchstaben besteht.
    /// </summary>
    public bool TryGetCode(out CountryCode code) => CountryCode.TryParse(IsoAlpha2, out code);

    /// <summary>Der Name in der gewünschten Sprache; fehlt er dort, der deutsche Name.</summary>
    public string NameIn(LanguageCode language)
    {
        var own = OwnNameIn(language);
        return own.Length > 0 ? own : Name;
    }

    /// <summary>Der in genau dieser Sprache erfasste Name, ohne Rückfall auf Deutsch.</summary>
    public string OwnNameIn(LanguageCode language) => language.Value switch
    {
        "fr" => NameFr,
        "it" => NameIt,
        "en" => NameEn,
        _ => Name,
    };

    /// <summary>Der deutsche Name und danach die erfassten Übersetzungen.</summary>
    public IReadOnlyList<CountryName> GetNames() =>
    [
        new CountryName(LanguageCode.Default, Name),
        .. TranslationLanguages
            .Select(language => new CountryName(language, OwnNameIn(language)))
            .Where(entry => entry.Name.Length > 0),
    ];

    private static string Code(string? value, int maxLength, string rule, string fieldName) =>
        Limit(value, maxLength, rule, fieldName).ToUpperInvariant();

    private static string Limit(string? value, int maxLength, string rule, string fieldName)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return trimmed;
    }
}
