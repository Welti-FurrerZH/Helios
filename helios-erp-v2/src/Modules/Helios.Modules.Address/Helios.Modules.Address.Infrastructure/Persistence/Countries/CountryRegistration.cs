using Helios.Modules.Address.Domain.Countries;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Address.Infrastructure.Persistence.Countries;

public static class CountryRegistration
{
    /// <summary>
    /// Registriert den Lesezugriff auf die Länder. Wird von <c>AddAddressInfrastructure</c> aufgerufen.
    /// </summary>
    public static IServiceCollection AddCountryPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ICountryRepository, CountryRepository>();
        return services;
    }
}
