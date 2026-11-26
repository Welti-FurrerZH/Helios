namespace Helios.Shared.Domain.Exceptions;

/// <summary>
/// Wird geworfen, wenn eine erwartete Entität nicht gefunden werden kann.
/// </summary>
public sealed class EntityNotFoundException : DomainException
{
    /// <summary>Fehlercode dieser Ausnahme.</summary>
    public const string ErrorCode = "helios.domain.entity_not_found";

    /// <summary>Erzeugt die Ausnahme.</summary>
    /// <param name="entityType">Name des Entitätstyps.</param>
    /// <param name="id">Der gesuchte Identifikator.</param>
    public EntityNotFoundException(string entityType, object id)
        : base(ErrorCode, $"{entityType} mit Id '{id}' wurde nicht gefunden.")
    {
        EntityType = entityType;
        Id = id;
    }

    /// <summary>Name des Entitätstyps.</summary>
    public string EntityType { get; }

    /// <summary>Der gesuchte Identifikator.</summary>
    public object Id { get; }

    /// <summary>Erzeugt die Ausnahme typsicher aus dem Entitätstyp.</summary>
    /// <typeparam name="TEntity">Der Entitätstyp.</typeparam>
    /// <param name="id">Der gesuchte Identifikator.</param>
    /// <returns>Die vorbereitete Ausnahme.</returns>
    public static EntityNotFoundException For<TEntity>(object id) => new(typeof(TEntity).Name, id);
}
