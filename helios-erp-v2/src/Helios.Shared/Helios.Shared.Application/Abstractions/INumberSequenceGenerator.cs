namespace Helios.Shared.Application.Abstractions;

/// <summary>
/// Erzeugt lückenlose, mandantenspezifische Nummernkreise für Angebote,
/// Aufträge, Rechnungen und Lieferscheine.
/// </summary>
public interface INumberSequenceGenerator
{
    /// <summary>Ermittelt die nächste Nummer eines Nummernkreises.</summary>
    /// <param name="sequenceName">Name des Nummernkreises, z. B. <c>invoice</c>.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die formatierte nächste Nummer.</returns>
    Task<string> NextAsync(string sequenceName, CancellationToken cancellationToken = default);

    /// <summary>Reserviert einen Block aufeinanderfolgender Nummern (Massenverarbeitung).</summary>
    /// <param name="sequenceName">Name des Nummernkreises.</param>
    /// <param name="count">Anzahl der zu reservierenden Nummern.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die reservierten Nummern in aufsteigender Reihenfolge.</returns>
    Task<IReadOnlyList<string>> NextBatchAsync(
        string sequenceName,
        int count,
        CancellationToken cancellationToken = default);
}
