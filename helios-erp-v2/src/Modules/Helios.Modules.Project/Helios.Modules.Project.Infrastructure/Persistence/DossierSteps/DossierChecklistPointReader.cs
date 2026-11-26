using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Infrastructure.Persistence.Checklists;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Project.Infrastructure.Persistence.DossierSteps;

/// <summary>
/// Liest Punkte der Projektchecklisten für die Schritte, auch gelöschte Punkte und Punkte
/// gelöschter Checklisten (Entwurf 8.4, Paket 2). Nur zum Lesen.
/// </summary>
internal sealed class DossierChecklistPointReader(ProjectDbContext context) : IDossierChecklistPointReader
{
    public async Task<IReadOnlyList<DossierChecklistPoint>> FindAsync(
        IReadOnlyCollection<ProjectChecklistStepId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        // Punkte tragen keinen Filter; die Checkliste schon (gelöscht, Mandant). Ohne die Filter des
        // Modells wird der Mandant über die Checkliste ausdrücklich eingeschränkt.
        var tenantId = context.CurrentTenantId;
        var wanted = ids.Distinct().ToList();
        var rows = await (
                from step in context.Set<ProjectChecklistStep>().AsNoTracking()
                join checklist in context.Set<ProjectChecklist>().IgnoreQueryFilters().AsNoTracking()
                    on EF.Property<ProjectChecklistId>(step, ProjectChecklistStepConfiguration.ChecklistIdProperty) equals checklist.Id
                where checklist.TenantId == tenantId && wanted.Contains(step.Id)
                select new
                {
                    step.Id,
                    ChecklistId = checklist.Id,
                    step.SortOrder,
                    step.Name,
                    step.IsRequired,
                    step.IsUserInput,
                    step.ContextType,
                    step.ReferenceContextType,
                    step.TextDocumentId,
                    step.IsDeleted,
                })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Select(row => new DossierChecklistPoint(
                row.Id,
                row.ChecklistId,
                row.SortOrder,
                row.Name,
                row.IsRequired,
                row.IsUserInput,
                row.ContextType,
                row.ReferenceContextType,
                row.TextDocumentId,
                row.IsDeleted))
            .ToList();
    }
}
