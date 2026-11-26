using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferHandover;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.OfferHandover;

/// <summary>
/// Registrierung der Übergabe an Auftrag und Dossier (Paket 7). <c>AddQuotationInfrastructure</c>
/// ruft <see cref="AddQuotationOfferHandover"/> auf (eine Zeile in der gemeinsamen
/// <c>DependencyInjection.cs</c>).
/// </summary>
public static class OfferHandoverServiceRegistration
{
    /// <summary>
    /// Repositories, die Löschsperre (eine weitere Umsetzung von <see cref="IOfferDeletionGuard"/>)
    /// und die Ersatz-Umsetzungen der Ports P-8 und <see cref="IOfferAddresseeNames"/> (Vertrag
    /// M-5; die Adapter des Hosts ersetzen sie in <c>AddHeliosIntegration</c>, Welle 3).
    /// </summary>
    public static IServiceCollection AddQuotationOfferHandover(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOfferOrderLinkRepository, OfferOrderLinkRepository>();
        services.AddScoped<IOfferSummaryRepository, OfferSummaryRepository>();
        services.AddScoped<IOfferDeletionGuard, OfferHandoverDeletionGuard>();

        services.TryAddScoped<IOfferDossierDirectory, UnavailableOfferDossierDirectory>();
        services.TryAddScoped<IOfferAddresseeNames, UnavailableOfferAddresseeNames>();
        return services;
    }
}
