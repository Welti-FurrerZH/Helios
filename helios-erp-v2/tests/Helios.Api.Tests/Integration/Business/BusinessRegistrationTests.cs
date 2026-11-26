using System.Reflection;
using FluentAssertions;
using Helios.Api.Background;
using Helios.Api.Integration;
using Helios.Modules.Address.Infrastructure;
using Helios.Modules.Customer.Infrastructure;
using Helios.Modules.Disposition.Infrastructure;
using Helios.Modules.Document.Infrastructure;
using Helios.Modules.Employee.Infrastructure;
using Helios.Modules.Finance.Infrastructure;
using Helios.Modules.Invoice.Infrastructure;
using Helios.Modules.Item.Infrastructure;
using Helios.Modules.Order.Infrastructure;
using Helios.Modules.Project.Infrastructure;
using Helios.Modules.Quotation.Infrastructure;
using Helios.Modules.SystemAdmin.Api;
using Helios.Modules.SystemAdmin.Infrastructure;
using Helios.Modules.Warehouse.Infrastructure;
using Helios.Shared.Api;
using Helios.Shared.Application.Extensions;
using Helios.Shared.Infrastructure;
using Helios.Shared.Infrastructure.Mail;
using Helios.Shared.Printing;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderCalculation = Helios.Modules.Order.Application.Calculation;
using OrderPapers = Helios.Modules.Order.Application.Papers;
using OrderAssignments = Helios.Modules.Order.Application.Assignments;
using OrderPorts = Helios.Modules.Order.Application.Common.Ports;
using ProjectPorts = Helios.Modules.Project.Application.Common.Ports;
using QuotationPorts = Helios.Modules.Quotation.Application.Common.Ports;

namespace Helios.Api.Tests.Integration.Business;

/// <summary>
/// Die Dienste des Hosts wie in <c>Program.cs</c>, ohne Web-Pipeline und ohne Datenbank (die
/// Kontexte werden gebaut, aber nie verbunden). Reihenfolge und Aufrufe folgen <c>Program.cs</c>.
/// </summary>
internal static class HostServices
{
    /// <summary>Verbindungszeichenfolge, die nie benutzt wird: Es wird nichts gespeichert und nichts gelesen.</summary>
    public const string ConnectionString = "Host=helios-v3r.invalid;Database=helios_v3r";

    /// <summary>Die Anwendungsschichten der Geschäftsmasken Auftrag, Dossier und Offerte.</summary>
    public static IReadOnlyList<Assembly> BusinessAssemblies { get; } =
    [
        typeof(Helios.Modules.Order.Application.AssemblyMarker).Assembly,
        typeof(Helios.Modules.Project.Application.AssemblyMarker).Assembly,
        typeof(Helios.Modules.Quotation.Application.AssemblyMarker).Assembly,
    ];

    public static ServiceCollection Create()
    {
        // Nur appsettings.json: die Datei der Entwicklungsumgebung trägt lokale Zugangsdaten.
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddHeliosApi();
        services.AddSharedApplication(
            typeof(Helios.Modules.SystemAdmin.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Finance.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Item.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Address.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Employee.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Warehouse.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Disposition.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Invoice.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Order.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Project.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Quotation.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Document.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Customer.Application.AssemblyMarker).Assembly);
        services.AddSharedInfrastructure();
        services.AddHeliosMail(configuration);
        services.AddSystemAdminInfrastructure(ConnectionString);
        services.AddFinanceInfrastructure(ConnectionString);
        services.AddItemInfrastructure(ConnectionString);
        services.AddAddressInfrastructure(ConnectionString);
        services.AddEmployeeInfrastructure(ConnectionString);
        services.AddWarehouseInfrastructure(ConnectionString);
        services.AddDispositionInfrastructure(ConnectionString);
        services.AddInvoiceInfrastructure(ConnectionString);
        services.AddOrderInfrastructure(ConnectionString);
        services.AddProjectInfrastructure(ConnectionString);
        services.AddQuotationInfrastructure(ConnectionString);
        services.AddDocumentInfrastructure(ConnectionString);
        services.AddCustomerInfrastructure(ConnectionString);
        services.AddHeliosIntegration(configuration);
        services.AddHeliosPrinting(null);
        services.AddSystemAdminApi(configuration);
        services.AddHeliosBackground();
        return services;
    }

    /// <summary>Container ohne <c>ValidateOnBuild</c> (Dienste anderer Module sind nicht Gegenstand), aber mit Prüfung der Scopes.</summary>
    public static ServiceProvider Build(IServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
}

/// <summary>
/// Paket V3-R, Registrierung: Für jeden Port P-1 bis P-8 (Vertrag 2.5) und die Ports der drei Module
/// zu den Stammdaten liefert der Host den Adapter, nicht die Ersatz-Umsetzung des Moduls; der
/// Container baut jeden Handler von Offerte, Dossier und Auftrag ohne fehlende Dienste.
/// </summary>
public sealed class BusinessRegistrationTests
{
    public static TheoryData<Type, string> VerbundPorts => new()
    {
        { typeof(OrderPorts.IQuotationHandoverSource), "Helios.Api.Integration.Order.Orders.QuotationHandoverSourceAdapter" },
        { typeof(OrderPorts.IDossierDirectory), "Helios.Api.Integration.Order.Orders.DossierDirectoryAdapter" },
        { typeof(ProjectPorts.IDossierOrderGateway), "Helios.Api.Integration.Project.Business.DossierOrderGatewayAdapter" },
        { typeof(ProjectPorts.IDossierRelatedSearch), "Helios.Api.Integration.Project.Business.DossierRelatedSearchAdapter" },
        { typeof(ProjectPorts.IDossierClosingFacts), "Helios.Api.Integration.Project.Business.DossierClosingFactsAdapter" },
        { typeof(ProjectPorts.IDossierQuotationReader), "Helios.Api.Integration.Project.Business.DossierQuotationReaderAdapter" },
        { typeof(ProjectPorts.IDossierQuotationWriter), "Helios.Api.Integration.Project.Business.DossierQuotationWriterAdapter" },
        { typeof(QuotationPorts.IOfferDossierDirectory), "Helios.Api.Integration.Quotation.OfferHandover.OfferDossierDirectoryAdapter" },
    };

    public static TheoryData<Type> MasterDataPorts => new()
    {
        typeof(OrderPorts.IItemCatalog),
        typeof(OrderPorts.ICurrencyRates),
        typeof(OrderPorts.IDepartmentDirectory),
        typeof(OrderPorts.ICustomerDirectory),
        typeof(OrderCalculation.IOrderPriceSource),
        typeof(OrderCalculation.IOrderVatRates),
        typeof(OrderAssignments.IOrderResourceDirectory),
        typeof(OrderPapers.IOrderPrintLayoutSource),
        typeof(OrderPapers.IOrderPaperDirectory),
        typeof(ProjectPorts.IDossierCustomerReader),
        typeof(ProjectPorts.IDossierBranchReader),
        typeof(ProjectPorts.IDossierUserReader),
        typeof(QuotationPorts.IOfferDepartmentDirectory),
        typeof(QuotationPorts.IOfferUserContext),
        typeof(QuotationPorts.IOfferItemCatalog),
        typeof(QuotationPorts.IOfferPriceSource),
        typeof(QuotationPorts.IOfferVatRates),
        typeof(QuotationPorts.IOfferCurrencyRates),
        typeof(QuotationPorts.IOfferApprovalLimits),
        typeof(QuotationPorts.IOfferTemplateSource),
        typeof(QuotationPorts.IOfferAddressBook),
        typeof(QuotationPorts.IOfferPeople),
        typeof(QuotationPorts.IOfferTypeTexts),
        typeof(QuotationPorts.IOfferAddresseeNames),
        typeof(QuotationPorts.IOfferPrintLayoutSource),
    };

    [Theory]
    [MemberData(nameof(VerbundPorts))]
    public void Jeder_Port_P1_bis_P8_ist_im_Host_mit_seinem_Adapter_nach_Vertrag_2_5_eingetragen(Type port, string adapter)
    {
        var services = HostServices.Create();

        var descriptor = services.Where(candidate => candidate.ServiceType == port).Should().ContainSingle().Subject;
        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        descriptor.ImplementationType.Should().NotBeNull();
        descriptor.ImplementationType!.FullName.Should().Be(adapter);

        using var provider = HostServices.Build(services);
        using var scope = provider.CreateScope();
        var instance = scope.ServiceProvider.GetRequiredService(port);
        instance.GetType().FullName.Should().Be(adapter);
        IsAvailable(port, instance).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(MasterDataPorts))]
    public void Die_Ports_der_drei_Module_zu_den_Stammdaten_liefert_der_Host_als_Adapter(Type port)
    {
        var services = HostServices.Create();

        var descriptor = services.Where(candidate => candidate.ServiceType == port).Should().ContainSingle().Subject;
        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);

        using var provider = HostServices.Build(services);
        using var scope = provider.CreateScope();
        var instance = scope.ServiceProvider.GetRequiredService(port);
        IsHostAdapter(instance.GetType()).Should().BeTrue("{0} kommt im Host aus Integration/, nicht aus dem Modul", instance.GetType().FullName);
        IsAvailable(port, instance).Should().BeTrue();
    }

    [Fact]
    public void Kein_Port_von_Offerte_Dossier_und_Auftrag_bleibt_im_Host_bei_der_Ersatz_Umsetzung()
    {
        var services = HostServices.Create();

        // Ports erkennt man an «bool IsAvailable» (Vertrag M-5).
        var ports = services
            .Where(descriptor => descriptor.ServiceType.IsInterface
                && HostServices.BusinessAssemblies.Contains(descriptor.ServiceType.Assembly)
                && descriptor.ServiceType.GetProperty("IsAvailable")?.PropertyType == typeof(bool))
            .ToList();

        ports.Select(descriptor => descriptor.ServiceType).Should().Contain(VerbundPorts.Select(row => (Type)row[0]));
        ports.Select(descriptor => descriptor.ServiceType).Should().OnlyHaveUniqueItems();
        ports.Should().OnlyContain(descriptor => descriptor.Lifetime == ServiceLifetime.Scoped);

        var notConnected = ports
            .Where(descriptor => !IsHostAdapter(descriptor.ImplementationType))
            .Select(descriptor => $"{descriptor.ServiceType.Name} → {descriptor.ImplementationType?.Name ?? "Fabrik"}")
            .ToList();
        notConnected.Should().BeEmpty("jeder Port der drei Module hat im Host einen Adapter (Welle 3)");
    }

    [Fact]
    public void Der_Container_baut_jeden_Handler_von_Offerte_Dossier_und_Auftrag_ohne_fehlende_Dienste()
    {
        var services = HostServices.Create();
        var handlers = HandlersOf(HostServices.BusinessAssemblies);
        using var provider = HostServices.Build(services);
        using var scope = provider.CreateScope();

        var failures = new List<string>();
        foreach (var (handler, contract) in handlers)
        {
            try
            {
                var instance = scope.ServiceProvider.GetService(contract);
                if (instance is null)
                {
                    failures.Add($"{handler.FullName}: nicht eingetragen");
                }
                else if (instance.GetType() != handler)
                {
                    failures.Add($"{handler.FullName}: eingetragen ist {instance.GetType().FullName}");
                }
            }
            catch (Exception exception)
            {
                failures.Add($"{handler.FullName}: {exception.GetType().Name}: {exception.Message}");
            }
        }

        handlers.Should().HaveCountGreaterThan(150, "alle Handler der drei Module werden geprüft (25.11.2026: 176)");
        handlers.Select(entry => entry.Handler.Assembly).Distinct().Should().HaveCount(3);
        failures.Should().BeEmpty();
    }

    [Fact]
    public void Die_Handler_des_Ablaufs_1_5_bekommen_die_Adapter_des_Hosts()
    {
        var services = HostServices.Create();
        using var provider = HostServices.Build(services);
        using var scope = provider.CreateScope();

        // AddOrderToDossier → P-3 → CreateOrder → P-2, P-1 (Vertrag 1.5).
        scope.ServiceProvider.GetRequiredService<ProjectPorts.IDossierOrderGateway>().IsAvailable.Should().BeTrue();
        scope.ServiceProvider.GetRequiredService<OrderPorts.IDossierDirectory>().IsAvailable.Should().BeTrue();
        scope.ServiceProvider.GetRequiredService<OrderPorts.IQuotationHandoverSource>().IsAvailable.Should().BeTrue();
        scope.ServiceProvider.GetService<IRequestHandler<Helios.Modules.Project.Application.DossierOrders.AddOrderToDossier, FluentResults.Result<Guid>>>()
            .Should().NotBeNull();
        scope.ServiceProvider.GetService<IRequestHandler<Helios.Modules.Order.Application.Orders.CreateOrder, FluentResults.Result<Guid>>>()
            .Should().NotBeNull();
        scope.ServiceProvider.GetService<IRequestHandler<Helios.Modules.Quotation.Application.OfferHandover.MarkOfferOrdered, FluentResults.Result>>()
            .Should().NotBeNull();
    }

    private static bool IsAvailable(Type port, object instance) =>
        port.GetProperty("IsAvailable")?.GetValue(instance) is true;

    private static bool IsHostAdapter(Type? implementation) =>
        implementation is not null
        && implementation.Assembly == typeof(IntegrationRegistration).Assembly
        && (implementation.Namespace ?? string.Empty).StartsWith("Helios.Api.Integration.", StringComparison.Ordinal)
        && implementation.Name.EndsWith("Adapter", StringComparison.Ordinal);

    /// <summary>Alle Handler (Befehle und Abfragen) der Assemblies mit ihrer Schnittstelle für MediatR.</summary>
    private static List<(Type Handler, Type Contract)> HandlersOf(IEnumerable<Assembly> assemblies) =>
        assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false })
            .SelectMany(type => type.GetInterfaces()
                .Where(contract => contract.IsGenericType
                    && (contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
                        || contract.GetGenericTypeDefinition() == typeof(IRequestHandler<>)))
                .Select(contract => (type, contract)))
            .ToList();
}
