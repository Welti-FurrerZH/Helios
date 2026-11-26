using Helios.Modules.Quotation.Infrastructure.Persistence.CalculationTemplates;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Infrastructure.Persistence.MailTexts;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Modules.Quotation.Infrastructure.Persistence.Contracts;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.Quotation.Infrastructure.OfferMailing;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Infrastructure.Persistence.OfferCalculations;
using Helios.Modules.Quotation.Infrastructure.Persistence.OfferPositions;
using Helios.Modules.Quotation.Infrastructure.Persistence.OfferHandover;
using Helios.Modules.Quotation.Infrastructure.Persistence.Offers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Quotation.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Offerten.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddQuotationInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<QuotationDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(QuotationDbContext).Assembly.FullName)
                .MigrationsHistoryTable(QuotationDbContext.MigrationsHistoryTable, QuotationDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<QuotationDbContext>());
        services.AddScoped<IContractRepository, ContractRepository>();
        services.AddScoped<IMailTextRepository, MailTextRepository>();
        services.AddScoped<ICalculationTemplateRepository, CalculationTemplateRepository>();

        // Offerte, Kern (O1): Repositories, Zähler, Journal, Kopierer, Ports mit Ersatz-Umsetzungen.
        services.AddQuotationOffers();

        // Übergabe an Auftrag und Dossier (O7): Verknüpfungen, Kurzangaben, Löschsperre.
        services.AddQuotationOfferHandover();

        // Positionen, Preise, Summen (O2).
        services.AddScoped<IOfferPositionRepository, OfferPositionRepository>();
        services.AddScoped<IOfferTotalsRepository, OfferTotalsRepository>();
        services.AddScoped<OfferRecalculator>();
        services.AddScoped<IOfferRecalculator>(provider => provider.GetRequiredService<OfferRecalculator>());
        services.AddScoped<IOfferAmountReader, OfferAmountReader>();
        services.AddScoped<IOfferPositionReader, OfferPositionReader>();
        services.AddScoped<IOfferStructureParticipant, OfferPositionStructureParticipant>();

        // Verkehrsträger und Kalkulation (O3). IOfferStructureParticipant ist mehrfach eingetragen.
        services.AddScoped<IOfferCarrierRepository, OfferCarrierRepository>();
        services.AddScoped<IOfferCalculationOffers, OfferCalculationOffers>();
        services.AddScoped<IOfferCalculationSources, OfferCalculationSources>();
        services.AddScoped<IOfferCarrierReader, OfferCarrierReader>();
        services.AddScoped<IOfferStructureParticipant, OfferCarrierStructureParticipant>();

        // Druck, Stufe 1 (O4).
        services.AddScoped<IOfferPrintModelLoader, OfferPrintModelLoader>();
        services.AddScoped<IOfferPdfBuilder, OfferPdfBuilder>();
        services.AddScoped<IOfferContractPdfBuilder, OfferPdfBuilder>();

        // Mail und Nachfassen (O5), mit dem täglichen Hintergrunddienst.
        services.AddQuotationOfferMailing();

        // Ports: Ersatz-Umsetzungen, bis der Host einen Adapter einträgt (Integration/Quotation/).
        services.TryAddScoped<IOfferItemCatalog, UnavailableOfferItemCatalog>();
        services.TryAddScoped<IOfferPriceSource, UnavailableOfferPriceSource>();
        services.TryAddScoped<IOfferVatRates, UnavailableOfferVatRates>();
        services.TryAddScoped<IOfferCurrencyRates, UnavailableOfferCurrencyRates>();
        services.TryAddScoped<IOfferApprovalLimits, UnavailableOfferApprovalLimits>();
        services.TryAddScoped<IOfferTemplateSource, UnavailableOfferTemplateSource>();
        services.TryAddScoped<IOfferAddressBook, UnavailableOfferAddressBook>();
        services.TryAddScoped<IOfferPeople, UnavailableOfferPeople>();
        services.TryAddScoped<IOfferTypeTexts, UnavailableOfferTypeTexts>();
        services.TryAddScoped<IOfferPrintLayoutSource, UnavailableOfferPrintLayoutSource>();
        return services;
    }
}
