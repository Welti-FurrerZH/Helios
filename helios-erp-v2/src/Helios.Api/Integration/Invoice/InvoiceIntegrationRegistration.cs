using Helios.Api.Integration.Invoice.Addresses;
using Helios.Api.Integration.Invoice.Customers;
using Helios.Api.Integration.Invoice.Documents;
using Helios.Api.Integration.Invoice.Dossiers;
using Helios.Api.Integration.Invoice.Finance;
using Helios.Api.Integration.Invoice.Items;
using Helios.Api.Integration.Invoice.Orders;
using Helios.Api.Integration.Invoice.Organisation;
using Helios.Api.Integration.Invoice.Rental;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Series;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Invoice;

/// <summary>
/// Verbindet die Rechnung mit den gebauten Modulen (Welle 7, Paket R7; Entwurf Rechnung 6.1): trägt
/// die Einstellungen der Rechnung und die Adapter ihrer Ports ein. Aufgerufen aus
/// <see cref="IntegrationRegistration.AddHeliosIntegration"/> (eine Zeile bei der Zusammenführung):
/// <c>services.AddHeliosInvoiceIntegration(configuration);</c>
/// </summary>
/// <remarks>
/// <para>
/// Wie überall ersetzt der Host die Ersatz-Umsetzungen des Moduls mit
/// <c>services.Replace(ServiceDescriptor.Scoped&lt;IPort, Adapter&gt;())</c>; die Reihenfolge der
/// Registrierung spielt keine Rolle.
/// </para>
/// <para>
/// Ohne Adapter bleibt: <c>IInvoiceDocumentArchive</c> (die Dokumentablage, Vertrag V-12, ist nicht
/// gebaut); dafür gilt die Ersatz-Umsetzung des Moduls. <c>IInvoiceRentSource</c> ist seit Lager-Welle W1
/// an das Mietkonto angeschlossen (Integration/Invoice/Rental/).
/// </para>
/// <para>
/// <see cref="IDossierInvoiceLink"/> schliesst die beiden Adapter des Dossiers an die Rechnung an
/// (Abschlussdatum, Suche nach Rechnungsnummer; Entwurf 6.5).
/// </para>
/// </remarks>
public static class InvoiceIntegrationRegistration
{
    /// <summary>Trägt Einstellungen und Adapter der Rechnung ein.</summary>
    /// <param name="services">Die Service-Collection des Hosts.</param>
    /// <param name="configuration">Konfiguration des Hosts; gelesen wird der Abschnitt <c>Helios:Invoice</c>.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    public static IServiceCollection AddHeliosInvoiceIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Einstellungen der Rechnung (Entwurf 8.6): einmal gelesen.
        services.Replace(ServiceDescriptor.Singleton(InvoiceConfiguration.Read(configuration)));
        services.Replace(ServiceDescriptor.Singleton(InvoiceConfiguration.ReadMail(configuration)));

        // Rechnung → Auftrag und Rückmeldung (Integration/Invoice/Orders/; P-R1, P-R9).
        services.Replace(ServiceDescriptor.Scoped<IInvoiceOrderGateway, InvoiceOrderGatewayAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IInvoiceFeedbackSource, InvoiceFeedbackSourceAdapter>());

        // Serienfakturierung → Auftrag: Positionen jedes Status und Etappen (Befund serie/B1, B2; Nachzug N2).
        services.Replace(ServiceDescriptor.Scoped<ISeriesOrderPositionSource, SeriesOrderPositionSourceAdapter>());

        // Rechnung → Dossier, Kunde, Adresse, Artikel, Finanzen, Systemverwaltung (P-R2 bis P-R7).
        services.Replace(ServiceDescriptor.Scoped<IInvoiceDossierDirectory, InvoiceDossierDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IInvoiceCustomerDirectory, InvoiceCustomerDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IInvoiceAddressBook, InvoiceAddressBookAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IInvoiceItemCatalog, InvoiceItemCatalogAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IInvoiceFinance, InvoiceFinanceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IInvoiceOrganisation, InvoiceOrganisationAdapter>());

        // Rechnung → Dokumente und Mailtext (Integration/Invoice/Documents/; P-R8 ohne Ablage).
        services.Replace(ServiceDescriptor.Scoped<IInvoiceTemplateSource, InvoiceTemplateSourceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IInvoicePrintLayoutSource, InvoicePrintLayoutSourceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IInvoiceMailTexts, InvoiceMailTextsAdapter>());

        // Dossier → Rechnung: Abschlussdatum und Suche nach Rechnungsnummer (Integration/Project/Business/).
        services.Replace(ServiceDescriptor.Scoped<IDossierInvoiceLink, DossierInvoiceLinkAdapter>());


        // Rechnung → Mietkonto (Integration/Invoice/Rental/; P-R10, Lager-Welle W1).
        services.Replace(ServiceDescriptor.Scoped<IInvoiceRentSource, InvoiceRentSourceAdapter>());

        return services;
    }
}
