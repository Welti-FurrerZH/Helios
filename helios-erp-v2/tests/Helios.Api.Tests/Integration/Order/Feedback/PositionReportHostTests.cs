using FluentAssertions;
using Helios.Api.Integration;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Modules.Order.Domain.Feedback;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.Feedback;

/// <summary>
/// Der Container des Hosts mit den Zeilen des Pakets R2 (Bericht): jeder Handler des Reiters
/// «Auftragsdetail» lässt sich bauen, und der Port für den internen Preis kommt als Adapter aus
/// <c>Integration/</c>. Muster: <c>BusinessRegistrationTests</c>.
/// </summary>
/// <remarks>
/// Bis zur Zusammenführung der Welle trägt der Test die Zeilen selbst ein (danach ohne Wirkung);
/// Repository und Lesesicht des Fundaments (Paket R1) ersetzt er durch Attrappen, solange
/// <c>AddOrderFeedbackFoundation</c> nicht in <c>AddOrderInfrastructure</c> steht.
/// </remarks>
public sealed class PositionReportHostTests
{
    private static ServiceCollection HostWithPackageLines()
    {
        var services = HostServices.Create();
        var configuration = (IConfiguration)services.Last(descriptor => descriptor.ServiceType == typeof(IConfiguration)).ImplementationInstance!;

        // Fundament (R1), falls noch nicht eingetragen.
        services.TryAddScoped(_ => Substitute.For<IOrderFeedbackReader>());
        services.TryAddScoped(_ => Substitute.For<IOrderPositionReportRepository>());

        // Zeile für AddOrderInfrastructure und Zeilen für AddHeliosIntegration.
        services.AddOrderPositionReports();
        AmortizationPriceSourceAdapterTests.AddPackageLines(services, configuration);
        return services;
    }

    [Fact]
    public void Der_Container_baut_jeden_Handler_des_Auftragsdetails()
    {
        var handlers = typeof(ListPositionReports).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.Namespace == typeof(ListPositionReports).Namespace)
            .SelectMany(type => type.GetInterfaces()
                .Where(contract => contract.IsGenericType
                    && (contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
                        || contract.GetGenericTypeDefinition() == typeof(IRequestHandler<>)))
                .Select(contract => (Handler: type, Contract: contract)))
            .ToList();
        using var provider = HostServices.Build(HostWithPackageLines());
        using var scope = provider.CreateScope();

        handlers.Select(entry => entry.Handler.Name).Should().BeEquivalentTo(
            "ListPositionReportsHandler",
            "GetAmortizationPriceHandler",
            "GetAmortizationSettingsHandler",
            "SavePositionReportsHandler",
            "DeletePositionReportHandler",
            "BuildAmortizationReportHandler");
        foreach (var (handler, contract) in handlers)
        {
            scope.ServiceProvider.GetRequiredService(contract).Should().BeOfType(handler);
        }
    }

    [Fact]
    public void Der_Port_fuer_den_internen_Preis_kommt_im_Host_als_Adapter_und_die_Vorgaben_aus_appsettings_json()
    {
        var services = HostWithPackageLines();
        using var provider = HostServices.Build(services);
        using var scope = provider.CreateScope();

        var descriptor = services.Where(candidate => candidate.ServiceType == typeof(IAmortizationPriceSource)).Should().ContainSingle().Subject;
        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        var port = scope.ServiceProvider.GetRequiredService<IAmortizationPriceSource>();
        port.IsAvailable.Should().BeTrue();
        port.GetType().Assembly.Should().BeSameAs(typeof(IntegrationRegistration).Assembly);
        port.GetType().Namespace.Should().Be("Helios.Api.Integration.Order.Feedback");

        // Ohne Abschnitt in appsettings.json und mit den Zeilen des Berichts: dieselben Werte (83, 75).
        scope.ServiceProvider.GetRequiredService<AmortizationSettings>().Should().Be(AmortizationSettings.Original);
        services.Where(candidate => candidate.ServiceType == typeof(AmortizationSettings)).Should().ContainSingle();
    }
}
