namespace Helios.Shared.Domain.Abstractions;

/// <summary>
/// Transaktionsklammer über einen fachlichen Anwendungsfall. Wird vom
/// <c>UnitOfWorkBehavior</c> der Application-Schicht nach der Ausführung eines
/// Commands aufgerufen.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Schreibt alle ausstehenden Änderungen.</summary>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Anzahl der betroffenen Datensätze.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
