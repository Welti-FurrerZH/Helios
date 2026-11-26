using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// Registrierung des Pakets «Einzelrechnung»: die Ports der Rechnung mit ihren Ersatz-Umsetzungen
/// (Entwurf 6.1; der Host ersetzt sie in <c>AddHeliosIntegration</c> durch Adapter) und die Dienste
/// für Vorschlag, Rechnen, Speichern, Abschliessen und Abgleich.
/// </summary>
public static class InvoiceRegistration
{
    /// <summary>
    /// Aufruf in <c>AddInvoiceInfrastructure</c> des Moduls (Zeile im Bericht des Pakets R2):
    /// <c>services.AddInvoices();</c>. Die Handler findet MediatR über die Assembly des Moduls.
    /// </summary>
    public static IServiceCollection AddInvoices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Ports P-R1 bis P-R10 mit Ersatz-Umsetzung (Muster «_auftrag-bau.md»).
        services.TryAddScoped<IInvoiceOrderGateway, UnavailableInvoiceOrderGateway>();
        services.TryAddScoped<IInvoiceDossierDirectory, UnavailableInvoiceDossierDirectory>();
        services.TryAddScoped<IInvoiceCustomerDirectory, UnavailableInvoiceCustomerDirectory>();
        services.TryAddScoped<IInvoiceAddressBook, UnavailableInvoiceAddressBook>();
        services.TryAddScoped<IInvoiceItemCatalog, UnavailableInvoiceItemCatalog>();
        services.TryAddScoped<IInvoiceFinance, UnavailableInvoiceFinance>();
        services.TryAddScoped<IInvoiceOrganisation, UnavailableInvoiceOrganisation>();
        services.TryAddScoped<IInvoiceTemplateSource, UnavailableInvoiceTemplateSource>();
        services.TryAddScoped<IInvoicePrintLayoutSource, UnavailableInvoicePrintLayoutSource>();
        services.TryAddScoped<IInvoiceMailTexts, UnavailableInvoiceMailTexts>();
        services.TryAddScoped<IInvoiceDocumentArchive, UnavailableInvoiceDocumentArchive>();
        services.TryAddScoped<IInvoiceFeedbackSource, UnavailableInvoiceFeedbackSource>();
        services.TryAddScoped<IInvoiceRentSource, UnavailableInvoiceRentSource>();

        // Einstellungen: Der Host trägt den Abschnitt «Helios:Invoice» als Singleton ein; sonst gelten die Vorgaben.
        services.TryAddSingleton(InvoiceSettings.Default);

        services.TryAddScoped<IInvoiceAccessGuard, InvoiceAccessGuard>();
        services.TryAddScoped<InvoiceComposer>();
        services.TryAddScoped<InvoiceDtoFactory>();
        services.TryAddScoped<InvoiceHeaderProposer>();
        services.TryAddScoped<IInvoiceDraftWriter, InvoiceDraftWriter>();
        services.TryAddScoped<IInvoiceFinalizer, InvoiceFinalizer>();
        services.TryAddSingleton<InvoiceReconcileWorker>();
        return services;
    }
}
