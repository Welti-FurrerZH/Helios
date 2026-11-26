namespace Helios.Shared.Application.Errors;

/// <summary>
/// Der Benutzer ist authentifiziert, verfügt aber nicht über die erforderliche
/// Berechtigung (HTTP 403).
/// </summary>
public sealed class ForbiddenError : Error
{
    /// <summary>Erzeugt den Fehler.</summary>
    /// <param name="message">Beschreibung.</param>
    public ForbiddenError(string message = "Zugriff verweigert.")
        : base(ErrorCodes.Security.Forbidden, message)
    {
    }

    /// <summary>Erzeugt den Fehler für eine fehlende Berechtigung.</summary>
    /// <param name="permission">Der fehlende Berechtigungsschlüssel.</param>
    /// <returns>Der Fehler.</returns>
    public static ForbiddenError MissingPermission(string permission)
    {
        var error = new ForbiddenError($"Die Berechtigung '{permission}' fehlt.");
        error.WithMetadata("permission", permission);
        return error;
    }
}
