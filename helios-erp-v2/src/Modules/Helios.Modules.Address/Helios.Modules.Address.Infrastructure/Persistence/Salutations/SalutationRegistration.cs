using Helios.Modules.Address.Domain.Salutations;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Address.Infrastructure.Persistence.Salutations;

public static class SalutationRegistration
{
    /// <summary>
    /// Registriert den Datenzugriff der Maske «Anrede». Wird von <c>AddAddressInfrastructure</c> aufgerufen.
    /// </summary>
    public static IServiceCollection AddSalutationPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ISalutationRepository, SalutationRepository>();
        return services;
    }
}
