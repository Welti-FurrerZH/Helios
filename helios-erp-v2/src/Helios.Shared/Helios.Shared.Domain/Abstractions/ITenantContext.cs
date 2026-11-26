using Helios.Shared.Domain.Primitives;

namespace Helios.Shared.Domain.Abstractions;

/// <summary>
/// Ambient-Kontext des aktuellen Mandanten. In HTTP-Anfragen wird der Mandant
/// von der Middleware gesetzt; Hintergrund-Jobs setzen ihn explizit über
/// <see cref="BeginScope"/>.
/// </summary>
public interface ITenantContext
{
    /// <summary>Der aktuell gültige Mandant.</summary>
    /// <exception cref="InvalidOperationException">Wenn kein Mandant gesetzt ist.</exception>
    TenantId CurrentTenant { get; }

    /// <summary>Gibt an, ob ein Mandant gesetzt ist.</summary>
    bool HasTenant { get; }

    /// <summary>
    /// Setzt für die Dauer des zurückgegebenen Scopes einen Mandanten.
    /// Beim <c>Dispose</c> wird der vorherige Zustand wiederhergestellt.
    /// </summary>
    /// <param name="tenantId">Der zu verwendende Mandant.</param>
    /// <returns>Der Scope-Handle.</returns>
    IDisposable BeginScope(TenantId tenantId);
}
