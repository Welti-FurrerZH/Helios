using Helios.Api.Integration;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common.Ports;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Tests.Integration.Disposition;

/// <summary>
/// Container für die Tests der Adapter der Disposition (<c>Integration/Disposition/</c>, Paket D1),
/// wie im Muster <c>UserNameLookupAdapterTests</c>.
/// </summary>
/// <remarks>
/// Die Adapter sind <c>internal</c>; der Test holt sie über ihren Port aus dem Container. Bis die
/// Zeilen der Registrierung bei der Zusammenführung in <c>AddHeliosIntegration</c> stehen, trägt
/// <see cref="Create"/> die Adapter selbst ein (<c>TryAdd</c>); danach tut das nichts mehr, und
/// jeder Test prüft auch die Registrierung.
/// </remarks>
internal sealed class DispositionAdapterTestServices : IDisposable
{
    private const string AdapterNamespace = "Helios.Api.Integration.Disposition.";

    /// <summary>Die Ports des Pakets mit dem Namen ihres Adapters.</summary>
    private static readonly (Type Port, string Adapter)[] Adapters =
    [
        (typeof(IDispositionOrderGateway), "DispositionOrderGatewayAdapter"),
        (typeof(IBoardTaskLookup), "BoardTaskLookupAdapter"),
        (typeof(IDispositionAgencyAssignments), "DispositionAgencyAssignmentsAdapter"),
        (typeof(IDispositionResourceDirectory), "DispositionResourceDirectoryAdapter"),
        (typeof(IDispositionItemFunctions), "DispositionItemFunctionsAdapter"),
        (typeof(IDispositionNames), "DispositionNamesAdapter"),
    ];

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    private DispositionAdapterTestServices(ServiceProvider provider)
    {
        _provider = provider;
        _scope = provider.CreateScope();
    }

    /// <summary>Der Port aus dem Container des Tests.</summary>
    public TPort Get<TPort>()
        where TPort : notnull =>
        _scope.ServiceProvider.GetRequiredService<TPort>();

    /// <summary>Baut den Container mit der Attrappe <paramref name="sender"/> und den Adaptern des Pakets.</summary>
    public static DispositionAdapterTestServices Create(ISender sender)
    {
        var services = IntegrationTestServices.WithSender(sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        var assembly = typeof(IntegrationRegistration).Assembly;
        foreach (var (port, adapter) in Adapters)
        {
            var adapterType = assembly.GetType(AdapterNamespace + adapter, throwOnError: true)!;
            services.TryAdd(ServiceDescriptor.Scoped(port, adapterType));
        }

        return new DispositionAdapterTestServices(IntegrationTestServices.Build(services));
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
