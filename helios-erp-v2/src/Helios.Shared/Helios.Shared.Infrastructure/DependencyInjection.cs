using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Shared.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registriert die modulübergreifende Infrastruktur: Uhr, Mandantenkontext und den
    /// Speicher-Interceptor. Der Host muss zusätzlich eine <see cref="ICurrentUser"/>-Implementierung
    /// registrieren.
    /// </summary>
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.TryAddScoped<ITenantContext, CurrentUserTenantContext>();
        services.TryAddScoped<AuditingInterceptor>();
        return services;
    }
}

/// <summary>Systemuhr. Die Schweizer Zeitzone ist <c>Europe/Zurich</c>.</summary>
public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public TimeZoneInfo SwissTimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public DateTimeOffset NowInSwitzerland => TimeZoneInfo.ConvertTime(UtcNow, SwissTimeZone);

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);
}

/// <summary>
/// Mandant der laufenden Anfrage: der Mandant des angemeldeten Benutzers, ausser ein
/// Hintergrundjob hat mit <see cref="BeginScope"/> ausdrücklich einen anderen gesetzt.
/// </summary>
public sealed class CurrentUserTenantContext(ICurrentUser currentUser) : ITenantContext
{
    private readonly Stack<TenantId> _scopes = new();

    public TenantId CurrentTenant =>
        _scopes.Count > 0 ? _scopes.Peek() : currentUser.TenantId ?? TenantId.Empty;

    public bool HasTenant => !CurrentTenant.IsEmpty;

    public IDisposable BeginScope(TenantId tenantId)
    {
        _scopes.Push(tenantId);
        return new Scope(_scopes);
    }

    private sealed class Scope(Stack<TenantId> scopes) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            scopes.Pop();
        }
    }
}
