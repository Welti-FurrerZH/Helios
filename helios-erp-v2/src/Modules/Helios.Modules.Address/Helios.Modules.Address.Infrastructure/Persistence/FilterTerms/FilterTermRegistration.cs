using Helios.Modules.Address.Domain.FilterTerms;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Address.Infrastructure.Persistence.FilterTerms;

public static class FilterTermRegistration
{
    /// <summary>
    /// Registriert den Datenzugriff der Maske «Adressen Filterbegriffe». Wird von
    /// <c>AddAddressInfrastructure</c> aufgerufen.
    /// </summary>
    public static IServiceCollection AddFilterTermPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IFilterTermGroupRepository, FilterTermGroupRepository>();
        return services;
    }
}
