using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Employee.Infrastructure.Persistence.AgencyVehicles;

/// <summary>
/// Datenzugriff auf Agenturfahrzeuge. Mandanten- und Löschfilter sind im Modell hinterlegt und
/// gelten für jede Abfrage. Die Nummer vergibt <c>AgencyResourceNumberAllocator</c>.
/// </summary>
internal sealed class AgencyVehicleRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IAgencyVehicleRepository
{
    private DbSet<AgencyVehicle> Vehicles => context.Set<AgencyVehicle>();

    public Task<AgencyVehicle?> GetByIdAsync(AgencyVehicleId id, CancellationToken cancellationToken = default) =>
        Vehicles.FirstOrDefaultAsync(vehicle => vehicle.Id == id, cancellationToken);

    public async Task AddAsync(AgencyVehicle entity, CancellationToken cancellationToken = default) =>
        await Vehicles.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Agenturfahrzeuge werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(AgencyVehicle entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Vehicles.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(AgencyVehicle entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(AgencyVehicleId id, CancellationToken cancellationToken = default) =>
        Vehicles.AnyAsync(vehicle => vehicle.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AgencyVehicle>> ListAsync(CancellationToken cancellationToken = default) =>
        await Vehicles.ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// Datenzugriff auf die Zeiträume der Agenturfahrzeuge. Mandanten- und Löschfilter sind im Modell
/// hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class AgencyVehiclePeriodRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IAgencyVehiclePeriodRepository
{
    private DbSet<AgencyVehiclePeriod> Periods => context.Set<AgencyVehiclePeriod>();

    public Task<AgencyVehiclePeriod?> GetByIdAsync(AgencyVehiclePeriodId id, CancellationToken cancellationToken = default) =>
        Periods.FirstOrDefaultAsync(period => period.Id == id, cancellationToken);

    public async Task AddAsync(AgencyVehiclePeriod entity, CancellationToken cancellationToken = default) =>
        await Periods.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Geladene Zeiträume werden von EF Core verfolgt; nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(AgencyVehiclePeriod entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Periods.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(AgencyVehiclePeriod entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(AgencyVehiclePeriodId id, CancellationToken cancellationToken = default) =>
        Periods.AnyAsync(period => period.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AgencyVehiclePeriod>> ListForVehicleAsync(
        AgencyVehicleId agencyVehicleId,
        CancellationToken cancellationToken = default) =>
        await Periods
            .Where(period => period.AgencyVehicleId == agencyVehicleId)
            .OrderByDescending(period => period.DateFrom)
            .ThenByDescending(period => period.DateTo)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<AgencyVehiclePeriod>> ListOverlappingAsync(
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
