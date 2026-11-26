namespace Helios.Shared.Application.Errors;

/// <summary>
/// Die Operation kollidiert mit dem aktuellen Zustand der Ressource,
/// z. B. bei einem Optimistic-Concurrency-Konflikt (HTTP 409).
/// </summary>
public sealed class ConflictError : Error
{
    /// <summary>Erzeugt einen Konfliktfehler.</summary>
    /// <param name="message">Beschreibung des Konflikts.</param>
    public ConflictError(string message)
        : base(ErrorCodes.Resource.Conflict, message)
    {
    }

    /// <summary>Erzeugt einen Konfliktfehler mit eigenem Code.</summary>
    /// <param name="code">Spezifischer Fehlercode.</param>
    /// <param name="message">Beschreibung des Konflikts.</param>
    public ConflictError(string code, string message)
        : base(code, message)
    {
    }

    /// <summary>Erzeugt einen Fehler für eine bereits existierende Ressource.</summary>
    /// <param name="entityType">Name des Entitätstyps.</param>
    /// <param name="identifier">Der kollidierende Schlüssel.</param>
    /// <returns>Der Fehler.</returns>
    public static ConflictError AlreadyExists(string entityType, object identifier) =>
        new(ErrorCodes.Resource.AlreadyExists, $"{entityType} '{identifier}' existiert bereits.");
}
