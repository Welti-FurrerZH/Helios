using Helios.Api.Integration;
using Helios.Api.Integration.Warehouse.Rental;
using Helios.Modules.Invoice.Application.Common.Ports;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Tests.Integration.Warehouse.Rental;

/// <summary>
/// Container für die Tests der Adapter des Mietkontos (Paket MV), wie im Muster
/// <c>UserNameLookupAdapterTests</c>: Attrappe für <see cref="ISender"/>, Adapter über ihren Port.
/// </summary>
/// <remarks>
/// Die Adapter sind <c>internal</c>. Bis der Koordinator <c>AddWarehouseRentalIntegration</c> in
/// <c>WarehouseIntegrationRegistration.cs</c> und den Adapter der Rechnung in
/// <c>InvoiceIntegrationRegistration.cs</c> einträgt, trägt <see cref="Create"/> beides selbst ein
/// (<c>Replace</c> bzw. <c>TryAdd</c>); danach ändert das nichts mehr.
/// </remarks>
internal sealed class RentalAdapterTestServices : IDisposable
{
    private const string InvoiceRentSourceAdapter = "Helios.Api.Integration.Invoice.Rental.InvoiceRentSourceAdapter";

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    private RentalAdapterTestServices(ServiceProvider provider)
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
    /// <param name="withoutInvoiceLink">Ohne die Rechnung im Abschluss des Dossiers (nur das Mietkonto wird geprüft).</param>
    /// <param name="values">Konfiguration.</param>
    public static RentalAdapterTestServices Create(ISender sender, bool withoutInvoiceLink = true, params (string Key, string? Value)[] values)
    {
        var configuration = IntegrationTestServices.Configuration(values);
        var services = IntegrationTestServices.WithSender(sender);
        services.AddHeliosIntegration(configuration);
        services.AddWarehouseRentalIntegration(configuration);

        var assembly = typeof(IntegrationRegistration).Assembly;
        services.TryAdd(ServiceDescriptor.Scoped(typeof(IInvoiceRentSource), assembly.GetType(InvoiceRentSourceAdapter, throwOnError: true)!));
        if (withoutInvoiceLink)
        {
            services.RemoveAll(assembly.GetType("Helios.Api.Integration.Invoice.Dossiers.IDossierInvoiceLink", throwOnError: true)!);
        }

        return new RentalAdapterTestServices(IntegrationTestServices.Build(services));
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
