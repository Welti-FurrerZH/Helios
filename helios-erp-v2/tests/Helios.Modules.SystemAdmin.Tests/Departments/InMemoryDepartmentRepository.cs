using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Departments;

/// <summary>
/// Datenzugriff der Maske «Bereich» im Speicher. Verhält sich wie der echte Speicher: sichtbar
/// ist nur, was zur Firma der Anfrage gehört und nicht gelöscht ist (ausser gelöschte Bereiche
/// werden ausdrücklich verlangt); ein neuer Bereich erhält beim Hinzufügen die Firma der
/// Anfrage; Löschen markiert die Zeile nur. Sparten und Standorte werden immer alle geliefert.
/// </summary>
internal sealed class InMemoryDepartmentRepository(TenantId company, IDateTimeProvider clock) : IDepartmentRepository
{
    /// <summary>Name, den der Speicher beim Löschen einträgt (Anmeldename von <c>StubCurrentUser</c>).</summary>
    public const string Actor = "a.admin";

    /// <summary>Alle Zeilen der Tabelle, auch gelöschte und solche anderer Firmen.</summary>
    public List<Department> Rows { get; } = [];

    /// <summary>Anzahl der Aufrufe von <see cref="Update"/>.</summary>
    public int Updates { get; private set; }

    /// <summary>Legt einen Bereich unmittelbar in der Tabelle ab; ohne Angabe in der Firma der Anfrage.</summary>
    public Department Seed(int number, string abbreviation, string name, TenantId? inCompany = null, int? legacyId = null)
    {
        var department = Department.Create(DepartmentId.New(), new DepartmentSettings(number, abbreviation, name), null, legacyId);
        department.SetTenant(inCompany ?? company);
        Rows.Add(department);
        return department;
    }

    /// <summary>Anzahl Firmenbenutzer je Bereich, vom Test gesetzt.</summary>
    public Dictionary<DepartmentId, int> MemberCounts { get; } = [];

    public Task<int> CountMembershipsAsync(DepartmentId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(MemberCounts.GetValueOrDefault(id));

    public Task<IReadOnlyList<Department>> ListAsync(bool includeDeleted = false, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Department> result =
        [
            .. Rows.Where(department => department.TenantId == company.Value && (includeDeleted || !department.IsDeleted)),
        ];
        return Task.FromResult(result);
    }

    public Task<Department?> GetByIdAsync(DepartmentId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Rows.FirstOrDefault(department =>
            department.Id == id && department.TenantId == company.Value && !department.IsDeleted));

    public Task AddAsync(Department department, CancellationToken cancellationToken = default)
    {
        // Wie der Speicher-Interceptor: eine neue Zeile erhält die Firma der Anfrage.
        if (department.TenantId == Guid.Empty)
        {
            department.SetTenant(company);
        }

        Rows.Add(department);
        return Task.CompletedTask;
    }

    public void Update(Department department) => Updates++;

    public void Remove(Department department) => department.MarkDeleted(clock.UtcNow, Actor);
}
