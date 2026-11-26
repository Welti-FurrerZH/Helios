using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Domain.Checklists;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Project.Infrastructure.Persistence.DossierOrders;

/// <summary>
/// Liest die Bezeichnungen der Auftrags-Checklisten für die Auftragsliste, auch gelöschter
/// Checklisten, in einer Abfrage und ohne ihre Punkte. Nur zum Lesen.
/// </summary>
internal sealed class DossierOrderChecklistReader(ProjectDbContext context) : IDossierOrderChecklistReader
{
    public async Task<IReadOnlyList<DossierOrderChecklistInfo>> FindAsync(
        IReadOnlyCollection<Guid> checklistIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checklistIds);
        if (checklistIds.Count == 0)
        {
            return [];
        }

        // Ohne die Filter des Modells (gelöschte Checklisten beschriften weiter); der Mandant wird
        // deshalb ausdrücklich eingeschränkt.
        var tenantId = context.CurrentTenantId;
        var wanted = checklistIds.Distinct().Select(id => ProjectChecklistId.From(id)).ToList();
        var rows = await context.Set<ProjectChecklist>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(checklist => checklist.TenantId == tenantId && wanted.Contains(checklist.Id))
            .Select(checklist => new { checklist.Id, checklist.Name, checklist.IsDeleted })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Select(row => new DossierOrderChecklistInfo(row.Id.Value, row.Name, row.IsDeleted))
            .ToList();
    }
}
