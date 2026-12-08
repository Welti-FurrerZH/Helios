using Helios.Api.Integration;
using Helios.Api.Integration.Warehouse.CustomerStorage;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Api.Tests.Integration.Warehouse.CustomerStorage;

/// <summary>
/// Container für die Tests der Adapter des Kundenlagers (Paket KV), wie im Muster
/// <c>UserNameLookupAdapterTests</c>: Attrappe für <see cref="ISender"/>, Adapter über ihren Port.
/// </summary>
/// <remarks>
/// Die Adapter sind <c>internal</c>. Bis der Koordinator <c>AddWarehouseCustomerStorageIntegration()</c> in
/// <c>WarehouseIntegrationRegistration.cs</c> einträgt, ruft <see cref="Create"/> sie selbst auf (<c>Replace</c>);
/// danach ändert das nichts mehr.
/// </remarks>
internal sealed class CustomerStorageAdapterTestServices : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    private CustomerStorageAdapterTestServices(ServiceProvider provider)
    {
        _provider = provider;
        _scope = provider.CreateScope();
    }

    /// <summary>Der Dienst aus dem Container des Tests.</summary>
    public T Get<T>()
        where T : notnull =>
        _scope.ServiceProvider.GetRequiredService<T>();

    /// <summary>Baut den Container mit der Attrappe <paramref name="sender"/> und den Adaptern des Pakets.</summary>
    /// <param name="sender">Die Attrappe.</param>
    public static CustomerStorageAdapterTestServices Create(ISender sender)
    {
        var configuration = IntegrationTestServices.Configuration();
        var services = IntegrationTestServices.WithSender(sender);
        services.AddHeliosIntegration(configuration);
        services.AddWarehouseCustomerStorageIntegration();
        return new CustomerStorageAdapterTestServices(IntegrationTestServices.Build(services));
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
