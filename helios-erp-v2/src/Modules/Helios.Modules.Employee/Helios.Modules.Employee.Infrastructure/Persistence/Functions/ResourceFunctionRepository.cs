using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Employee.Infrastructure.Persistence.Functions;

/// <summary>
/// Datenzugriff auf Ressourcen-Funktionen. Mandanten- und Löschfilter sind im Modell hinterlegt
/// und gelten für jede Abfrage.
/// </summary>
internal sealed class ResourceFunctionRepository(
    EmployeeDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IResourceFunctionRepository
{
    private DbSet<ResourceFunction> Functions => context.Set<ResourceFunction>();

    public Task<ResourceFunction?> GetByIdAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        Functions.FirstOrDefaultAsync(function => function.Id == id, cancellationToken);

    public async Task AddAsync(ResourceFunction entity, CancellationToken cancellationToken = default) =>
        await Functions.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Funktionen werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(ResourceFunction entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Functions.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(ResourceFunction entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        Functions.AnyAsync(function => function.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ResourceFunction>> ListAsync(CancellationToken cancellationToken = default) =>
        await Functions.ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Der Abfragefilter beschränkt bereits auf die Firma und auf nicht gelöschte Zeilen.</summary>
    public Task<int> CountVehiclesAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        context.Set<Vehicle>().CountAsync(entry => entry.FunctionId == id, cancellationToken);

    public Task<int> CountAgencyVehiclesAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        context.Set<AgencyVehicle>().CountAsync(entry => entry.FunctionId == id, cancellationToken);

    public Task<int> CountAgencyEmployeesAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        context.Set<AgencyEmployee>().CountAsync(entry => entry.FunctionId == id, cancellationToken);

    /// <summary>
    /// Gezählt werden die Mitarbeiter, nicht die Qualifikationen: Die Qualifikationen eines
    /// gelöschten Mitarbeiters bleiben als Historie bestehen und sperren nichts.
    /// </summary>
    public Task<int> CountStaffMembersAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        context.Set<StaffMember>().CountAsync(
            member => member.Qualifications.Any(qualification => qualification.FunctionId == id),
            cancellationToken);
}
