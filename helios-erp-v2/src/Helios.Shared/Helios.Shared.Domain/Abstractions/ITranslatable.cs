using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Domain.Abstractions;

/// <summary>
/// Kennzeichnet eine Entität, deren Bezeichnung in mehreren Systemsprachen
/// vorliegt (Ebene 2 der Helios-Mehrsprachigkeit: Stammdaten-Übersetzungen).
/// </summary>
public interface ITranslatable
{
    /// <summary>
    /// Liefert die Übersetzung in der gewünschten Sprache. Fehlt sie, ist auf
    /// <see cref="LanguageCode.Default"/> zurückzufallen.
    /// </summary>
    /// <param name="language">Die gewünschte Sprache.</param>
    /// <returns>Der übersetzte Text.</returns>
    string GetTranslation(LanguageCode language);
}
