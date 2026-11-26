using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Employee.Infrastructure.Persistence.AgencyEmployees;

/// <summary>
/// Datenzugriff auf Agenturmitarbeiter. Mandanten- und Löschfilter sind im Modell hinterlegt und
/// gelten für jede Abfrage. Die Mitarbeiter-Nummer vergibt <c>AgencyResourceNumberAllocator</c>.
/// </summary>
internal sealed class AgencyEmployeeRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IAgencyEmployeeRepository
{
    private DbSet<AgencyEmployee> Employees => context.Set<AgencyEmployee>();

    public Task<AgencyEmployee?> GetByIdAsync(AgencyEmployeeId id, CancellationToken cancellationToken = default) =>
        Employees.FirstOrDefaultAsync(employee => employee.Id == id, cancellationToken);

    public async Task AddAsync(AgencyEmployee entity, CancellationToken cancellationToken = default) =>
        await Employees.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Agenturmitarbeiter werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(AgencyEmployee entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Employees.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten, ihre Zeiträume ebenso.</summary>
    public void Remove(AgencyEmployee entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(AgencyEmployeeId id, CancellationToken cancellationToken = default) =>
        Employees.AnyAsync(employee => employee.Id == id, cancellationToken);

    /// <summary>Für Listen: ohne Verfolgung, damit niemand einen Mitarbeiter aus einer Liste speichert.</summary>
    public async Task<IReadOnlyList<AgencyEmployee>> ListAsync(CancellationToken cancellationToken = default) =>
        await Employees
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    /// Die Filter des Modells gelten auch für die Zeiträume in der Unterabfrage: Gelöschte
    /// Zeiträume und solche anderer Mandanten zählen nicht.
    /// </summary>
    public async Task<IReadOnlyList<AgencyEmployee>> ListAvailableOnAsync(DateOnly day, CancellationToken cancellationToken = default)
    {
        var periods = context.Set<AgencyEmployeePeriod>();

        return await Employees
            .AsNoTracking()
            .Where(employee => periods.Any(period =>
                period.AgencyEmployeeId == employee.Id && period.DateFrom <= day && period.DateTo >= day))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<int> CountForAgencyAsync(AgencyId agencyId, CancellationToken cancellationToken = default) =>
        Employees.CountAsync(employee => employee.AgencyId == agencyId, cancellationToken);
}

/// <summary>
/// Datenzugriff auf die Zeiträume der Agenturmitarbeiter. Mandanten- und Löschfilter sind im Modell
/// hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class AgencyEmployeePeriodRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IAgencyEmployeePeriodRepository
{
    private DbSet<AgencyEmployeePeriod> Periods => context.Set<AgencyEmployeePeriod>();

    public Task<AgencyEmployeePeriod?> GetByIdAsync(AgencyEmployeePeriodId id, CancellationToken cancellationToken = default) =>
        Periods.FirstOrDefaultAsync(period => period.Id == id, cancellationToken);

    public async Task AddAsync(AgencyEmployeePeriod entity, CancellationToken cancellationToken = default) =>
        await Periods.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Geladene Zeiträume werden von EF Core verfolgt; nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(AgencyEmployeePeriod entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Periods.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(AgencyEmployeePeriod entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(AgencyEmployeePeriodId id, CancellationToken cancellationToken = default) =>
        Periods.AnyAsync(period => period.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AgencyEmployeePeriod>> ListForEmployeeAsync(
        AgencyEmployeeId agencyEmployeeId,
        CancellationToken cancellationToken = default) =>
        await Periods
            .Where(period => period.AgencyEmployeeId == agencyEmployeeId)
            .OrderByDescending(period => period.DateFrom)
            .ThenByDescending(period => period.DateTo)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<AgencyEmployeePeriod>> ListOverlappingAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        await Periods
            .Where(period => period.DateFrom <= to && period.DateTo >= from)
            .OrderBy(period => period.DateFrom)
            .ThenBy(period => period.DateTo)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
