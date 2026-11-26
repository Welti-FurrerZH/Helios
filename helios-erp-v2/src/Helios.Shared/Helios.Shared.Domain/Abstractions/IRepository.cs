using Helios.Shared.Domain.Primitives;

namespace Helios.Shared.Domain.Abstractions;

/// <summary>
/// Generisches Repository für Aggregate-Wurzeln. Modulspezifische Repositories
/// erweitern dieses Interface um fachliche Abfragen.
/// </summary>
/// <typeparam name="TEntity">Der Aggregate-Typ.</typeparam>
/// <typeparam name="TId">Der Typ des Identifikators.</typeparam>
public interface IRepository<TEntity, in TId>
    where TEntity : AggregateRoot<TId>
    where TId : notnull
{
    /// <summary>Lädt ein Aggregat anhand seiner Identität.</summary>
    /// <param name="id">Der Identifikator.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das Aggregat oder <c>null</c>, wenn es nicht existiert.</returns>
    Task<TEntity?> GetByIdAsync(TId id, CancellationToken cancellationToken = default);

    /// <summary>Fügt ein neues Aggregat hinzu.</summary>
    /// <param name="entity">Das Aggregat.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Ein Task, der den Abschluss der Operation signalisiert.</returns>
    Task AddAsync(TEntity entity, CancellationToken cancellationToken = default);

    /// <summary>Markiert ein Aggregat als geändert.</summary>
    /// <param name="entity">Das Aggregat.</param>
    void Update(TEntity entity);

    /// <summary>Entfernt ein Aggregat (bei <see cref="ISoftDeletable"/> logisch).</summary>
    /// <param name="entity">Das Aggregat.</param>
    void Remove(TEntity entity);

    /// <summary>Prüft, ob ein Aggregat mit der angegebenen Identität existiert.</summary>
    /// <param name="id">Der Identifikator.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns><c>true</c>, wenn das Aggregat existiert.</returns>
    Task<bool> ExistsAsync(TId id, CancellationToken cancellationToken = default);
}
