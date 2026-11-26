using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Order.Application.Assignments;

/// <summary>
/// Registrierung des Pakets «Ressourcen und Disposition» (Entwurf Auftrag 8.1, Paket 6): die
/// Ersatz-Umsetzung des Ports <see cref="IOrderResourceDirectory"/>. Handler und Validatoren trägt
/// <c>AddSharedApplication</c> aus der Assembly ein. Aufruf: eine Zeile in
/// <c>AddOrderInfrastructure</c> bei der Zusammenführung (<c>services.AddOrderAssignments();</c>).
/// </summary>
/// <remarks>
/// Mit <c>TryAdd…</c>: Der Host ersetzt die Ersatz-Umsetzung in <c>AddHeliosIntegration</c> durch
/// den Adapter <c>OrderResourceDirectoryAdapter</c> (<c>services.Replace(…)</c>).
/// </remarks>
public static class OrderAssignmentRegistration
{
    public static IServiceCollection AddOrderAssignments(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IOrderResourceDirectory, UnavailableOrderResourceDirectory>();
        return services;
    }
}
