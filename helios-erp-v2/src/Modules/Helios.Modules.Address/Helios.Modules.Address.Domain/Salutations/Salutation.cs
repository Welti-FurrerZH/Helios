using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Domain.Salutations;

/// <summary>
/// Anrede der Stammdaten (z. B. «Herr», «Frau», «Firma») mit ihrer Briefanrede.
/// </summary>
/// <remarks>
/// <para>
/// Im Altsystem trägt <c>tblAddrSalutation</c> nur Textschlüssel; die Texte liegen je Sprache
/// in <c>tblTextDetail</c>. Dokumente (Offerte, Auftrag, Rechnung) lesen Anrede und Briefanrede
/// in der Sprache des Dokuments. Die Texte bleiben deshalb je Sprache erhalten: Deutsch in
/// <see cref="Name"/> und <see cref="LetterForm"/>, die übrigen Systemsprachen als Übersetzung.
/// </para>
/// <para>
/// Die Prozeduren des Altsystems behandeln die Anrede mit der festen Id 6 besonders: Die
/// Briefanrede steht ohne Namen, und im Adressblock entfällt die Anrede. Diese Eigenschaft ist
/// hier das Kennzeichen <see cref="IsImpersonal"/> statt einer festen Id.
/// </para>
/// </remarks>
public sealed class Salutation : AuditableEntity<SalutationId>
{
    public const int NameMaxLength = 50;
    public const int LetterFormMaxLength = 200;

    private Salutation(SalutationId id)
        : base(id)
    {
    }

    private Salutation()
    {
    }

    /// <summary>Sprachen, für die neben Deutsch eine Übersetzung geführt wird.</summary>
    public static IReadOnlyList<LanguageCode> TranslationLanguages { get; } = [LanguageCode.Fr, LanguageCode.It, LanguageCode.En];

    /// <summary>Anrede auf Deutsch, z. B. «Herr».</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Briefanrede auf Deutsch, z. B. «Sehr geehrter Herr».</summary>
    public string LetterForm { get; private set; } = string.Empty;

    public string NameFr { get; private set; } = string.Empty;

    public string LetterFormFr { get; private set; } = string.Empty;

    public string NameIt { get; private set; } = string.Empty;

    public string LetterFormIt { get; private set; } = string.Empty;

    public string NameEn { get; private set; } = string.Empty;

    public string LetterFormEn { get; private set; } = string.Empty;

    /// <summary>
    /// Unpersönliche Anrede (z. B. «Firma»): Die Briefanrede steht ohne Namen, und im Adressblock
    /// erscheint die Anrede nicht.
    /// </summary>
    public bool IsImpersonal { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblAddrSalutation.intSalutationID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// Legt eine Anrede an. Eine leere Anrede ist hier zulässig, damit Altdaten unverändert
    /// übernommen werden können; die Anwendungsfälle verlangen sie als Pflichtfeld.
    /// </summary>
    public static Salutation Create(
        SalutationId id,
        string? name,
        string? letterForm,
        bool isImpersonal,
        IEnumerable<SalutationText>? translations = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Anrede darf nicht leer sein.", nameof(id));
        }

        var salutation = new Salutation(id) { LegacyId = legacyId };
        salutation.Change(name, letterForm, isImpersonal, translations);
        return salutation;
    }

    /// <summary>
    /// Ändert die Angaben der Anrede. Die Übersetzungen werden als Ganzes ersetzt: Eine Sprache,
    /// die nicht mitgegeben wird, hat danach keinen eigenen Text mehr.
    /// </summary>
    public void Change(string? name, string? letterForm, bool isImpersonal, IEnumerable<SalutationText>? translations = null)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Anrede unberührt.
        var germanName = Limit(name, NameMaxLength, "address.salutation.name_too_long", "Die Anrede");
        var germanLetterForm = Limit(letterForm, LetterFormMaxLength, "address.salutation.letter_form_too_long", "Die Briefanrede");

        var byLanguage = new Dictionary<string, (string Name, string LetterForm)>(StringComparer.Ordinal);
        foreach (var translation in translations ?? [])
        {
            var language = translation.Language.Value;
            if (language == LanguageCode.Default.Value)
            {
                throw new BusinessRuleViolationException(
                    "address.salutation.translation_in_default_language",
                    "Der deutsche Text steht in den Feldern «Anrede» und «Brief», nicht bei den Übersetzungen.");
            }

            var texts = (
                Limit(translation.Name, NameMaxLength, "address.salutation.name_too_long", $"Die Anrede ({language})"),
                Limit(translation.LetterForm, LetterFormMaxLength, "address.salutation.letter_form_too_long", $"Die Briefanrede ({language})"));

            if (!byLanguage.TryAdd(language, texts))
            {
                throw new BusinessRuleViolationException(
                    "address.salutation.translation_duplicate",
                    $"Für die Sprache «{language}» ist mehr als eine Übersetzung angegeben.");
            }
        }

        var none = (Name: string.Empty, LetterForm: string.Empty);
        var french = byLanguage.GetValueOrDefault(LanguageCode.Fr.Value, none);
        var italian = byLanguage.GetValueOrDefault(LanguageCode.It.Value, none);
        var english = byLanguage.GetValueOrDefault(LanguageCode.En.Value, none);

        Name = germanName;
        LetterForm = germanLetterForm;
        IsImpersonal = isImpersonal;
        NameFr = french.Name;
        LetterFormFr = french.LetterForm;
        NameIt = italian.Name;
        LetterFormIt = italian.LetterForm;
        NameEn = english.Name;
        LetterFormEn = english.LetterForm;
    }

    /// <summary>
    /// Die Texte in der gewünschten Sprache. Fehlt dort die Anrede oder die Briefanrede, gilt
    /// für dieses Feld der deutsche Text.
    /// </summary>
    /// <remarks>
    /// Das Altsystem fällt bei der Anrede auf die Sprache der Firma zurück
    /// (<c>udf_SYST_GetOneText</c>); die Briefanrede lesen seine Dokument-Prozeduren ohne
    /// Rückfall, sie bleibt dort bei fehlender Übersetzung leer. Wer genau das braucht, nimmt
    /// <see cref="OwnTextIn"/>.
    /// </remarks>
    public SalutationText TextIn(LanguageCode language)
    {
        var own = OwnTextIn(language);
        return new SalutationText(
            own.Language,
            own.Name.Length > 0 ? own.Name : Name,
            own.LetterForm.Length > 0 ? own.LetterForm : LetterForm);
    }

    /// <summary>Die in genau dieser Sprache erfassten Texte, ohne Rückfall auf Deutsch.</summary>
    public SalutationText OwnTextIn(LanguageCode language) => language.Value switch
    {
        "fr" => new SalutationText(LanguageCode.Fr, NameFr, LetterFormFr),
        "it" => new SalutationText(LanguageCode.It, NameIt, LetterFormIt),
        "en" => new SalutationText(LanguageCode.En, NameEn, LetterFormEn),
        _ => new SalutationText(LanguageCode.Default, Name, LetterForm),
    };

    /// <summary>Die Übersetzungen (ohne Deutsch), für die mindestens ein Text erfasst ist.</summary>
    public IReadOnlyList<SalutationText> GetTranslations() =>
        TranslationLanguages
            .Select(OwnTextIn)
            .Where(text => text.Name.Length > 0 || text.LetterForm.Length > 0)
            .ToList();

    /// <summary>Der deutsche Text und danach die erfassten Übersetzungen.</summary>
    public IReadOnlyList<SalutationText> GetTexts() =>
        [new SalutationText(LanguageCode.Default, Name, LetterForm), .. GetTranslations()];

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
