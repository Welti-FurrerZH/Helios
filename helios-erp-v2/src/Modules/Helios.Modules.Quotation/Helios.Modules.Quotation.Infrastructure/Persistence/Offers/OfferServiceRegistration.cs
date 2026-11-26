using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.Offers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Offers;

/// <summary>
/// Registrierung des Kerns der Offerte (Paket 1). <c>AddQuotationInfrastructure</c> ruft
/// <see cref="AddQuotationOffers"/> auf (eine Zeile in der gemeinsamen <c>DependencyInjection.cs</c>).
/// </summary>
public static class OfferServiceRegistration
{
    /// <summary>
    /// Repositories, Vergeber der Nummern, Journal, Kopie und die Ersatz-Umsetzungen der Ports
    /// (Vertrag 1.1, M-5; die Adapter des Hosts ersetzen sie in <c>AddHeliosIntegration</c>).
    /// </summary>
    public static IServiceCollection AddQuotationOffers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOfferRepository, OfferRepository>();
        services.AddScoped<IOfferEventRepository, OfferEventRepository>();
        services.AddScoped<IOfferNumberAllocator, OfferNumberAllocator>();
        services.AddScoped<IOfferJournal, OfferJournal>();
        services.AddScoped<IOfferCopier, OfferCopier>();

        services.TryAddScoped<IOfferDepartmentDirectory, UnavailableOfferDepartmentDirectory>();
        services.TryAddScoped<IOfferUserContext, UnavailableOfferUserContext>();
        services.TryAddSingleton(OfferCreationDefaults.None);
        return services;
    }
}
