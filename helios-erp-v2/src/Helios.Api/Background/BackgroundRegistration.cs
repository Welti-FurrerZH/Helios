using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Background;

/// <summary>Registrierung der Hintergrunddienste im Host (Vorarbeit V-09).</summary>
public static class BackgroundRegistration
{
    /// <summary>
    /// Trägt <see cref="IBackgroundRunner"/> ein und ersetzt die Umsetzung von
    /// <see cref="ICurrentUser"/>: In Anfragen gilt weiter der Benutzer der Sitzung, in den
    /// Scopes des Runners der Systembenutzer des Dienstes.
    /// </summary>
    /// <remarks>
    /// Muss nach <c>AddSharedInfrastructure()</c> und <c>AddSystemAdminApi(…)</c> stehen, weil
    /// diese <see cref="ICurrentUser"/> und <see cref="SessionContext"/> eintragen. Steht der Aufruf
    /// zu früh, bricht jeder Lauf des Runners mit einer Meldung ab, statt ohne Anmeldung zu arbeiten.
    /// </remarks>
    /// <param name="services">Die Service-Collection des Hosts.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    public static IServiceCollection AddHeliosBackground(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<SessionCurrentUser>();
        services.TryAddScoped<SystemUserSlot>();
        services.RemoveAll<ICurrentUser>();
        services.AddScoped<ICurrentUser, HostCurrentUser>();
        services.TryAddSingleton<IBackgroundRunner, BackgroundRunner>();
        return services;
    }
}
