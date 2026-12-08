using FluentAssertions;
using Helios.Api.Integration;
using Helios.Api.Integration.Order.PaperLists;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.PaperLists;
using Helios.Modules.Order.Infrastructure.Persistence.PaperLists;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Tests.Integration.Order.PaperLists;

/// <summary>
/// Die Dienste des Hosts wie in <c>Program.cs</c> (<see cref="HostServices"/>) und dazu genau die Zeilen,
/// die Paket PL für die gemeinsamen Dateien nennt (Entwurf Materialschein 8.3): Der Container baut jeden
/// Handler der Masken rund um den Materialschein, liefert die beiden Ports als Adapter des Hosts und die
/// Einstellungen der Firma aus der Konfiguration. Bis die Zeilen eingetragen sind, trägt dieser Test sie
/// selbst ein; danach sind sie ohne Wirkung (<c>TryAdd…</c> und <c>Replace</c>).
/// </summary>
public sealed class PaperListHostRegistrationTests
{
    /// <summary>Die Handler des Pakets (Entwurf Materialschein 8.3).</summary>
    private static readonly Type[] HandlerTypes =
    [
        typeof(GetPaperListCapabilitiesHandler),
        typeof(ListMaterialSlipTasksHandler),
        typeof(SaveMaterialSlipTasksHandler),
        typeof(ListDeliveryNoteTasksHandler),
        typeof(PrintDeliveryNotesHandler),
        typeof(ListOrderSlipTasksHandler),
        typeof(PrintOrderSlipsHandler),
        typeof(PrintEmptyMaterialSlipsHandler),
    ];

    public static TheoryData<Type> Handlers
    {
        get
        {
            var data = new TheoryData<Type>();
            foreach (var handler in HandlerTypes)
            {
                data.Add(handler);
            }

            return data;
        }
    }

    /// <summary>Die Ports des Pakets und ihr Adapter (Integration/Order/PaperLists/).</summary>
    public static TheoryData<Type, string> Ports { get; } = new()
    {
        { typeof(IEmptySlipItemCatalog), "EmptySlipItemCatalogAdapter" },
        { typeof(IPaperListUsers), "PaperListUsersAdapter" },
    };

    private const string AdapterNamespace = "Helios.Api.Integration.Order.PaperLists";

    private static Type AdapterType(string name) =>
        typeof(IntegrationRegistration).Assembly.GetType($"{AdapterNamespace}.{name}", throwOnError: true)!;

    private static IConfiguration ConfigurationOf(IServiceCollection services) =>
        (IConfiguration)services.Single(descriptor => descriptor.ServiceType == typeof(IConfiguration)).ImplementationInstance!;

    /// <summary>Die Dienste des Hosts mit den Zeilen des Berichts von PL.</summary>
    private static ServiceCollection Services()
    {
        var services = HostServices.Create();

        // DependencyInjection.cs des Auftrags (AddOrderInfrastructure).
        services.AddOrderPaperListReader();
        services.AddOrderPaperLists();

        // IntegrationRegistration.cs (AddHeliosIntegration), Block «Auftrag».
        services.Replace(ServiceDescriptor.Scoped(typeof(IEmptySlipItemCatalog), AdapterType("EmptySlipItemCatalogAdapter")));
        services.Replace(ServiceDescriptor.Scoped(typeof(IPaperListUsers), AdapterType("PaperListUsersAdapter")));
        services.Replace(ServiceDescriptor.Singleton(OrderPaperConfiguration.Read(ConfigurationOf(services))));
        return services;
    }

    private static List<(Type Handler, Type Contract)> HandlersOf(IEnumerable<System.Reflection.Assembly> assemblies) =>
        assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false })
            .SelectMany(type => type.GetInterfaces()
                .Where(contract => contract.IsGenericType
                    && (contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
                        || contract.GetGenericTypeDefinition() == typeof(IRequestHandler<>)))
                .Select(contract => (Handler: type, Contract: contract)))
            .ToList();

    [Theory]
    [MemberData(nameof(Handlers))]
    public void Der_Container_baut_den_Handler_ohne_fehlende_Dienste(Type handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        using var provider = HostServices.Build(Services());
        using var scope = provider.CreateScope();
        var contract = handler.GetInterfaces().Single(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IRequestHandler<,>));

        var instance = scope.ServiceProvider.GetService(contract);

        instance.Should().NotBeNull($"{handler.Name} ist eingetragen");
        instance!.GetType().Should().Be(handler);
    }

    [Fact]
    public void Die_Liste_nennt_jeden_Handler_des_Pakets()
    {
        var found = HandlersOf([typeof(PaperListPermissions).Assembly])
            .Select(entry => entry.Handler)
            .Where(type => type.Namespace == typeof(PaperListPermissions).Namespace)
            .ToList();

        found.Should().BeEquivalentTo(HandlerTypes);
    }

    /// <summary>
    /// Mit den Zeilen bestehen auch <c>BusinessRegistrationTests</c>, <c>InvoiceHostRegistrationTests</c>
    /// und <c>TabletHostRegistrationTests</c> wieder: Kein Handler der drei Module scheitert an einem
    /// Dienst dieses Pakets. Handler anderer Pakete derselben Welle, deren Zeilen noch fehlen, zählen
    /// hier nicht.
    /// </summary>
    [Fact]
    public void Mit_den_Zeilen_scheitert_kein_Handler_von_Offerte_Dossier_und_Auftrag_an_diesem_Paket()
    {
        using var provider = HostServices.Build(Services());
        using var scope = provider.CreateScope();
        var handlers = HandlersOf(HostServices.BusinessAssemblies);

        var failures = new List<string>();
        foreach (var (handler, contract) in handlers)
        {
            try
            {
                if (scope.ServiceProvider.GetService(contract)?.GetType() != handler)
                {
                    failures.Add($"{handler.FullName}: nicht oder anders eingetragen");
                }
            }
            catch (InvalidOperationException exception)
            {
                failures.Add($"{handler.FullName}: {exception.Message}");
            }
        }

        handlers.Should().HaveCountGreaterThan(150);
        failures.Where(failure => failure.Contains("PaperList", StringComparison.Ordinal)
                || failure.Contains(nameof(IEmptySlipItemCatalog), StringComparison.Ordinal)
                || failure.Contains(nameof(IOrderPaperTaskStore), StringComparison.Ordinal))
            .Should().BeEmpty("mit den Zeilen des Pakets PL fehlt keinem Handler ein Dienst");
    }

    [Theory]
    [MemberData(nameof(Ports))]
    public void Der_Port_ist_der_Adapter_des_Hosts_und_steht_einmal(Type port, string adapter)
    {
        ArgumentNullException.ThrowIfNull(port);
        var services = Services();
        using var provider = HostServices.Build(services);
        using var scope = provider.CreateScope();

        var descriptor = services.Where(candidate => candidate.ServiceType == port).Should().ContainSingle().Subject;
        var instance = scope.ServiceProvider.GetRequiredService(port);

        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        instance.GetType().Should().Be(AdapterType(adapter));
        port.GetProperty("IsAvailable")!.GetValue(instance).Should().Be(true);
    }

    [Fact]
    public void Lesesicht_und_Sammelzugriff_stehen_einmal_und_je_Anfrage()
    {
        var services = Services();
        using var provider = HostServices.Build(services);
        using var scope = provider.CreateScope();

        foreach (var service in new[] { typeof(IOrderPaperListReader), typeof(IOrderPaperTaskStore) })
        {
            var descriptor = services.Where(candidate => candidate.ServiceType == service).Should().ContainSingle().Subject;
            descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
            scope.ServiceProvider.GetRequiredService(service).GetType().Namespace
                .Should().Be("Helios.Modules.Order.Infrastructure.Persistence.PaperLists");
        }
    }

    /// <summary>
    /// Die Einstellungen der Firma kommen aus <c>Helios:Order:Papers</c>; ohne den Abschnitt gelten die
    /// Werte des Originals (MS-03, MS-12).
    /// </summary>
    [Fact]
    public void Die_Einstellungen_zum_Materialschein_kommen_aus_der_Konfiguration()
    {
        var services = Services();
        using var provider = HostServices.Build(services);

        var settings = provider.GetRequiredService<MaterialSlipSettings>();

        services.Where(candidate => candidate.ServiceType == typeof(MaterialSlipSettings)).Should().ContainSingle();
        settings.Should().BeEquivalentTo(OrderPaperConfiguration.Read(ConfigurationOf(services)));
        settings.OrderedQuantityDepartmentNumbers.Should().NotBeNull();
    }
}
