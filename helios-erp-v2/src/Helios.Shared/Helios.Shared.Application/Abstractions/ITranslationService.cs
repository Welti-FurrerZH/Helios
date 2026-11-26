using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Application.Abstractions;

/// <summary>
/// Zugriff auf die Übersetzungstabelle (Ebene 1 der Mehrsprachigkeit).
/// Aufgrund des Volumens von mehreren Millionen Einträgen ist die
/// Implementierung zwingend cachend auszuführen.
/// </summary>
public interface ITranslationService
{
    /// <summary>Liefert die Übersetzung eines Schlüssels.</summary>
    /// <param name="key">Der Übersetzungsschlüssel.</param>
    /// <param name="language">Die gewünschte Sprache.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Der übersetzte Text; bei fehlender Übersetzung der Schlüssel selbst.</returns>
    Task<string> GetAsync(string key, LanguageCode language, CancellationToken cancellationToken = default);

    /// <summary>Liefert mehrere Übersetzungen in einem Zug.</summary>
    /// <param name="keys">Die Übersetzungsschlüssel.</param>
    /// <param name="language">Die gewünschte Sprache.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Zuordnung von Schlüssel zu übersetztem Text.</returns>
    Task<IReadOnlyDictionary<string, string>> GetManyAsync(
        IEnumerable<string> keys,
        LanguageCode language,
        CancellationToken cancellationToken = default);
}
