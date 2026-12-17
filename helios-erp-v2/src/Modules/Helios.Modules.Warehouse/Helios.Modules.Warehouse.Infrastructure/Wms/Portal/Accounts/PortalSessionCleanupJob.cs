using System.Collections.Concurrent;
using Helios.Modules.Warehouse.Application.Wms.Portal.Access;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Wms.History;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Accounts;

/// <summary>
/// Aufräumen des Portals (WR-P61), einmal je Tag und Mandant über <see cref="WmsJobsWorker"/>: Sitzungen und Einmal-Links,
/// die länger als <see cref="PortalSettings.SessionRetentionDays"/> abgelaufen sind, und Protokolleinträge älter als
/// <see cref="PortalSettings.EventRetentionDays"/>. Der Filter des Kontexts beschränkt jede Löschung auf den Mandanten des
/// Laufs.
/// </summary>
internal sealed class PortalSessionCleanupJob : IWmsIntervalJob
{
    /// <summary>Abstand der Läufe je Mandant.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastRun = new();

    /// <inheritdoc />
    public string Name => "wms-portal-cleanup";

    /// <inheritdoc />
    public IReadOnlyList<string> Permissions { get; } = [PortalAdminPermissions.Delete];

    /// <inheritdoc />
    public async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var tenant = services.GetRequiredService<ITenantContext>();
        if (!tenant.HasTenant)
        {
            return;
        }

        var clock = services.GetRequiredService<IDateTimeProvider>();
        var now = clock.UtcNow;
        var tenantId = tenant.CurrentTenant.Value;
        if (_lastRun.TryGetValue(tenantId, out var last) && now - last < Interval)
        {
            return;
        }

        var settings = services.GetRequiredService<PortalSettings>();
        var context = services.GetRequiredService<WarehouseDbContext>();
        await CleanAsync(context, settings, now, cancellationToken).ConfigureAwait(false);
        _lastRun[tenantId] = now;
    }

    /// <summary>Löscht abgelaufene Sitzungen, Links und alte Protokolleinträge; liefert die Anzahl je Art.</summary>
    internal static async Task<(int Sessions, int Tokens, int Events)> CleanAsync(
        WarehouseDbContext context,
        PortalSettings settings,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var sessionCutoff = now.AddDays(-Math.Max(1, settings.SessionRetentionDays));
        var eventCutoff = now.AddDays(-Math.Max(1, settings.EventRetentionDays));

        var sessions = await ExpiredSessions(context.Set<PortalSession>(), sessionCutoff).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var tokens = await ExpiredTokens(context.Set<PortalCredentialToken>(), sessionCutoff).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var events = await OldEvents(context.Set<PortalEvent>(), eventCutoff).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return (sessions, tokens, events);
    }

    /// <summary>Sitzungen, deren Höchstdauer vor dem Stichtag endete (beendet oder nicht).</summary>
    internal static IQueryable<PortalSession> ExpiredSessions(IQueryable<PortalSession> sessions, DateTimeOffset cutoff) =>
        sessions.Where(session => session.ExpiresAt < cutoff);

    /// <summary>Links, die vor dem Stichtag abliefen.</summary>
    internal static IQueryable<PortalCredentialToken> ExpiredTokens(IQueryable<PortalCredentialToken> tokens, DateTimeOffset cutoff) =>
        tokens.Where(token => token.ExpiresAt < cutoff);

    /// <summary>Protokolleinträge vor dem Stichtag (Index <c>at</c>).</summary>
    internal static IQueryable<PortalEvent> OldEvents(IQueryable<PortalEvent> events, DateTimeOffset cutoff) =>
        events.Where(entry => entry.At < cutoff);
}
