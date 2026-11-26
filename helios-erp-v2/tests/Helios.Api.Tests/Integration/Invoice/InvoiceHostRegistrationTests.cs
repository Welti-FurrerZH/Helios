using FluentAssertions;
using Helios.Api.Integration.Invoice;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Item.Infrastructure.Persistence.Items;
using Helios.Modules.Order.Infrastructure.Persistence.Invoicing;
using Helios.Modules.Project.Application.Common.Ports;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using FinanceBanks = Helios.Modules.Finance.Application.Banks;
using ItemItems = Helios.Modules.Item.Application.Items;
using OrderIntegration = Helios.Modules.Order.Application.Integration;
using OrderInvoicing = Helios.Modules.Order.Application.Integration.Invoicing;
using SystemAdminCompanies = Helios.Modules.SystemAdmin.Application.Companies;

namespace Helios.Api.Tests.Integration.Invoice;

/// <summary>
/// Die Dienste des Hosts wie in <c>Program.cs</c> (<see cref="HostServices"/>) und dazu genau die Zeilen,
/// die Paket R7 für die gemeinsamen Dateien nennt: Der Container baut jeden Handler der Angebote an die
/// Rechnung und liefert jeden Port der Rechnung als Adapter des Hosts. Bis die Zeilen eingetragen sind,
/// trägt dieser Test sie selbst ein.
/// </summary>
public sealed class InvoiceHostRegistrationTests
{
    /// <summary>Die Handler der Angebote an die Rechnung (Entwurf Rechnung 6.3, 6.4; Auftrag «Welle 7»).</summary>
    public static TheoryData<Type> Handlers { get; } = new()
    {
        typeof(OrderIntegration.ListBillableTasksHandler),
        typeof(OrderIntegration.ListBillablePositionsHandler),
        typeof(OrderIntegration.GetOrderInvoicingHeadersHandler),
        typeof(OrderIntegration.SyncInvoicePositionsHandler),
        typeof(OrderIntegration.ReleaseInvoicePositionsHandler),
        typeof(OrderIntegration.MarkTasksAsInvoicedHandler),
        typeof(OrderIntegration.ListDraftInvoiceReferencesHandler),
        typeof(OrderIntegration.MarkInvoicedHandler),
        typeof(OrderIntegration.ResetInvoicedHandler),
        typeof(OrderIntegration.MarkPositionsAsInvoicedHandler),
        typeof(OrderInvoicing.ListReportedHoursHandler),
        typeof(OrderInvoicing.MarkReportedHoursInvoicedHandler),
        typeof(OrderInvoicing.ResetReportedHoursInvoicedHandler),
        typeof(ItemItems.ListItemOptionsByIdsHandler),
        typeof(ItemItems.ListItemOptionsByNumbersHandler),
        typeof(ItemItems.FindItemPricesHandler),
        typeof(ItemItems.ListServiceItemsByFunctionsHandler),
        typeof(FinanceBanks.GetBankPaymentProfileHandler),
        typeof(FinanceBanks.GetInvoiceBankHandler),
        typeof(SystemAdminCompanies.GetCompanyInvoiceProfileHandler),
        typeof(SystemAdminCompanies.GetUserInvoiceFlagsHandler),
        typeof(SystemAdminCompanies.ListUserInvoiceFlagsByIdsHandler),
        typeof(SystemAdminCompanies.ListDepartmentInvoiceRemarksHandler),
    };

    /// <summary>Die Ports der Rechnung mit Anbieter und ihr Adapter (Integration/Invoice/).</summary>
    public static TheoryData<Type, string> Ports { get; } = new()
    {
        { typeof(IInvoiceOrderGateway), "InvoiceOrderGatewayAdapter" },
        { typeof(IInvoiceFeedbackSource), "InvoiceFeedbackSourceAdapter" },
        { typeof(IInvoiceDossierDirectory), "InvoiceDossierDirectoryAdapter" },
        { typeof(IInvoiceCustomerDirectory), "InvoiceCustomerDirectoryAdapter" },
        { typeof(IInvoiceAddressBook), "InvoiceAddressBookAdapter" },
        { typeof(IInvoiceItemCatalog), "InvoiceItemCatalogAdapter" },
        { typeof(IInvoiceFinance), "InvoiceFinanceAdapter" },
        { typeof(IInvoiceOrganisation), "InvoiceOrganisationAdapter" },
        { typeof(IInvoiceTemplateSource), "InvoiceTemplateSourceAdapter" },
        { typeof(IInvoicePrintLayoutSource), "InvoicePrintLayoutSourceAdapter" },
        { typeof(IInvoiceMailTexts), "InvoiceMailTextsAdapter" },
    };

    /// <summary>Der Host mit den Zeilen des Berichts von R7.</summary>
    private static ServiceProvider Host()
    {
        var services = HostServices.Create();

        // DependencyInjection.cs des Auftrags (AddOrderInfrastructure) und des Artikels (AddItemInfrastructure).
        services.AddOrderInvoicing();
        services.AddItemBatchReader();

        // IntegrationRegistration.cs (AddHeliosIntegration), Block «Rechnung».
        services.AddHeliosInvoiceIntegration(new ConfigurationBuilder().Build());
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
    public void Mit_den_Zeilen_baut_der_Container_auch_jeden_uebrigen_Handler_von_Offerte_Dossier_und_Auftrag()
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

        handlers.Should().HaveCountGreaterThan(150);
        failures.Should().BeEmpty("mit «services.AddOrderInvoicing();» besteht auch BusinessRegistrationTests");
    }

    [Theory]
    [MemberData(nameof(Ports))]
    public void Der_Port_der_Rechnung_ist_der_Adapter_des_Hosts(Type port, string adapter)
    {
        ArgumentNullException.ThrowIfNull(port);
        using var provider = Host();
        using var scope = provider.CreateScope();

        var instance = scope.ServiceProvider.GetRequiredService(port);

        instance.GetType().Name.Should().Be(adapter);
        instance.GetType().Namespace.Should().StartWith("Helios.Api.Integration.Invoice");
    }

    [Fact]
    public void Die_Adapter_des_Dossiers_sind_an_die_Rechnung_angeschlossen()
    {
        using var provider = Host();
        using var scope = provider.CreateScope();

        // Die Schnittstelle zur Rechnung gehört dem Host und ist internal: über ihren Namen geholt.
        var link = typeof(InvoiceIntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Invoice.Dossiers.IDossierInvoiceLink", throwOnError: true)!;

        scope.ServiceProvider.GetRequiredService(link).GetType().Name.Should().Be("DossierInvoiceLinkAdapter");
        scope.ServiceProvider.GetRequiredService<IDossierClosingFacts>().GetType().Name.Should().Be("DossierClosingFactsAdapter");
        scope.ServiceProvider.GetRequiredService<IDossierRelatedSearch>().GetType().Name.Should().Be("DossierRelatedSearchAdapter");
    }
}
