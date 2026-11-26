namespace Helios.Shared.Domain.Exceptions;

/// <summary>
/// Wird geworfen, wenn beim Speichern ein Optimistic-Concurrency-Konflikt
/// festgestellt wird (der Datensatz wurde zwischenzeitlich verändert).
/// </summary>
public sealed class ConcurrencyConflictException : DomainException
{
    /// <summary>Fehlercode dieser Ausnahme.</summary>
    public const string ErrorCode = "helios.domain.concurrency_conflict";

    /// <summary>Erzeugt die Ausnahme.</summary>
    /// <param name="entityType">Name des Entitätstyps.</param>
    /// <param name="id">Identifikator des betroffenen Datensatzes.</param>
    public ConcurrencyConflictException(string entityType, object id)
        : base(
            ErrorCode,
            $"{entityType} mit Id '{id}' wurde zwischenzeitlich von einem anderen Vorgang geändert.")
    {
        EntityType = entityType;
        Id = id;
    }

    /// <summary>Erzeugt die Ausnahme mit innerer Ausnahme.</summary>
    /// <param name="entityType">Name des Entitätstyps.</param>
    /// <param name="id">Identifikator des betroffenen Datensatzes.</param>
    /// <param name="innerException">Ursprüngliche Ausnahme des Persistenz-Frameworks.</param>
    public ConcurrencyConflictException(string entityType, object id, Exception innerException)
        : base(
            ErrorCode,
            $"{entityType} mit Id '{id}' wurde zwischenzeitlich von einem anderen Vorgang geändert.",
            innerException)
    {
        EntityType = entityType;
        Id = id;
    }

    /// <summary>Name des Entitätstyps.</summary>
    public string EntityType { get; }

    /// <summary>Identifikator des betroffenen Datensatzes.</summary>
    public object Id { get; }
}
