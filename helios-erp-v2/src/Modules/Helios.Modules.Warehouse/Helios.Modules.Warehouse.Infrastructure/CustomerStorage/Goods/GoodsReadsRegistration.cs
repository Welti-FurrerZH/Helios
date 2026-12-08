using Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;
using Helios.Modules.Warehouse.Application.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Corrections;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Goods;

/// <summary>
/// Registrierung der Masken «Güter» und «Kunden-Güter Buchungen korrigieren» (Paket KG): die beiden Lesesichten. Die
/// Handler findet MediatR in der Anwendungsschicht; Repositories, Zähler, Lagerorte und Belegung registriert
/// <c>AddCustomerStorageFoundation()</c>.
/// </summary>
public static class GoodsReadsRegistration
{
    public static IServiceCollection AddCustomerGoodsReads(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IGoodsReadStore, GoodsReadStore>();
        services.TryAddScoped<ICorrectionReadStore, CorrectionReadStore>();
        return services;
    }
}
