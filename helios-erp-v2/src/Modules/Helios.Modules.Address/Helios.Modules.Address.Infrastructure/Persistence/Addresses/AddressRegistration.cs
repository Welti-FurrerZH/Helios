using Helios.Modules.Address.Domain.Addresses;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Address.Infrastructure.Persistence.Addresses;

public static class AddressRegistration
{
    /// <summary>
    /// Registriert den Datenzugriff der Maske «Adresse». Wird von <c>AddAddressInfrastructure</c> aufgerufen.
    /// </summary>
    public static IServiceCollection AddAddressEntryPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IAddressEntryRepository, AddressEntryRepository>();
        return services;
    }
}
