using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Mailing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>
/// Registrierung des Pakets R4 «Druck und Mail» der Rechnung (Entwurf «Rechnung» 8.1): Druckmodell,
/// PDF, Ablage und Mail. Handler und Validatoren trägt <c>AddSharedApplication</c> aus der Assembly
/// ein. Aufruf: eine Zeile in <c>AddInvoiceInfrastructure</c> bei der Zusammenführung
/// (<c>services.AddInvoicePrintAndMail();</c>, nach <c>services.AddInvoices();</c>).
/// </summary>
/// <remarks>
/// Alles steht mit <c>TryAdd…</c>: Die Reihenfolge spielt keine Rolle, und wer vorher eine eigene
/// Umsetzung einträgt, behält sie. Die Ports (<c>IInvoiceTemplateSource</c>,
/// <c>IInvoicePrintLayoutSource</c>, <c>IInvoiceMailTexts</c>, <c>IInvoiceDocumentArchive</c>,
/// <c>IInvoiceOrganisation</c> …) trägt Paket R2 ein, <c>IInvoiceRepository</c> Paket R1,
/// <c>IPdfRenderer</c> (<c>AddHeliosPrinting</c>) und <c>IMailSender</c> (<c>AddHeliosMail</c>) der
/// Host. Der Zahlteil ist eingeschaltet: <see cref="IInvoicePaymentSlipSource"/> ist
/// <see cref="PrintPaymentSlipSource"/> mit dem Druckbaustein des Pakets R3.
/// </remarks>
public static class InvoicePrintRegistration
{
    public static IServiceCollection AddInvoicePrintAndMail(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IInvoicePaymentSlipSource, PrintPaymentSlipSource>();
        services.TryAddSingleton(InvoiceMailSettings.Default);
        services.TryAddScoped<IInvoicePrintModelLoader, InvoicePrintModelLoader>();
        services.TryAddScoped<IInvoicePdfBuilder, InvoicePdfBuilder>();
        services.TryAddScoped<IInvoicePdfArchive, InvoicePdfArchive>();
        services.TryAddScoped<IInvoiceMailer, InvoiceMailer>();

        return services;
    }
}
