namespace Helios.Shared.Application.Abstractions;

/// <summary>
/// Abstraktion über den verteilten Cache. Die Redis-Implementierung folgt in
/// der Infrastruktur-Schicht.
/// </summary>
public interface ICacheService
{
    /// <summary>Liest einen Wert aus dem Cache.</summary>
    /// <typeparam name="T">Typ des Werts.</typeparam>
    /// <param name="key">Der Cache-Schlüssel.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Der Wert oder <c>null</c>, wenn kein Eintrag existiert.</returns>
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        where T : class;

    /// <summary>Schreibt einen Wert in den Cache.</summary>
    /// <typeparam name="T">Typ des Werts.</typeparam>
    /// <param name="key">Der Cache-Schlüssel.</param>
    /// <param name="value">Der zu speichernde Wert.</param>
    /// <param name="expiration">Gültigkeitsdauer; <c>null</c> verwendet den Standardwert.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Ein Task, der den Abschluss der Operation signalisiert.</returns>
    Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
        where T : class;

    /// <summary>Entfernt einen einzelnen Eintrag.</summary>
    /// <param name="key">Der Cache-Schlüssel.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Ein Task, der den Abschluss der Operation signalisiert.</returns>
    Task RemoveAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Entfernt alle Einträge mit dem angegebenen Schlüsselpräfix.</summary>
    /// <param name="prefix">Das Schlüsselpräfix, z. B. <c>helios:tenant:{id}:</c>.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Ein Task, der den Abschluss der Operation signalisiert.</returns>
    Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default);

    /// <summary>
    /// Liest einen Wert aus dem Cache oder erzeugt ihn über die Factory und
    /// legt ihn ab (Cache-Aside-Muster).
    /// </summary>
    /// <typeparam name="T">Typ des Werts.</typeparam>
    /// <param name="key">Der Cache-Schlüssel.</param>
    /// <param name="factory">Factory zur Ermittlung des Werts bei Cache-Miss.</param>
    /// <param name="expiration">Gültigkeitsdauer; <c>null</c> verwendet den Standardwert.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Der gecachte oder neu erzeugte Wert.</returns>
    Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
        where T : class;
}
