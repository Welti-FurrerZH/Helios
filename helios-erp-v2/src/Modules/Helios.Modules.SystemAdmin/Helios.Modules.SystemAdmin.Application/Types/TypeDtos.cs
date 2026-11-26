using Helios.Modules.SystemAdmin.Domain.Types;

namespace Helios.Modules.SystemAdmin.Application.Types;

/// <summary>Wert eines Typs, wie die Maske «Typen» ihn zeigt.</summary>
/// <param name="Number">Nummer des Werts im Typ (Feld «Wert»); steht nach dem Anlegen fest.</param>
/// <param name="Name">Beschreibung in Deutsch.</param>
/// <param name="Translations">Beschreibung in weiteren Sprachen je Sprachcode; nur zur Anzeige.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record TypeValueDto(
    Guid Id,
    int Number,
    string Name,
    string Abbreviation,
    IReadOnlyDictionary<string, string> Translations,
    uint Version);

/// <summary>Typ mit seinen nicht gelöschten Werten, sortiert nach Beschreibung.</summary>
/// <param name="Key">Fester Schlüssel, über den andere Masken die Werte des Typs lesen.</param>
/// <param name="NextNumber">Vorschlag für die Nummer eines neuen Werts.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record TypeGroupDto(
    Guid Id,
    int Key,
    string Name,
    int NextNumber,
    uint Version,
    IReadOnlyList<TypeValueDto> Values);

/// <summary>Eintrag einer Auswahlliste, wie andere Masken ihn aus einem Typ lesen.</summary>
/// <param name="Number">Nummer des Werts; diese Nummer speichert der Datensatz, der den Wert verwendet.</param>
/// <param name="Name">Beschreibung in der verlangten Sprache, sonst in Deutsch.</param>
/// <param name="IsDeleted">
/// Der Wert ist gelöscht. Er erscheint nur, wenn gelöschte Werte ausdrücklich verlangt sind,
/// und dient dann dazu, die Nummer in einem alten Datensatz noch zu beschriften.
/// </param>
public sealed record TypeValueItem(Guid Id, int Number, string Name, string Abbreviation, bool IsDeleted);

internal static class TypeMapping
{
    public static TypeGroupDto ToDto(this TypeGroup group) =>
        new(
            group.Id.Value,
            group.Key,
            group.Name,
            group.NextNumber(),
            group.Version,
            group.ActiveValues
                .OrderBy(value => value.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(value => value.Number)
                .Select(value => new TypeValueDto(
                    value.Id.Value,
                    value.Number,
                    value.Name,
                    value.Abbreviation,
                    value.Translations,
                    value.Version))
                .ToList());
}
