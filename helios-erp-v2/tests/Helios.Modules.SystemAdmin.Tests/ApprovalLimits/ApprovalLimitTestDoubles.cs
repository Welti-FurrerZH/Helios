using Helios.Modules.SystemAdmin.Application.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.ApprovalLimits;

/// <summary>
/// Datenzugriff der Maske «Benutzerautorisierung» im Speicher. Verhält sich wie der echte:
/// Grenzen gehören zu einer Firma und sind nur für die eigene Firma sichtbar, logisch
/// gelöschte Zeilen gelten als nicht vorhanden, Benutzer werden auch gelöscht noch gefunden,
/// Bereiche nur, solange sie nicht gelöscht sind.
/// </summary>
internal sealed class InMemoryApprovalLimitRepository(TenantId company) : IApprovalLimitRepository
{
    public static readonly DateTimeOffset RemovedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    public const string RemovedBy = "test";

    /// <summary>Benutzer mit ihrem Stand in der eigenen Firma.</summary>
    public List<ApprovalLimitUserRow> Users { get; } = [];

    /// <summary>Bereiche der eigenen Firma, auch gelöschte.</summary>
    public List<ApprovalLimitDepartmentRow> Departments { get; } = [];

    public List<ApprovalLimit> Limits { get; } = [];

    /// <summary>Über <see cref="Update"/> zum Speichern vorgemerkte Grenzen.</summary>
    public List<ApprovalLimit> Updated { get; } = [];

    /// <summary>Über <see cref="Remove"/> gelöschte Grenzen.</summary>
    public List<ApprovalLimit> Removed { get; } = [];

    /// <summary>Grenzen der eigenen Firma, die nicht gelöscht sind.</summary>
    public IEnumerable<ApprovalLimit> Active =>
        Limits.Where(limit => !limit.IsDeleted && limit.TenantId == company.Value);

    public Task<IReadOnlyList<ApprovalLimitRow>> ListAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<ApprovalLimitRow> rows = [.. Active.Select(ToRow)];
        return Task.FromResult(rows);
    }

    public Task<ApprovalLimitRow?> FindRowAsync(ApprovalLimitId id, CancellationToken cancellationToken)
    {
        var limit = Active.FirstOrDefault(entry => entry.Id == id);
        return Task.FromResult(limit is null ? null : ToRow(limit));
    }

    public Task<ApprovalLimit?> GetByIdAsync(ApprovalLimitId id, CancellationToken cancellationToken) =>
        Task.FromResult(Active.FirstOrDefault(limit => limit.Id == id));

    public Task<IReadOnlyList<ApprovalLimitUserRow>> ListUsersAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<ApprovalLimitUserRow> rows = [.. Users.Where(user => user.IsMember && !user.IsDeleted)];
        return Task.FromResult(rows);
    }

    public Task<ApprovalLimitUserRow?> FindUserAsync(UserId userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.FirstOrDefault(user => user.Id == userId));

    public Task<bool> DepartmentExistsAsync(DepartmentId departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Departments.Any(department => department.Id == departmentId && !department.IsDeleted));

    public Task<bool> ExistsAsync(ApprovalModule module, UserId userId, DepartmentId? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Matching(module, userId, departmentId).Any());

    public Task<decimal?> FindAmountAsync(ApprovalModule module, UserId userId, DepartmentId? departmentId, CancellationToken cancellationToken)
    {
        var limit = Matching(module, userId, departmentId).FirstOrDefault();
        return Task.FromResult(limit?.Amount);
    }

    public Task AddAsync(ApprovalLimit limit, CancellationToken cancellationToken)
    {
        // Wie der Speicher-Interceptor: eine neue Zeile gehört zur Firma der Anfrage.
        if (limit.TenantId == Guid.Empty)
        {
            limit.SetTenant(company);
        }

        Limits.Add(limit);
        return Task.CompletedTask;
    }

    public void Update(ApprovalLimit limit) => Updated.Add(limit);

    public void Remove(ApprovalLimit limit)
    {
        limit.MarkDeleted(RemovedAt, RemovedBy);
        Removed.Add(limit);
    }

    /// <summary>Genau Modul, Benutzer und Bereich; «ohne Bereich» passt nur zu «ohne Bereich».</summary>
    private IEnumerable<ApprovalLimit> Matching(ApprovalModule module, UserId userId, DepartmentId? departmentId) =>
        Active.Where(limit => limit.Module == module && limit.UserId == userId && limit.DepartmentId == departmentId);

    private ApprovalLimitRow ToRow(ApprovalLimit limit) =>
        new(
            limit.Id,
            limit.Module,
            Users.Single(user => user.Id == limit.UserId),
            limit.DepartmentId is { } departmentId ? Departments.FirstOrDefault(department => department.Id == departmentId) : null,
            limit.Amount,
            limit.Description,
            limit.LegacyId,
            limit.Version);
}

/// <summary>Angemeldeter Benutzer mit vorgegebener Id, Firma und frei wählbaren Berechtigungen.</summary>
internal sealed class ApprovalLimitTestUser(TenantId? tenantId, UserId? id, params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => id;

    public string? UserName => id is null ? null : "a.admin";

    public TenantId? TenantId => tenantId;

    public bool IsAuthenticated => id is not null;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);
}
