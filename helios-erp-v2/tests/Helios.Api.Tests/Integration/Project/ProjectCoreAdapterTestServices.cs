using Helios.Api.Integration;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Tests.Integration.Project;

/// <summary>
/// Container für die Tests der Adapter des Dossiers zu den Stammdaten
/// (<c>Integration/Project/Core/</c>), wie im Muster <c>UserNameLookupAdapterTests</c>.
/// </summary>
/// <remarks>
/// Die Adapter sind <c>internal</c>; der Test holt sie über ihren Port aus dem Container. Bis die
/// Zeilen der Registrierung bei der Zusammenführung in <c>AddHeliosIntegration</c> stehen, trägt
/// <see cref="Create"/> den Adapter selbst ein (<c>TryAdd</c>); danach tut das nichts mehr, und
/// der Test prüft auch die Registrierung.
/// </remarks>
internal sealed class ProjectCoreAdapterTestServices<TPort> : IDisposable
    where TPort : notnull
{
    private const string AdapterNamespace = "Helios.Api.Integration.Project.Core.";

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    private ProjectCoreAdapterTestServices(ServiceProvider provider)
    {
        _provider = provider;
        _scope = provider.CreateScope();
    }

    public TPort Port => _scope.ServiceProvider.GetRequiredService<TPort>();

    /// <summary>Baut den Container mit der Attrappe <paramref name="sender"/> und dem Adapter <paramref name="adapterName"/>.</summary>
    public static ProjectCoreAdapterTestServices<TPort> Create(ISender sender, string adapterName)
    {
        var services = IntegrationTestServices.WithSender(sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        var adapterType = typeof(IntegrationRegistration).Assembly.GetType(AdapterNamespace + adapterName, throwOnError: true)!;
        services.TryAdd(ServiceDescriptor.Scoped(typeof(TPort), adapterType));

        return new ProjectCoreAdapterTestServices<TPort>(IntegrationTestServices.Build(services));
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
