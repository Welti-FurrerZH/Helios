using Helios.Modules.Employee.Domain.Employees;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Employee.Infrastructure.Persistence.Employees;

/// <summary>
/// Datenzugriff auf Mitarbeiter. Mandanten- und Löschfilter sowie das Mitladen von Führerscheinen,
/// Bewilligungen und Qualifikationen sind im Modell hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class StaffMemberRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IStaffMemberRepository
{
    private DbSet<StaffMember> Members => context.Set<StaffMember>();

    public Task<StaffMember?> GetByIdAsync(StaffMemberId id, CancellationToken cancellationToken = default) =>
        Members.FirstOrDefaultAsync(member => member.Id == id, cancellationToken);

    public async Task AddAsync(StaffMember entity, CancellationToken cancellationToken = default) =>
        await Members.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Mitarbeiter werden von EF Core verfolgt; geänderte Felder sowie neue und entfernte
    /// Zeilen der Unterlisten erkennt es selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(StaffMember entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Members.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(StaffMember entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(StaffMemberId id, CancellationToken cancellationToken = default) =>
        Members.AnyAsync(member => member.Id == id, cancellationToken);

    // Zwei Unterlisten je Mitarbeiter: getrennte Abfragen statt eines Verbunds, der die Zeilen vervielfacht.
    public async Task<IReadOnlyList<StaffMember>> ListAsync(CancellationToken cancellationToken = default) =>
        await Members.AsSplitQuery().ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// Datenzugriff auf Absenzen von Mitarbeitern. Mandanten- und Löschfilter sind im Modell hinterlegt
/// und gelten für jede Abfrage.
/// </summary>
internal sealed class StaffLeaveRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IStaffLeaveRepository
{
    private DbSet<StaffLeave> Leaves => context.Set<StaffLeave>();

    public Task<StaffLeave?> GetByIdAsync(StaffLeaveId id, CancellationToken cancellationToken = default) =>
        Leaves.FirstOrDefaultAsync(leave => leave.Id == id, cancellationToken);

    public async Task AddAsync(StaffLeave entity, CancellationToken cancellationToken = default) =>
        await Leaves.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Geladene Absenzen werden von EF Core verfolgt; nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(StaffLeave entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Leaves.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(StaffLeave entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(StaffLeaveId id, CancellationToken cancellationToken = default) =>
        Leaves.AnyAsync(leave => leave.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StaffLeave>> ListForStaffMemberAsync(
        StaffMemberId staffMemberId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        await Leaves
            .Where(leave => leave.StaffMemberId == staffMemberId && leave.Date >= from && leave.Date <= to)
            .OrderBy(leave => leave.Date)
            .ThenBy(leave => leave.TimeFrom)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<StaffLeave>> ListInRangeAsync(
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
