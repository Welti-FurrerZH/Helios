using System.Security.Cryptography;
using System.Text;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Keys;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Tablet.Infrastructure.Persistence;

/// <summary>
/// Schlüssel in den Dateien (XR-15 bis XR-17). Ein neuer Eintrag wird nur verfolgt und mit dem
/// nächsten Speichern geschrieben (5.2 Schritt 4). Der Zähler wird unteilbar in der Datenbank
/// weitergezählt; scheitert das Speichern danach, bleibt eine Lücke (unschädlich: vergeben ist ein
/// Schlüssel erst mit seinem Eintrag). Zwei gleichzeitige Einträge für dieselbe Sache verhindert der
/// eindeutige Index; der zweite Befehl meldet einen Konflikt. Als <see cref="IExternalKeyLookup"/> liest
/// er nur (Probelauf): kein neuer Eintrag, kein Zählerschritt.
/// </summary>
internal sealed class ExternalKeyStore(TabletDbContext context) : IExternalKeys, IExternalKeyLookup
{
    private const int ChunkSize = 200;

    private DbSet<TabletExternalKey> Keys => context.Set<TabletExternalKey>();

    private DbSet<TabletKeyCounter> Counters => context.Set<TabletKeyCounter>();

    public async Task<int> ResolveAsync(int kind, Guid entityId, int? legacyId, CancellationToken cancellationToken)
    {
        EnsureKind(kind);
        if (entityId == Guid.Empty)
        {
            throw new ArgumentException("Die Sache des Schlüssels fehlt.", nameof(entityId));
        }

        var local = Keys.Local.FirstOrDefault(key => key.Kind == kind && key.EntityId == entityId);
        if (local is not null)
        {
            return local.ExternalKey;
        }

        var existing = await Keys.AsNoTracking()
            .Where(key => key.Kind == kind && key.EntityId == entityId)
            .Select(key => (int?)key.ExternalKey)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (existing is { } found)
        {
            return found;
        }

        int value;
        bool isLegacy;
        if (legacyId is > 0)
        {
            (value, isLegacy) = (legacyId.Value, true);
        }
        else
        {
            (value, isLegacy) = (await NextCounterValueAsync(kind, cancellationToken).ConfigureAwait(false), false);
        }

        if (!ExternalKeyRules.IsValidKey(kind, value))
        {
            throw new InvalidOperationException($"{TabletRules.KeysVehicleRange}: Der Schlüssel passt nicht zur Art {kind} (Fahrzeuge unter 100000).");
        }

        await Keys.AddAsync(TabletExternalKey.Create(Guid.CreateVersion7(), kind, entityId, value, isLegacy), cancellationToken).ConfigureAwait(false);
        return value;
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ResolveManyAsync(int kind, IReadOnlyList<(Guid EntityId, int? LegacyId)> entities, CancellationToken cancellationToken)
    {
        EnsureKind(kind);
        ArgumentNullException.ThrowIfNull(entities);

        var result = new Dictionary<Guid, int>();
        var distinct = entities.Where(entity => entity.EntityId != Guid.Empty)
            .GroupBy(entity => entity.EntityId)
            .Select(group => group.First())
            .ToList();
        foreach (var chunk in distinct.Chunk(ChunkSize))
        {
            var ids = chunk.Select(entity => entity.EntityId).ToList();
            var rows = await Keys.AsNoTracking()
                .Where(key => key.Kind == kind && ids.Contains(key.EntityId))
                .Select(key => new { key.EntityId, key.ExternalKey })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.EntityId] = row.ExternalKey;
            }
        }

        foreach (var (entityId, legacyId) in distinct)
        {
            if (!result.ContainsKey(entityId))
            {
                result[entityId] = await ResolveAsync(kind, entityId, legacyId, cancellationToken).ConfigureAwait(false);
            }
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<Guid, int>> FindKeysAsync(int kind, IReadOnlyList<Guid> entityIds, CancellationToken cancellationToken)
    {
        EnsureKind(kind);
        ArgumentNullException.ThrowIfNull(entityIds);

        var result = new Dictionary<Guid, int>();
        foreach (var local in Keys.Local.Where(key => key.Kind == kind && entityIds.Contains(key.EntityId)))
        {
            result[local.EntityId] = local.ExternalKey;
        }

        foreach (var chunk in entityIds.Where(id => id != Guid.Empty && !result.ContainsKey(id)).Distinct().Chunk(ChunkSize))
        {
            var rows = await Keys.AsNoTracking()
                .Where(key => key.Kind == kind && chunk.Contains(key.EntityId))
                .Select(key => new { key.EntityId, key.ExternalKey })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.EntityId] = row.ExternalKey;
            }
        }

        return result;
    }

    public async Task<Guid?> FindEntityAsync(int kind, int externalKey, CancellationToken cancellationToken)
    {
        EnsureKind(kind);
        var local = Keys.Local.FirstOrDefault(key => key.Kind == kind && key.ExternalKey == externalKey);
        if (local is not null)
        {
            return local.EntityId;
        }

        return await Keys.AsNoTracking()
            .Where(key => key.Kind == kind && key.ExternalKey == externalKey)
            .Select(key => (Guid?)key.EntityId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<int, Guid>> FindEntitiesAsync(int kind, IReadOnlyList<int> externalKeys, CancellationToken cancellationToken)
    {
        EnsureKind(kind);
        ArgumentNullException.ThrowIfNull(externalKeys);

        var result = new Dictionary<int, Guid>();
        foreach (var local in Keys.Local.Where(key => key.Kind == kind && externalKeys.Contains(key.ExternalKey)))
        {
            result[local.ExternalKey] = local.EntityId;
        }

        foreach (var chunk in externalKeys.Distinct().Where(key => !result.ContainsKey(key)).Chunk(ChunkSize))
        {
            var rows = await Keys.AsNoTracking()
                .Where(key => key.Kind == kind && chunk.Contains(key.ExternalKey))
                .Select(key => new { key.ExternalKey, key.EntityId })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.ExternalKey] = row.EntityId;
            }
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<int, int>> GetCountersAsync(CancellationToken cancellationToken) =>
        await Counters.AsNoTracking()
            .ToDictionaryAsync(counter => counter.Kind, counter => counter.NextValue, cancellationToken)
            .ConfigureAwait(false);

    public async Task SetCounterAsync(int kind, int nextValue, CancellationToken cancellationToken)
    {
        EnsureKind(kind);
        if ((kind is ExternalKeyKinds.Vehicle or ExternalKeyKinds.AgencyVehicle) && nextValue >= ExternalKeyRules.VehicleKeyLimit)
        {
            throw new InvalidOperationException($"{TabletRules.KeysVehicleRange}: Fahrzeugschlüssel bleiben unter 100000.");
        }

        var counter = await Counters.FirstOrDefaultAsync(candidate => candidate.Kind == kind, cancellationToken).ConfigureAwait(false);
        if (counter is null)
        {
            await Counters.AddAsync(TabletKeyCounter.Create(Guid.CreateVersion7(), kind, nextValue), cancellationToken).ConfigureAwait(false);
            return;
        }

        counter.RaiseTo(nextValue);
    }

    private async Task<int> NextCounterValueAsync(int kind, CancellationToken cancellationToken)
    {
        var tenantId = context.CurrentTenantId;
        var values = await context.Database
            .SqlQuery<int>($"UPDATE tablet.key_counters SET next_value = next_value + 1 WHERE tenant_id = {tenantId} AND kind = {kind} AND is_deleted = false RETURNING next_value - 1 AS \"Value\"")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (values.Count == 0)
        {
            throw new InvalidOperationException($"{TabletRules.KeysCounterMissing}: Für die Schlüsselart {kind} ist kein Zähler eingerichtet (InitializeExternalKeys).");
        }

        return values[0];
    }

    private static void EnsureKind(int kind)
    {
        if (!ExternalKeyKinds.IsValid(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Schlüsselart.");
        }
    }
}

/// <summary>
/// Sperre je Mandant und Name über eine Sitzungssperre der Datenbank (<c>pg_try_advisory_lock</c>,
/// Entwurf 5). Die Verbindung bleibt geöffnet, solange die Sperre gehalten wird.
/// </summary>
internal sealed class TabletStepLock(TabletDbContext context) : ITabletStepLock
{
    public async Task<IAsyncDisposable?> TryAcquireAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var key = LockKey(context.CurrentTenantId, name);

        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var acquired = await context.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_lock({key}) AS \"Value\"")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (acquired.Count == 1 && acquired[0])
        {
            return new Lease(context, key);
        }

        await context.Database.CloseConnectionAsync().ConfigureAwait(false);
        return null;
    }

    /// <summary>Fester 64-Bit-Schlüssel aus Mandant und Name (unabhängig vom Prozess).</summary>
    internal static long LockKey(Guid tenantId, string name)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat("helios.tablet:", tenantId.ToString("N"), ":", name)));
        return BitConverter.ToInt64(bytes, 0);
    }

    private sealed class Lease(TabletDbContext context, long key) : IAsyncDisposable
    {
        private bool _released;

        public async ValueTask DisposeAsync()
        {
            if (_released)
            {
                return;
            }

            _released = true;
            try
            {
                _ = await context.Database
                    .SqlQuery<bool>($"SELECT pg_advisory_unlock({key}) AS \"Value\"")
                    .ToListAsync(CancellationToken.None)
                    .ConfigureAwait(false);
            }
            finally
            {
                await context.Database.CloseConnectionAsync().ConfigureAwait(false);
            }
        }
    }
}
