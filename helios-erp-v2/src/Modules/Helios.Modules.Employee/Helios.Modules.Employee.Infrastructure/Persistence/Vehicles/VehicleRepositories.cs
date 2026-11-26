using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Employee.Infrastructure.Persistence.Vehicles;

/// <summary>
/// Datenzugriff auf Fahrzeuge. Mandanten- und Löschfilter sowie das Mitladen der Führerscheine
/// sind im Modell hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class VehicleRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IVehicleRepository
{
    private DbSet<Vehicle> Vehicles => context.Set<Vehicle>();

    public Task<Vehicle?> GetByIdAsync(VehicleId id, CancellationToken cancellationToken = default) =>
        Vehicles.FirstOrDefaultAsync(vehicle => vehicle.Id == id, cancellationToken);

    public async Task AddAsync(Vehicle entity, CancellationToken cancellationToken = default) =>
        await Vehicles.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Fahrzeuge werden von EF Core verfolgt; geänderte Felder sowie neue und entfernte
    /// Führerscheine erkennt es selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(Vehicle entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Vehicles.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(Vehicle entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(VehicleId id, CancellationToken cancellationToken = default) =>
        Vehicles.AnyAsync(vehicle => vehicle.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Vehicle>> ListAsync(CancellationToken cancellationToken = default) =>
        await Vehicles.ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// Datenzugriff auf Ausfälle von Fahrzeugen. Mandanten- und Löschfilter sind im Modell hinterlegt
/// und gelten für jede Abfrage.
/// </summary>
internal sealed class VehicleLeaveRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IVehicleLeaveRepository
{
    private DbSet<VehicleLeave> Leaves => context.Set<VehicleLeave>();

    public Task<VehicleLeave?> GetByIdAsync(VehicleLeaveId id, CancellationToken cancellationToken = default) =>
        Leaves.FirstOrDefaultAsync(leave => leave.Id == id, cancellationToken);

    public async Task AddAsync(VehicleLeave entity, CancellationToken cancellationToken = default) =>
        await Leaves.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Geladene Ausfälle werden von EF Core verfolgt; nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(VehicleLeave entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Leaves.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(VehicleLeave entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(VehicleLeaveId id, CancellationToken cancellationToken = default) =>
        Leaves.AnyAsync(leave => leave.Id == id, cancellationToken);

    public async Task<IReadOnlyList<VehicleLeave>> ListForVehicleAsync(
        VehicleId vehicleId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        await Leaves
            .Where(leave => leave.VehicleId == vehicleId && leave.Date >= from && leave.Date <= to)
            .OrderBy(leave => leave.Date)
            .ThenBy(leave => leave.TimeFrom)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<VehicleLeave>> ListInRangeAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        await Leaves
            .Where(leave => leave.Date >= from && leave.Date <= to)
            .OrderBy(leave => leave.Date)
            .ThenBy(leave => leave.TimeFrom)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
