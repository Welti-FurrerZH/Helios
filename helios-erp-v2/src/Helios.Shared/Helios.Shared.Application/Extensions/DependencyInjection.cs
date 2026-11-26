using System.Reflection;
using FluentValidation;
using Helios.Shared.Application.Behaviors;
using Mapster;
using MapsterMapper;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Shared.Application.Extensions;

/// <summary>
/// Registrierung des Shared-Application-Kerns im DI-Container.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registriert MediatR inklusive aller Pipeline-Behaviors, die
    /// FluentValidation-Validatoren sowie die Mapster-Konfiguration.
    /// Die Behaviors werden in fester Reihenfolge ausgeführt:
    /// Logging → Validation → Performance → Caching → UnitOfWork.
    /// </summary>
    /// <param name="services">Die Service-Collection.</param>
    /// <param name="assemblies">
    /// Die zu durchsuchenden Assemblies (Modul-Application-Schichten). Ohne Angabe
    /// wird nur die Shared-Application-Assembly berücksichtigt.
    /// </param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    public static IServiceCollection AddSharedApplication(
        this IServiceCollection services,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);

        var scanTargets = assemblies is { Length: > 0 }
            ? assemblies
            : [typeof(DependencyInjection).Assembly];

        services.AddMediatR(configuration => configuration.RegisterServicesFromAssemblies(scanTargets));

        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(PerformanceBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(CachingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(UnitOfWorkBehavior<,>));

        services.AddValidatorsFromAssemblies(scanTargets, includeInternalTypes: true);

        services.AddSharedMapping(scanTargets);

        return services;
    }

    /// <summary>
    /// Registriert ausschliesslich die Mapster-Konfiguration. Nützlich für Tests
    /// und für Hosts, die MediatR eigenständig konfigurieren.
    /// </summary>
    /// <param name="services">Die Service-Collection.</param>
    /// <param name="assemblies">Assemblies mit <c>IRegister</c>-Implementierungen.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    public static IServiceCollection AddSharedMapping(
        this IServiceCollection services,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);

        var configuration = TypeAdapterConfig.GlobalSettings;
        configuration.Default.PreserveReference(true);
        configuration.Default.IgnoreNullValues(false);

        if (assemblies is { Length: > 0 })
        {
            configuration.Scan(assemblies);
        }

        services.TryAddSingleton(configuration);
        services.TryAddScoped<IMapper, Mapper>();

        return services;
    }
}
