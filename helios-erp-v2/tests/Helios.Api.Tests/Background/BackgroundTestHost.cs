using System.Collections.Concurrent;
using FluentResults;
using Helios.Api.Background;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Helios.Api.Tests.Background;

/// <summary>
/// Dienste, wie der Runner sie im Host vorfindet, aber ohne Datenbank: Sitzung und angemeldeter
/// Benutzer wie in <c>AddSystemAdminApi</c>, Mandant aus <c>AddSharedInfrastructure</c>, eine
/// Attrappe für <see cref="ISender"/> mit der Liste der Mandanten.
/// </summary>
internal sealed class BackgroundTestHost : IDisposable
{
    public BackgroundTestHost(bool backgroundFirst = false, Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(Logs));
        services.AddSingleton(Sender);
        if (backgroundFirst)
        {
            services.AddHeliosBackground();
        }

        // Wie AddSystemAdminApi: Sitzung der Anfrage und der angemeldete Benutzer daraus.
        services.AddScoped<SessionContext>();
        services.AddScoped<ICurrentUser, SessionCurrentUser>();
        services.AddSharedInfrastructure();
        if (!backgroundFirst)
        {
            services.AddHeliosBackground();
        }

        configure?.Invoke(services);
        Provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public ISender Sender { get; } = Substitute.For<ISender>();

    public CapturingLoggerProvider Logs { get; } = new();

    public ServiceProvider Provider { get; }

    public IBackgroundRunner Runner => Provider.GetRequiredService<IBackgroundRunner>();

    public void TenantsAre(params Guid[] tenantIds)
    {
        IReadOnlyList<LoginCompanyDto> companies = [.. tenantIds.Select((id, index) => new LoginCompanyDto(id, $"Firma {index + 1}"))];
        Sender.Send(Arg.Any<GetLoginCompanies>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(companies)));
    }

    public void Dispose()
    {
        Provider.Dispose();
        Logs.Dispose();
    }
}

/// <summary>Was die Arbeit eines Mandanten in ihrem Scope vorgefunden hat.</summary>
internal sealed record ObservedScope(
    IServiceProvider Services,
    Guid TenantId,
    bool HasTenant,
    bool IsAuthenticated,
    string? UserName,
    Guid? UserId,
    Guid? UserTenantId,
    IReadOnlyCollection<string> Permissions,
    bool HasSession);

internal static class Observe
{
    public static ObservedScope Scope(IServiceProvider services)
    {
        var tenant = services.GetRequiredService<ITenantContext>();
        var user = services.GetRequiredService<ICurrentUser>();
        return new ObservedScope(
            services,
            tenant.HasTenant ? tenant.CurrentTenant.Value : Guid.Empty,
            tenant.HasTenant,
            user.IsAuthenticated,
            user.UserName,
            user.Id?.Value,
            user.TenantId?.Value,
            [.. user.Permissions],
            services.GetRequiredService<SessionContext>().Current is not null);
    }
}

/// <summary>Protokoll, das jede Zeile samt Ausnahme festhält.</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<(LogLevel Level, string Text)> _entries = new();

    public IReadOnlyList<(LogLevel Level, string Text)> Entries => [.. _entries];

    public string AllText => string.Join("\n", _entries.Select(entry => entry.Text));

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(_entries);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(ConcurrentQueue<(LogLevel Level, string Text)> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception);
            if (exception is not null)
            {
                text += " | " + exception;
            }

            entries.Enqueue((logLevel, text));
        }
    }
}
