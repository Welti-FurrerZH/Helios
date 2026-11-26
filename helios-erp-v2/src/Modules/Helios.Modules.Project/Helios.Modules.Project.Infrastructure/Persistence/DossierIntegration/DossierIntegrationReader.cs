using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.Dossiers;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Project.Infrastructure.Persistence.DossierIntegration;

/// <summary>
/// Abfragen für das Angebot des Dossiers nach aussen (Entwurf 8.1, Paket 4). Sie lesen auch
/// gelöschte Zeilen; ohne die Filter des Modells wird der Mandant deshalb ausdrücklich
/// eingeschränkt. Nur zum Lesen.
/// </summary>
internal sealed class DossierIntegrationReader(ProjectDbContext context) : IDossierIntegrationReader
{
    public async Task<IReadOnlyList<ChecklistSerialInvoiceFlags>> FindChecklistFlagsAsync(
        IReadOnlyCollection<Guid> checklistIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checklistIds);
        if (checklistIds.Count == 0)
        {
            return [];
        }

        var tenantId = context.CurrentTenantId;
        var wanted = checklistIds.Distinct().Select(ProjectChecklistId.From).ToList();
        var rows = await context.Set<ProjectChecklist>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(checklist => checklist.TenantId == tenantId && wanted.Contains(checklist.Id))
            .Select(checklist => new { checklist.Id, checklist.IsSerialInvoice, checklist.IsPreliminaryPayment })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Select(row => new ChecklistSerialInvoiceFlags(row.Id.Value, row.IsSerialInvoice, row.IsPreliminaryPayment))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<int, Guid>> ResolveLegacyIdsAsync(
        IReadOnlyCollection<int> legacyIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(legacyIds);
        if (legacyIds.Count == 0)
        {
            return new Dictionary<int, Guid>();
        }

        var tenantId = context.CurrentTenantId;
        var wanted = legacyIds.Distinct().Select(id => (int?)id).ToList();
        var rows = await context.Set<Dossier>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(dossier => dossier.TenantId == tenantId && wanted.Contains(dossier.LegacyId))
            .Select(dossier => new { dossier.LegacyId, dossier.Id })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Der alte Schlüssel ist je Mandant eindeutig (Index, Entwurf 3.7).
        var result = new Dictionary<int, Guid>(rows.Count);
        foreach (var row in rows)
        {
            if (row.LegacyId is { } legacyId)
            {
                result.TryAdd(legacyId, row.Id.Value);
            }
        }

        return result;
    }

    public Task<int> CountChangedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        // Dieselbe Auswahl wie DossierRepository.ListChangedSinceAsync.
        var tenantId = context.CurrentTenantId;
        return context.Set<Dossier>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(dossier => dossier.TenantId == tenantId)
            .CountAsync(dossier => (dossier.ModifiedAt ?? dossier.CreatedAt) >= since, cancellationToken);
    }
}
