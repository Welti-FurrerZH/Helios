using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence.Series;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Invoice.Infrastructure.Persistence;

/// <summary>
/// Registrierung des Kerns der Rechnung (Paket R1): Repositories, Lesesicht, Nummernvergabe, Klammer
/// des Abschliessens und die Vorgaben der Einstellungen. Aufgerufen aus
/// <c>DependencyInjection.AddInvoiceInfrastructure</c> (Zeile im Bericht des Pakets):
/// <c>services.AddInvoiceCore();</c>
/// </summary>
internal static class InvoicePersistenceRegistration
{
    public static IServiceCollection AddInvoiceCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IInvoiceReadStore, InvoiceReadStore>();
        services.AddScoped<IInvoiceNumberAllocator, InvoiceNumberAllocator>();
        services.AddScoped<IInvoiceFinalizeTransaction, InvoiceFinalizeTransaction>();
        services.AddScoped<IInvoiceSeriesRunRepository, InvoiceSeriesRunRepository>();

        // Nachzug N1 (serie/B8): Sperre je Auftrag und Prüfung der Mietperioden beim Speichern.
        services.AddScoped<IInvoiceSaveGuard, InvoiceSaveGuard>();

        // Vorgaben; der Host ersetzt sie durch die Werte aus «Helios:Invoice» (Entwurf 8.6).
        services.TryAddSingleton(InvoiceSettings.Default);
        services.TryAddSingleton(InvoiceMailSettings.Default);

        return services;
    }
}
