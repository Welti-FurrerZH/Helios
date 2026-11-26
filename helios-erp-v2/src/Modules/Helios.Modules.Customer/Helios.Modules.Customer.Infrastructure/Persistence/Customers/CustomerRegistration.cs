using Helios.Modules.Customer.Domain.Customers;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Customer.Infrastructure.Persistence.Customers;

public static class CustomerRegistration
{
    /// <summary>
    /// Registriert den Datenzugriff der Maske «Kunde». Wird von <c>AddCustomerInfrastructure</c> aufgerufen.
    /// </summary>
    public static IServiceCollection AddCustomerEntryPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ICustomerEntryRepository, CustomerEntryRepository>();
        return services;
    }
}
