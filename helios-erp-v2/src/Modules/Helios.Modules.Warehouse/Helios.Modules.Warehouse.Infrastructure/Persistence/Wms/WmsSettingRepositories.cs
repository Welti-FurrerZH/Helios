using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Preismodelle und Distanzen (Entwurf «WMS-Kern» 3.10).
internal sealed class WmsPriceModelRepository(WarehouseDbContext context) : IWmsPriceModelRepository
{
    public Task<WmsPriceModel?> GetAsync(WmsPriceModelId id, CancellationToken cancellationToken) =>
        WithParts().FirstOrDefaultAsync(model => model.Id == id, cancellationToken);

    public Task<WmsPriceModel?> GetByClientAsync(WmsClientId clientId, CancellationToken cancellationToken) =>
        WithParts()
            .Where(model => model.ClientId == clientId)
            .OrderBy(model => model.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(WmsPriceModel model) => context.Set<WmsPriceModel>().Add(model);

    public void Update(WmsPriceModel model) => WmsModelBuilding.EnsureTracked(context, model);

    public Task<WmsPriceDistance?> GetDistanceAsync(WmsPriceDistanceId id, CancellationToken cancellationToken) =>
        context.Set<WmsPriceDistance>().FirstOrDefaultAsync(distance => distance.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WmsPriceDistance>> ListDistancesAsync(WmsClientId clientId, CancellationToken cancellationToken) =>
        await context.Set<WmsPriceDistance>()
            .AsNoTracking()
            .Where(distance => distance.ClientId == clientId)
            .OrderBy(distance => distance.KmFrom)
            .ThenBy(distance => distance.Description)
            .Take(WmsModelBuilding.MaxTake)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void AddDistance(WmsPriceDistance distance) => context.Set<WmsPriceDistance>().Add(distance);

    public void RemoveDistance(WmsPriceDistance distance) => context.Set<WmsPriceDistance>().Remove(distance);

    private IQueryable<WmsPriceModel> WithParts() =>
        context.Set<WmsPriceModel>()
            .Include(model => model.Steps)
            .Include(model => model.StepGroups)
            .Include(model => model.Prices)
            .AsSplitQuery();
}

// Läufe der Bestandshistorie (3.11).
internal sealed class WmsHistoryRepository(WarehouseDbContext context) : IWmsHistoryRepository
{
    /// <summary>Höchstens so viele Läufe je Liste (ein Jahr).</summary>
    public const int MaxRuns = 366;

    public Task<WmsStockHistoryRun?> FindRunAsync(WmsClientId clientId, DateOnly runDate, CancellationToken cancellationToken) =>
        context.Set<WmsStockHistoryRun>()
            .Include(run => run.Lines)
            .FirstOrDefaultAsync(run => run.ClientId == clientId && run.RunDate == runDate, cancellationToken);

    public async Task<IReadOnlyList<WmsStockHistoryRun>> ListRunsAsync(WmsClientId clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await context.Set<WmsStockHistoryRun>()
            .AsNoTracking()
            .Where(run => run.ClientId == clientId && run.RunDate >= from && run.RunDate <= to)
            .OrderBy(run => run.RunDate)
            .Take(MaxRuns)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(WmsStockHistoryRun run) => context.Set<WmsStockHistoryRun>().Add(run);
}

// WMS-Einstellungen der Benutzer (3.12).
internal sealed class WmsUserSettingRepository(WarehouseDbContext context) : IWmsUserSettingRepository
{
    public Task<WmsUserSetting?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        context.Set<WmsUserSetting>().FirstOrDefaultAsync(setting => setting.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<WmsUserSetting>> ListAsync(int take, CancellationToken cancellationToken) =>
        await context.Set<WmsUserSetting>()
            .AsNoTracking()
            .OrderBy(setting => setting.OrderGroup)
            .ThenBy(setting => setting.UserId)
            .Take(WmsModelBuilding.Take(take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(WmsUserSetting setting) => context.Set<WmsUserSetting>().Add(setting);
}

// Altschlüssel des WMS (3.12, E-4); nur die Übernahme schreibt.
internal sealed class WmsLegacyKeyStore(WarehouseDbContext context) : IWmsLegacyKeyStore
{
    public async Task<Guid?> FindAsync(string entity, int legacyId, CancellationToken cancellationToken)
    {
        var name = Entity(entity);
        return await context.Set<WmsLegacyKey>()
            .AsNoTracking()
            .Where(key => key.Entity == name && key.LegacyId == legacyId)
            .Select(key => (Guid?)key.TargetId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<int, Guid>> GetManyAsync(string entity, IReadOnlyCollection<int> legacyIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(legacyIds);
        var name = Entity(entity);
        var result = new Dictionary<int, Guid>();
        foreach (var chunk in WmsModelBuilding.InChunks(legacyIds))
        {
            var rows = await context.Set<WmsLegacyKey>()
                .AsNoTracking()
                .Where(key => key.Entity == name && chunk.Contains(key.LegacyId))
                .Select(key => new { key.LegacyId, key.TargetId })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.LegacyId] = row.TargetId;
            }
        }

        return result;
    }

    public async Task SetAsync(string entity, int legacyId, Guid targetId, CancellationToken cancellationToken)
    {
        var name = Entity(entity);
        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant kann kein Altschlüssel des WMS gespeichert werden.");
        }

        var local = context.Set<WmsLegacyKey>().Local
            .FirstOrDefault(key => key.TenantId == tenantId && key.Entity == name && key.LegacyId == legacyId);
        var existing = local ?? await context.Set<WmsLegacyKey>()
            .FirstOrDefaultAsync(key => key.Entity == name && key.LegacyId == legacyId, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            existing.Retarget(targetId);
            return;
        }

        // Der Mandant gehört zum Schlüssel: vor dem Anhängen setzen (der Interceptor setzt ihn zu spät).
        var created = WmsLegacyKey.Create(name, legacyId, targetId);
        created.SetTenant(tenantId);
        context.Set<WmsLegacyKey>().Add(created);
    }

    private static string Entity(string entity) => WmsValues.Clean(entity).ToLowerInvariant();
}
