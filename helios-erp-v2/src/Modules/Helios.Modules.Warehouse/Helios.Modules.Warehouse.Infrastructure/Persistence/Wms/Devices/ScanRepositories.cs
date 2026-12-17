using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Devices;

// Scanlisten (Entwurf «Scanner-App» 3.2). Jede Abfrage läuft über einen Index: Id (Schlüssel), (tenant_id, user_id,
// function) bzw. (tenant_id, task_id, function); die Übersicht ist durch take begrenzt. Zeilen nur über draft_id.
internal sealed class ScanDraftRepository(WarehouseDbContext context) : IScanDraftRepository
{
    /// <summary>Höchstens so viele Listen je Seite der Übersicht.</summary>
    public const int MaxTake = 500;

    public Task<ScanDraft?> GetAsync(ScanDraftId id, CancellationToken ct = default) =>
        context.Set<ScanDraft>()
            .Include(draft => draft.Lines)
            .FirstOrDefaultAsync(draft => draft.Id == id, ct);

    public Task<ScanDraft?> FindOpenAsync(Guid userId, ScanFunction function, CancellationToken ct = default) =>
        context.Set<ScanDraft>()
            .Include(draft => draft.Lines)
            .FirstOrDefaultAsync(draft => draft.UserId == userId && draft.Function == function && draft.TaskId == null, ct);

    public Task<ScanDraft?> FindForTaskAsync(Guid taskId, ScanFunction function, CancellationToken ct = default)
    {
        Guid? task = taskId;
        return context.Set<ScanDraft>()
            .Include(draft => draft.Lines)
            .FirstOrDefaultAsync(draft => draft.TaskId == task && draft.Function == function, ct);
    }

    public async Task<(IReadOnlyList<ScanDraft> Items, int Total)> SearchOpenAsync(
        ScanFunction? function,
        Guid? userId,
        int skip,
        int take,
        CancellationToken ct = default)
    {
        var query = context.Set<ScanDraft>().AsNoTracking();
        if (userId is { } user)
        {
            query = query.Where(draft => draft.UserId == user);
        }

        if (function is { } chosen)
        {
            query = query.Where(draft => draft.Function == chosen);
        }

        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query
            .OrderByDescending(draft => draft.ModifiedAt ?? draft.CreatedAt)
            .ThenBy(draft => draft.Id)
            .Skip(Math.Max(0, skip))
            .Take(Math.Clamp(take, 1, MaxTake))
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return (items, total);
    }

    public void Add(ScanDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        context.Set<ScanDraft>().Add(draft);
    }

    public void Remove(ScanDraft draft)
    {
        WmsModelBuilding.EnsureTracked(context, draft);
        context.Set<ScanDraft>().Remove(draft);
    }
}

// Artikelnummer-Regeln (3.3): wenige Zeilen je Mandant; Index (tenant_id, client_id, sort_order) ohne gelöschte.
internal sealed class BarcodeRuleRepository(WarehouseDbContext context) : IBarcodeRuleRepository
{
    /// <summary>Höchstens so viele Regeln liest eine Liste.</summary>
    public const int MaxRules = 1_000;

    public async Task<IReadOnlyList<BarcodeRuleData>> ListActiveAsync(Guid? clientId, CancellationToken ct = default)
    {
        var query = context.Set<BarcodeRule>().AsNoTracking().Where(rule => rule.IsActive);
        query = clientId is { } client
            ? query.Where(rule => rule.ClientId == null || rule.ClientId == client)
            : query.Where(rule => rule.ClientId == null);
        return await query
            .OrderBy(rule => rule.SortOrder)
            .ThenBy(rule => rule.Id)
            .Take(MaxRules)
            .Select(rule => new BarcodeRuleData(rule.Id, rule.ClientId, rule.SortOrder, rule.MatchKind, rule.Pattern, rule.Transform))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BarcodeRule>> ListAllAsync(CancellationToken ct = default) =>
        await context.Set<BarcodeRule>()
            .OrderBy(rule => rule.SortOrder)
            .ThenBy(rule => rule.Id)
            .Take(MaxRules)
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public Task<BarcodeRule?> GetAsync(Guid id, CancellationToken ct = default) =>
        context.Set<BarcodeRule>().FirstOrDefaultAsync(rule => rule.Id == id, ct);

    public void Add(BarcodeRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        context.Set<BarcodeRule>().Add(rule);
    }

    public void Remove(BarcodeRule rule)
    {
        WmsModelBuilding.EnsureTracked(context, rule);
        context.Set<BarcodeRule>().Remove(rule);
    }
}
