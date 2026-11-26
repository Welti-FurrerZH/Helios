using Helios.Modules.Address.Domain.Countries;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Application.Countries;

/// <summary>Name eines Landes in einer Sprache.</summary>
/// <param name="Language">Sprachcode nach ISO 639-1: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
/// <param name="Name">Name des Landes in dieser Sprache.</param>
public sealed record CountryNameDto(string Language, string Name);

/// <summary>
/// Land für die Verwendung in anderen Masken und Modulen (Auswahllisten, Adressblöcke,
/// Dokumente). Enthält die Namen aller Sprachen, damit ein Dokument in seiner Sprache
/// geschrieben werden kann.
/// </summary>
/// <param name="LegacyId">Schlüssel im Altsystem; damit ordnen Datenübernahmen alte Verweise (<c>intCountryID</c>) zu.</param>
/// <param name="IsoAlpha2">ISO 3166-1 Alpha-2, z. B. «CH»; leer, wenn keiner erfasst ist. Nicht zwingend eindeutig.</param>
/// <param name="IsoAlpha3">ISO 3166-1 Alpha-3, z. B. «CHE»; leer, wenn keiner erfasst ist.</param>
/// <param name="AddressCode">Länderkennzeichen für die Anschrift; leer, wenn keines erfasst ist.</param>
/// <param name="IsoNumeric">Numerischer Code nach ISO 3166-1, z. B. 756.</param>
/// <param name="PhonePrefix">Telefonvorwahl; leer, wenn keine erfasst ist.</param>
/// <param name="Name">Name in der verlangten Sprache (ohne Angabe: Deutsch); fehlt er dort, der deutsche Name.</param>
/// <param name="IsDeleted">Das Land ist gelöscht und steht nicht mehr zur Auswahl; bestehende Verweise bleiben lesbar.</param>
/// <param name="Names">Deutsch zuerst, danach die erfassten Übersetzungen.</param>
public sealed record CountryOptionDto(
    Guid Id,
    int? LegacyId,
    string IsoAlpha2,
    string IsoAlpha3,
    string AddressCode,
    int? IsoNumeric,
    string PhonePrefix,
    string Name,
    bool IsDeleted,
    IReadOnlyList<CountryNameDto> Names)
{
    /// <summary>Name in der gewünschten Sprache; fehlt er dort, auf Deutsch.</summary>
    public string NameIn(LanguageCode language)
    {
        var own = Names.FirstOrDefault(entry => entry.Language == language.Value);
        if (own is not null && own.Name.Length > 0)
        {
            return own.Name;
        }

        return Names.FirstOrDefault(entry => entry.Language == LanguageCode.Default.Value)?.Name ?? string.Empty;
    }
}

internal static class CountryMapping
{
    public static CountryOptionDto ToOptionDto(this Country country, LanguageCode language) =>
        new(
            country.Id.Value,
            country.LegacyId,
            country.IsoAlpha2,
            country.IsoAlpha3,
            country.AddressCode,
            country.IsoNumeric,
            country.PhonePrefix,
            country.NameIn(language),
            country.IsDeleted,
            country.GetNames().Select(entry => new CountryNameDto(entry.Language.Value, entry.Name)).ToList());
}
