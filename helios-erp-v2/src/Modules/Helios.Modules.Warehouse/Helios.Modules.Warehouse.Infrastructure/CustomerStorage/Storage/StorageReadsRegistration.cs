using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Storage;

/// <summary>
/// Registrierung der Maske «Kundenlager» und ihrer Listen (Paket KS): die Lesesicht und die sofortige Speicherung von
/// «Konto eröffnen» (<see cref="IStorageAccountSave"/>). Die Handler findet MediatR in der
/// Anwendungsschicht; Repositories, Zähler, Lagerorte und Belegung registriert <c>AddCustomerStorageFoundation()</c>,
/// das Mietkonto <c>AddRentalPersistence()</c>.
/// </summary>
public static class StorageReadsRegistration
{
    public static IServiceCollection AddCustomerStorageScreenReads(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<ICustomerStorageReadStore, StorageReadStore>();
        services.TryAddScoped<IStorageAccountSave, StorageAccountSave>();
        return services;
    }
}
