using Helios.Modules.Item.Infrastructure.Persistence.Prices;
using Helios.Modules.Item.Domain.Prices;
using Helios.Modules.Item.Infrastructure.Persistence.Items;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Infrastructure.Persistence.Groups;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Infrastructure.Persistence.Categories;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Item.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Artikel.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddItemInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<ItemDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(ItemDbContext).Assembly.FullName)
                .MigrationsHistoryTable(ItemDbContext.MigrationsHistoryTable, ItemDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<ItemDbContext>());
        services.AddScoped<IItemCategoryRepository, ItemCategoryRepository>();
        services.AddScoped<IItemGroupRepository, ItemGroupRepository>();
        services.AddScoped<IItemRepository, ItemRepository>();
        services.AddScoped<IPriceListRepository, PriceListRepository>();
        services.AddScoped<IPriceListPeriodRepository, PriceListPeriodRepository>();
        services.AddScoped<IItemPriceRepository, ItemPriceRepository>();
        // Gebündelte Abfragen für die Rechnung (Welle 7, R7).
        services.AddItemBatchReader();
        return services;
    }
}
