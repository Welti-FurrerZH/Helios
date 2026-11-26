namespace Helios.Shared.Application.Errors;

/// <summary>Eine angeforderte Ressource existiert nicht (HTTP 404).</summary>
public sealed class NotFoundError : Error
{
    /// <summary>Erzeugt den Fehler mit eigener Meldung.</summary>
    /// <param name="message">Beschreibung.</param>
    public NotFoundError(string message)
        : base(ErrorCodes.Resource.NotFound, message)
    {
        EntityType = string.Empty;
    }

    /// <summary>Erzeugt den Fehler für eine konkrete Entität.</summary>
    /// <param name="entityType">Name des Entitätstyps.</param>
    /// <param name="id">Der gesuchte Identifikator.</param>
    public NotFoundError(string entityType, object id)
        : base(ErrorCodes.Resource.NotFound, $"{entityType} mit Id '{id}' wurde nicht gefunden.")
    {
        EntityType = entityType;
        WithMetadata("entityType", entityType);
        WithMetadata("id", id);
    }

    /// <summary>Name des Entitätstyps, sofern bekannt.</summary>
    public string EntityType { get; }

    /// <summary>Erzeugt den Fehler typsicher.</summary>
    /// <typeparam name="TEntity">Der Entitätstyp.</typeparam>
    /// <param name="id">Der gesuchte Identifikator.</param>
    /// <returns>Der Fehler.</returns>
    public static NotFoundError For<TEntity>(object id) => new(typeof(TEntity).Name, id);
}
