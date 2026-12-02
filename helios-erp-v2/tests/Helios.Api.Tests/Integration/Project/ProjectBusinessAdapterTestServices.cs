using Helios.Api.Integration;
using Helios.Modules.Project.Application.Common.Ports;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Tests.Integration.Project;

/// <summary>
/// Container für die Tests der Adapter des Dossiers zu Offerte und Auftrag
/// (<c>Integration/Project/Business/</c>, Ports P-3 bis P-7; Paket V3-D), wie im Muster
/// <c>UserNameLookupAdapterTests</c>.
/// </summary>
/// <remarks>
/// Die Adapter sind <c>internal</c>; der Test holt sie über ihren Port aus dem Container. Bis die
/// Zeilen der Registrierung bei der Zusammenführung in <c>AddHeliosIntegration</c> stehen, trägt
/// <see cref="Create"/> die fünf Adapter selbst ein (<c>TryAdd</c>); danach tut das nichts mehr, und
/// jeder Test prüft auch die Registrierung.
/// </remarks>
internal sealed class ProjectBusinessAdapterTestServices : IDisposable
{
    private const string AdapterNamespace = "Helios.Api.Integration.Project.Business.";

    /// <summary>Die Ports des Pakets mit dem Namen ihres Adapters.</summary>
    private static readonly (Type Port, string Adapter)[] Adapters =
    [
        (typeof(IDossierOrderGateway), "DossierOrderGatewayAdapter"),
        (typeof(IDossierRelatedSearch), "DossierRelatedSearchAdapter"),
        (typeof(IDossierClosingFacts), "DossierClosingFactsAdapter"),
        (typeof(IDossierQuotationReader), "DossierQuotationReaderAdapter"),
        (typeof(IDossierQuotationWriter), "DossierQuotationWriterAdapter"),
    ];

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    private ProjectBusinessAdapterTestServices(ServiceProvider provider)
    {
        _provider = provider;
        _scope = provider.CreateScope();
    }

    /// <summary>Der Port aus dem Container des Tests.</summary>
    public TPort Get<TPort>()
        where TPort : notnull =>
        _scope.ServiceProvider.GetRequiredService<TPort>();

    /// <summary>Baut den Container mit der Attrappe <paramref name="sender"/> und den Adaptern des Pakets.</summary>
    public static ProjectBusinessAdapterTestServices Create(ISender sender)
    {
        var services = IntegrationTestServices.WithSender(sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        // Diese Tests prüfen die Adapter des Dossiers für sich, ohne angeschlossene Rechnung (Welle 7 schliesst
        // sie über IDossierInvoiceLink an; das prüft Integration/Invoice/DossierInvoiceLinkTests), ebenso ohne
        // angeschlossenes Mietkonto (Lager-Welle W1, IDossierRentLink).
        services.RemoveAll(typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Invoice.Dossiers.IDossierInvoiceLink", throwOnError: true)!);
        services.RemoveAll(typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Warehouse.Rental.IDossierRentLink", throwOnError: true)!);

        var assembly = typeof(IntegrationRegistration).Assembly;
        foreach (var (port, adapter) in Adapters)
        {
            var adapterType = assembly.GetType(AdapterNamespace + adapter, throwOnError: true)!;
            services.TryAdd(ServiceDescriptor.Scoped(port, adapterType));
        }

        return new ProjectBusinessAdapterTestServices(IntegrationTestServices.Build(services));
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
