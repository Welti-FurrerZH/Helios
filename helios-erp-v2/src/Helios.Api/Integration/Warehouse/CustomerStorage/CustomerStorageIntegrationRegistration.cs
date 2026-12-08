using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Warehouse.CustomerStorage;

/// <summary>
/// Adapter des Kundenlagers im Host (Entwurf Kundenlager 8.3; Gesamtplan 3.2, Paket KV): P-W1 zum Auftrag und
/// P-W4 zur Rechnung. Der Koordinator ruft <see cref="AddWarehouseCustomerStorageIntegration"/> aus
/// <c>WarehouseIntegrationRegistration.cs</c> auf.
/// </summary>
/// <remarks>
/// Die Adapter ersetzen die Ersatz-Umsetzungen aus <c>AddCustomerStorageFoundation()</c> (Paket KK); mehrfacher
/// Aufruf ändert nichts. Namen, Adresszeile, Bereich und Briefkopf liefern die modulweiten Adapter in
/// <c>Integration/Warehouse/Core/</c>.
/// </remarks>
public static class CustomerStorageIntegrationRegistration
{
    public static IServiceCollection AddWarehouseCustomerStorageIntegration(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Replace(ServiceDescriptor.Scoped<ICustomerStorageOrderDirectory, CustomerStorageOrderDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<ICustomerStorageInvoiceLookup, CustomerStorageInvoiceLookupAdapter>());

        return services;
    }
}
