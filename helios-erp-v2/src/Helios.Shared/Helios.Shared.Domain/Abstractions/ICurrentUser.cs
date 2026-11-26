using Helios.Shared.Domain.Primitives;

namespace Helios.Shared.Domain.Abstractions;

/// <summary>
/// Zugriff auf den aktuell angemeldeten Benutzer. Wird in der Infrastruktur aus
/// dem JWT bzw. dem <c>HttpContext</c> befüllt.
/// </summary>
public interface ICurrentUser
{
    /// <summary>Identität des Benutzers oder <c>null</c> bei anonymem Zugriff.</summary>
    UserId? Id { get; }

    /// <summary>Anmeldename des Benutzers.</summary>
    string? UserName { get; }

    /// <summary>Mandant des Benutzers.</summary>
    TenantId? TenantId { get; }

    /// <summary>Gibt an, ob ein authentifizierter Benutzer vorliegt.</summary>
    bool IsAuthenticated { get; }

    /// <summary>Alle Berechtigungen des Benutzers.</summary>
    IReadOnlyCollection<string> Permissions { get; }

    /// <summary>Prüft eine einzelne Berechtigung.</summary>
    /// <param name="permission">Der Berechtigungsschlüssel.</param>
    /// <returns><c>true</c>, wenn die Berechtigung vorliegt.</returns>
    bool HasPermission(string permission);
}
