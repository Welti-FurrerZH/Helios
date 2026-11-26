using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Application.Salutations;

/// <summary>Texte einer Anrede in einer Sprache.</summary>
/// <param name="Language">Sprachcode nach ISO 639-1: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
/// <param name="Name">Anrede, z. B. «Herr».</param>
/// <param name="LetterForm">Briefanrede, z. B. «Sehr geehrter Herr».</param>
public sealed record SalutationTextDto(string Language, string Name, string LetterForm);

/// <summary>Anrede, wie die Maske «Anrede» sie zeigt und bearbeitet.</summary>
/// <param name="Name">Anrede auf Deutsch.</param>
/// <param name="LetterForm">Briefanrede auf Deutsch.</param>
/// <param name="IsImpersonal">Unpersönliche Anrede: Briefanrede ohne Namen, keine Anrede im Adressblock.</param>
/// <param name="Translations">Erfasste Übersetzungen (Französisch, Italienisch, Englisch); Sprachen ohne Text fehlen.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record SalutationDto(
    Guid Id,
    string Name,
    string LetterForm,
    bool IsImpersonal,
    IReadOnlyList<SalutationTextDto> Translations,
    uint Version);

/// <summary>
/// Anrede für die Verwendung in anderen Masken und Modulen (Auswahllisten, Adressblöcke,
/// Dokumente). Enthält die Texte aller Sprachen, damit ein Dokument in seiner Sprache
/// geschrieben werden kann.
/// </summary>
/// <param name="LegacyId">Schlüssel im Altsystem; damit ordnen Datenübernahmen alte Verweise (<c>intSalutationID</c>) zu.</param>
/// <param name="IsImpersonal">Unpersönliche Anrede: Briefanrede ohne Namen, keine Anrede im Adressblock.</param>
/// <param name="IsDeleted">Die Anrede ist gelöscht und steht nicht mehr zur Auswahl; bestehende Verweise bleiben lesbar.</param>
/// <param name="Texts">Deutsch zuerst, danach die erfassten Übersetzungen.</param>
public sealed record SalutationOptionDto(
    Guid Id,
    int? LegacyId,
    bool IsImpersonal,
    bool IsDeleted,
    IReadOnlyList<SalutationTextDto> Texts)
{
    /// <summary>Anrede in der gewünschten Sprache; fehlt sie dort, auf Deutsch.</summary>
    public string NameIn(LanguageCode language) => Pick(language, text => text.Name);

    /// <summary>Briefanrede in der gewünschten Sprache; fehlt sie dort, auf Deutsch.</summary>
    public string LetterFormIn(LanguageCode language) => Pick(language, text => text.LetterForm);

    private string Pick(LanguageCode language, Func<SalutationTextDto, string> field)
    {
        var own = Texts.FirstOrDefault(text => text.Language == language.Value);
        if (own is not null && field(own).Length > 0)
        {
            return field(own);
        }

        var fallback = Texts.FirstOrDefault(text => text.Language == LanguageCode.Default.Value);
        return fallback is null ? string.Empty : field(fallback);
    }
}

internal static class SalutationMapping
{
    public static SalutationDto ToDto(this Salutation salutation) =>
        new(
            salutation.Id.Value,
            salutation.Name,
            salutation.LetterForm,
            salutation.IsImpersonal,
            salutation.GetTranslations().Select(ToDto).ToList(),
            salutation.Version);

    public static SalutationOptionDto ToOptionDto(this Salutation salutation) =>
        new(
            salutation.Id.Value,
            salutation.LegacyId,
            salutation.IsImpersonal,
            salutation.IsDeleted,
            salutation.GetTexts().Select(ToDto).ToList());

    private static SalutationTextDto ToDto(SalutationText text) => new(text.Language.Value, text.Name, text.LetterForm);
}
