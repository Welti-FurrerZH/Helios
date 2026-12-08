using Helios.Api.Integration.Example;
using Helios.Api.Integration.Order.Assignments;
using Helios.Api.Integration.Order.Papers;
using Helios.Api.Integration.Order.PaperLists;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Assignments;
using Helios.Api.Integration.Order.Orders;
using Helios.Api.Integration.Order.Tasks;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Api.Integration.Project.Business;
using Helios.Api.Integration.Project.Core;
using Helios.Api.Integration.Quotation.OfferHandover;
using Helios.Api.Integration.Quotation.OfferCalculations;
using Helios.Api.Integration.Quotation.OfferPositions;
using Helios.Api.Integration.Quotation.OfferPrinting;
using Helios.Api.Integration.Quotation.Offers;
using Helios.Api.Integration.Disposition;
using Helios.Api.Integration.Invoice;
using Helios.Api.Integration.Tablet;
using Helios.Api.Integration.Warehouse;
using Helios.Api.Integration.Order.Feedback;
using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Modules.Disposition.Application.AgencyOrders;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Printing.Ports;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Shared.Domain.Pricing;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration;

/// <summary>
/// Verbindet die Module im Host: trägt die Adapter der Ports ein und liest die Schalter des
/// Rechenkerns (Geschäftskern-Vertrag, Abschnitt 1, Regeln M-4 bis M-6; Vorarbeit V-03).
/// </summary>
/// <remarks>
/// <para>
/// Jedes Modul trägt für jeden seiner Ports eine Ersatz-Umsetzung «nicht verfügbar» mit
/// <c>TryAddScoped</c> ein. Hier ersetzt der Host sie mit
/// <c>services.Replace(ServiceDescriptor.Scoped&lt;IPort, Adapter&gt;())</c>. Weil das Modul nur
/// einträgt, was noch fehlt, und der Host ersetzt, was da ist, spielt die Reihenfolge der
/// Registrierung keine Rolle; <c>Program.cs</c> ruft diese Methode trotzdem nach allen
/// <c>Add…Infrastructure(…)</c> auf.
/// </para>
/// <para>
/// Die Datei ist gemeinsam: Jedes Paket nennt seine Zeilen im Bericht, eingetragen werden sie bei
/// der Zusammenführung in den Block seines Aufrufers.
/// </para>
/// </remarks>
public static class IntegrationRegistration
{
    /// <summary>Konfigurationsabschnitt der Schalter des Rechenkerns (<see cref="PricingOptions"/>).</summary>
    public const string PricingSectionName = "Helios:Pricing";

    /// <summary>Trägt Adapter und Schalter des Rechenkerns ein.</summary>
    /// <param name="services">Die Service-Collection des Hosts.</param>
    /// <param name="configuration">Konfiguration des Hosts; gelesen wird der Abschnitt <see cref="PricingSectionName"/>.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    /// <exception cref="InvalidOperationException">Ein Schalter in <see cref="PricingSectionName"/> ist kein Wahrheitswert.</exception>
    public static IServiceCollection AddHeliosIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Schalter des Rechenkerns: einmal gelesen, für Offerte und Auftrag dieselben (Vertrag 4.1).
        services.Replace(ServiceDescriptor.Singleton(ReadPricingOptions(configuration)));

        // Beispiel und Muster für Ports, Ersatz-Umsetzungen und Adapter (Integration/Example/).
        services.Replace(ServiceDescriptor.Scoped<IUserNameLookup, UserNameLookupAdapter>());

        // Auftrag → Offerte, Dossier (Integration/Order/Orders/; P-1, P-2). Nur zusammen mit P-3 bis P-8
        // sinnvoll: der Verbund ist erst vollständig, wenn alle drei Seiten angeschlossen sind (Welle 3).
        services.Replace(ServiceDescriptor.Scoped<IQuotationHandoverSource, QuotationHandoverSourceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDossierDirectory, DossierDirectoryAdapter>());

        // Auftrag → Stammdaten (Integration/Order/Orders/, Integration/Order/Tasks/).
        services.Replace(ServiceDescriptor.Scoped<IDepartmentDirectory, DepartmentDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<ICustomerDirectory, CustomerDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IItemCatalog, ItemCatalogAdapter>());
        services.Replace(ServiceDescriptor.Scoped<ICurrencyRates, CurrencyRatesAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOrderPriceSource, OrderPriceSourceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOrderVatRates, OrderVatRatesAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOrderResourceDirectory, OrderResourceDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOrderPrintLayoutSource, OrderPrintLayoutSourceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOrderPaperDirectory, OrderPaperDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Singleton(OrderTaskTimeConfiguration.Read(configuration)));

        // Auftrag, Materialschein-Listen und Druckaufträge (Lager-Welle W4, PL; Integration/Order/PaperLists/).
        services.Replace(ServiceDescriptor.Scoped<IEmptySlipItemCatalog, EmptySlipItemCatalogAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IPaperListUsers, PaperListUsersAdapter>());
        services.Replace(ServiceDescriptor.Singleton(OrderPaperConfiguration.Read(configuration)));

        // Auftrag, Rückmeldung (Welle 6): Einstellungen und interner Preis der Amortisation.
        var orderFeedback = OrderFeedbackConfiguration.Read(configuration);
        services.Replace(ServiceDescriptor.Singleton(Microsoft.Extensions.Options.Options.Create(orderFeedback)));
        services.Replace(ServiceDescriptor.Singleton(new AmortizationSettings(orderFeedback.DefaultAmortizationPercent)));
        services.Replace(ServiceDescriptor.Scoped<IAmortizationPriceSource, AmortizationPriceSourceAdapter>());

        // Dossier → Offerte, Auftrag (Integration/Project/Business/; P-3 bis P-7);
        // Dossier → Stammdaten (Integration/Project/Core/).
        services.Replace(ServiceDescriptor.Scoped<IDossierOrderGateway, DossierOrderGatewayAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDossierRelatedSearch, DossierRelatedSearchAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDossierClosingFacts, DossierClosingFactsAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDossierQuotationReader, DossierQuotationReaderAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDossierQuotationWriter, DossierQuotationWriterAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDossierCustomerReader, DossierCustomerReaderAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDossierBranchReader, DossierBranchReaderAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDossierUserReader, DossierUserReaderAdapter>());

        // Offerte → Dossier (Integration/Quotation/OfferHandover/; P-8).
        services.Replace(ServiceDescriptor.Scoped<IOfferDossierDirectory, OfferDossierDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferAddresseeNames, OfferAddresseeNamesAdapter>());

        // Offerte → Stammdaten (Integration/Quotation/Offers/, OfferPositions/, OfferCalculations/, OfferPrinting/).
        services.Replace(ServiceDescriptor.Scoped<IOfferDepartmentDirectory, OfferDepartmentDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferUserContext, OfferUserContextAdapter>());
        services.Replace(ServiceDescriptor.Singleton(new OfferCreationDefaults(
            configuration.GetValue<int?>("Helios:Quotation:DefaultConsultantUserLegacyId"),
            configuration.GetValue<int?>("Helios:Quotation:DefaultSalesUserLegacyId"))));
        services.Replace(ServiceDescriptor.Scoped<IOfferItemCatalog, OfferItemCatalogAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferPriceSource, OfferPriceSourceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferVatRates, OfferVatRatesAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferCurrencyRates, OfferCurrencyRatesAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferApprovalLimits, OfferApprovalLimitsAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferTemplateSource, OfferTemplateSourceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferAddressBook, OfferAddressBookAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferPeople, OfferPeopleAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferTypeTexts, OfferTypeTextsAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOfferPrintLayoutSource, OfferPrintLayoutSourceAdapter>());

        // Disposition (Welle 5): Tafel, Planung, Agentur Bestellung, Listen.
        services.Replace(ServiceDescriptor.Singleton(DispositionConfiguration.Read(configuration)));
        services.Replace(ServiceDescriptor.Scoped<IDispositionOrderGateway, DispositionOrderGatewayAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IBoardTaskLookup, BoardTaskLookupAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDispositionAgencyAssignments, DispositionAgencyAssignmentsAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDispositionResourceDirectory, DispositionResourceDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDispositionItemFunctions, DispositionItemFunctionsAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDispositionNames, DispositionNamesAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IDispositionPrintLookups, DispositionPrintLookupsAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IAgencyOrderPrintLayoutSource, AgencyOrderPrintLayoutSourceAdapter>());

        // Rechnung (Welle 7, R7): Einstellungen und Adapter aller Ports der Rechnung.
        services.AddHeliosInvoiceIntegration(configuration);
        services.AddHeliosTabletIntegration(configuration);

        // Lager (Lager-Welle W1 ff.): Einstellungen und Adapter aller Ports des Lagers.
        services.AddHeliosWarehouseIntegration(configuration);
        services.Replace(ServiceDescriptor.Singleton(new AgencyOrderMailSettings(
            configuration["Helios:Disposition:AgencyOrderMail:CompanyName"] ?? string.Empty,
            configuration.GetValue<bool>("Helios:Disposition:AgencyOrderMail:SendAsUser"))));

        return services;
    }

    /// <summary>
    /// Liest die Schalter aus <see cref="PricingSectionName"/>. Fehlt ein Schlüssel, gilt die Vorgabe
    /// von <see cref="PricingOptions"/> (Verhalten des Originals).
    /// </summary>
    private static PricingOptions ReadPricingOptions(IConfiguration configuration)
    {
        var defaults = new PricingOptions();
        var section = configuration.GetSection(PricingSectionName);
        return new PricingOptions(
            section.GetValue(nameof(PricingOptions.OptionStagesCountInTotal), defaults.OptionStagesCountInTotal),
            section.GetValue(nameof(PricingOptions.HeaderDiscountAppliesToFees), defaults.HeaderDiscountAppliesToFees));
    }
}
