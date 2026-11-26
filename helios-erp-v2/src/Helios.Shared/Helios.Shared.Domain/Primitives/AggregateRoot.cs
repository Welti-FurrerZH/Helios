namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Marker- und Basisklasse für Aggregate-Wurzeln. Nur Aggregate-Wurzeln
/// dürfen über Repositories geladen und gespeichert werden.
/// </summary>
/// <typeparam name="TId">Typ des Identifikators.</typeparam>
public abstract class AggregateRoot<TId> : Entity<TId>
    where TId : notnull
{
    /// <summary>Erzeugt eine Aggregate-Wurzel mit vorgegebener Identität.</summary>
    /// <param name="id">Identifikator.</param>
    protected AggregateRoot(TId id)
        : base(id)
    {
    }

    /// <summary>Geschützter Konstruktor für EF Core.</summary>
    protected AggregateRoot()
    {
    }

    /// <summary>
    /// Optimistic-Concurrency-Token. Wird in PostgreSQL auf die System-Spalte
    /// <c>xmin</c> gemappt und ausschliesslich durch die Datenbank gepflegt.
    /// </summary>
    public uint Version { get; private set; }
}
