namespace Helios.Shared.Application.Errors;

/// <summary>
/// Es liegt kein gültiger authentifizierter Kontext vor (HTTP 401).
/// </summary>
public sealed class UnauthorizedError : Error
{
    /// <summary>Erzeugt den Fehler.</summary>
    /// <param name="message">Beschreibung.</param>
    public UnauthorizedError(string message = "Authentifizierung erforderlich.")
        : base(ErrorCodes.Security.Unauthorized, message)
    {
    }

    /// <summary>Erzeugt den Fehler für einen fehlenden Mandantenkontext.</summary>
    /// <returns>Der Fehler.</returns>
    public static UnauthorizedError TenantMissing()
    {
        var error = new UnauthorizedError("Es ist kein Mandantenkontext gesetzt.");
        error.WithMetadata(CodeMetadataKey, ErrorCodes.Security.TenantMissing);
        return error;
    }
}
