using FluentAssertions;
using Helios.Api.Integration.Tablet;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Order.Infrastructure.Persistence.Tablet;
using Helios.Modules.Tablet.Application.Common.Ports;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using EmployeeTablet = Helios.Modules.Employee.Application.Integration.Tablet;
using ItemTablet = Helios.Modules.Item.Application.Integration.Tablet;
using OrderFeedback = Helios.Modules.Order.Application.Feedback.Integration;
using OrderTablet = Helios.Modules.Order.Application.Integration.Tablet;

namespace Helios.Api.Tests.Integration.Tablet;

/// <summary>
/// Die Dienste des Hosts wie in <c>Program.cs</c> (<see cref="HostServices"/>) und dazu genau die Zeilen,
/// die Paket X2 für die gemeinsamen Dateien nennt: Der Container baut jeden Handler der Zulieferungen an
/// die Schnittstelle zum Tablet und liefert jeden Port des Moduls Tablet (ausser der Dokumentablage) als
/// Adapter des Hosts. Bis die Zeilen eingetragen sind, trägt dieser Test sie selbst ein.
/// </summary>
public sealed class TabletHostRegistrationTests
{
    /// <summary>Die Handler der Zulieferungen (Entwurf XOR 6.2).</summary>
    public static TheoryData<Type> Handlers { get; } = new()
    {
        typeof(OrderTablet.ListTabletMarkedTasksHandler),
        typeof(OrderTablet.ListTabletAutoCloseTasksHandler),
        typeof(OrderTablet.GetTabletTaskExportsHandler),
        typeof(OrderTablet.FindTabletTaskHandler),
        typeof(OrderTablet.SetTaskTransferStatusHandler),
        typeof(OrderFeedback.ApplyTabletReturnHandler),
        typeof(EmployeeTablet.ListTabletEmployeesHandler),
        typeof(EmployeeTablet.ListTabletVehiclesHandler),
        typeof(EmployeeTablet.FindTabletResourcesHandler),
        typeof(EmployeeTablet.ListTabletFunctionsHandler),
        typeof(ItemTablet.ListTabletItemsHandler),
        typeof(ItemTablet.FindTabletItemsHandler),
        typeof(ItemTablet.ListTabletItemsByIdsHandler),
    };

    /// <summary>Die Ports des Moduls Tablet mit Anbieter und ihr Adapter (Integration/Tablet/).</summary>
    public static TheoryData<Type, string> Ports { get; } = new()
    {
        { typeof(ITabletOrderSource), "TabletOrderSourceAdapter" },
        { typeof(ITabletOrderWriter), "TabletOrderWriterAdapter" },
        { typeof(ITabletResourceSource), "TabletResourceSourceAdapter" },
        { typeof(ITabletItemSource), "TabletItemSourceAdapter" },
        { typeof(Helios.Modules.Tablet.Application.Inbound.ITabletReportRowSource), "TabletReportRowSourceAdapter" },
        { typeof(Helios.Modules.Disposition.Application.Common.Ports.IMobilePaperTransfer), "MobilePaperTransferAdapter" },
        { typeof(Helios.Modules.Disposition.Application.Common.Ports.IMobileTransferLog), "MobileTransferLogAdapter" },
    };

    /// <summary>Der Host mit den Zeilen des Berichts von X2.</summary>
    private static ServiceProvider Host()
    {
        var services = HostServices.Create();

        // DependencyInjection.cs des Auftrags (AddOrderInfrastructure).
        services.AddOrderTablet();

        // IntegrationRegistration.cs (AddHeliosIntegration), Block «Tablet».
        services.AddHeliosTabletIntegration(new ConfigurationBuilder().Build());
        return HostServices.Build(services);
    }

    [Theory]
    [MemberData(nameof(Handlers))]
    public void Der_Container_baut_den_Handler_ohne_fehlende_Dienste(Type handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        using var provider = Host();
        using var scope = provider.CreateScope();
        var contract = handler.GetInterfaces().Single(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IRequestHandler<,>));

        var instance = scope.ServiceProvider.GetService(contract);

        instance.Should().NotBeNull($"{handler.Name} ist eingetragen");
        instance!.GetType().Should().Be(handler);
    }

    [Fact]
    public void Mit_der_Zeile_baut_der_Container_jeden_Handler_von_Offerte_Dossier_und_Auftrag()
    {
        using var provider = Host();
        using var scope = provider.CreateScope();
        var handlers = HostServices.BusinessAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false })
            .SelectMany(type => type.GetInterfaces()
                .Where(contract => contract.IsGenericType
                    && (contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
                        || contract.GetGenericTypeDefinition() == typeof(IRequestHandler<>)))
                .Select(contract => (Handler: type, Contract: contract)))
            .ToList();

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

        failures.Should().BeEmpty("mit «services.AddOrderTablet();» bestehen auch BusinessRegistrationTests und InvoiceHostRegistrationTests");
    }

    [Theory]
    [MemberData(nameof(Ports))]
    public void Der_Port_des_Moduls_Tablet_ist_der_Adapter_des_Hosts(Type port, string adapter)
    {
        ArgumentNullException.ThrowIfNull(port);
        using var provider = Host();
        using var scope = provider.CreateScope();

        var instance = scope.ServiceProvider.GetRequiredService(port);

        instance.GetType().Name.Should().Be(adapter);
        instance.GetType().Namespace.Should().StartWith("Helios.Api.Integration.Tablet");
    }
}
