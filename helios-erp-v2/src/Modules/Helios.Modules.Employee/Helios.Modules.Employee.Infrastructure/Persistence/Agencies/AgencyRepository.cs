using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Employee.Infrastructure.Persistence.Agencies;

/// <summary>
/// Datenzugriff auf Agenturen. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten
/// für jede Abfrage.
/// </summary>
internal sealed class AgencyRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IAgencyRepository
{
    private DbSet<Agency> Agencies => context.Set<Agency>();

    public Task<Agency?> GetByIdAsync(AgencyId id, CancellationToken cancellationToken = default) =>
        Agencies.FirstOrDefaultAsync(agency => agency.Id == id, cancellationToken);

    public async Task AddAsync(Agency entity, CancellationToken cancellationToken = default) =>
        await Agencies.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Agenturen werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(Agency entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Agencies.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(Agency entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(AgencyId id, CancellationToken cancellationToken = default) =>
        Agencies.AnyAsync(agency => agency.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Agency>> ListAsync(CancellationToken cancellationToken = default) =>
        await Agencies.ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Der Abfragefilter beschränkt bereits auf den Mandanten und auf nicht gelöschte Zeilen.</summary>
    public Task<int> CountAgencyEmployeesAsync(AgencyId id, CancellationToken cancellationToken = default) =>
        context.Set<AgencyEmployee>().CountAsync(entry => entry.AgencyId == id, cancellationToken);

    /// <summary>Der Abfragefilter beschränkt bereits auf den Mandanten und auf nicht gelöschte Zeilen.</summary>
    public Task<int> CountAgencyVehiclesAsync(AgencyId id, CancellationToken cancellationToken = default) =>
        context.Set<AgencyVehicle>().CountAsync(entry => entry.AgencyId == id, cancellationToken);
}
