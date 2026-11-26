using Helios.Modules.SystemAdmin.Application.Replacements;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Replacements;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Replacements;

/// <summary>
/// Datenzugriff der Maske «Benutzer Stellvertreter / Gruppenleiter» im Speicher. Verhält sich
/// wie der echte: Stellvertretungen und Firmenzuordnungen gehören zu einer Firma und sind nur
/// für die eigene Firma sichtbar, logisch gelöschte Zeilen gelten als nicht vorhanden,
/// Benutzer stehen über den Firmen und werden auch gelöscht noch gefunden.
/// </summary>
internal sealed class InMemoryReplacementRepository(TenantId company) : IReplacementRepository
{
    public static readonly DateTimeOffset RemovedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    public const string RemovedBy = "test";

    public List<User> Users { get; } = [];

    public List<Membership> Memberships { get; } = [];

    public List<UserReplacement> Replacements { get; } = [];

    /// <summary>Über <see cref="Remove"/> gelöschte Stellvertretungen.</summary>
    public List<UserReplacement> Removed { get; } = [];

    /// <summary>Stellvertretungen der eigenen Firma, die nicht gelöscht sind.</summary>
    public IEnumerable<UserReplacement> Active =>
        Replacements.Where(replacement => !replacement.IsDeleted && replacement.TenantId == company.Value);

    public Task<IReadOnlyList<ReplacementUserRow>> ListUsersAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<ReplacementUserRow> rows =
        [
            .. Users
                .Where(user => (!user.IsDeleted && IsMember(user.Id)) || Active.Any(replacement => replacement.UserId == user.Id))
                .Select(ToUserRow),
        ];
        return Task.FromResult(rows);
    }

    public Task<ReplacementUserRow?> FindUserAsync(UserId userId, CancellationToken cancellationToken)
    {
        var user = Users.FirstOrDefault(entry => entry.Id == userId);
        return Task.FromResult(user is null ? null : ToUserRow(user));
    }

    public Task<IReadOnlyList<ReplacementRow>> ListForUserAsync(UserId userId, CancellationToken cancellationToken)
    {
        IReadOnlyList<ReplacementRow> rows = [.. Active.Where(replacement => replacement.UserId == userId).Select(ToRow)];
        return Task.FromResult(rows);
    }

    public Task<ReplacementRow?> FindRowAsync(UserReplacementId id, CancellationToken cancellationToken)
    {
        var replacement = Active.FirstOrDefault(entry => entry.Id == id);
        return Task.FromResult(replacement is null ? null : ToRow(replacement));
    }

    public Task<UserReplacement?> GetByIdAsync(UserReplacementId id, CancellationToken cancellationToken) =>
        Task.FromResult(Active.FirstOrDefault(replacement => replacement.Id == id));

    public Task<bool> ExistsAsync(UserId userId, UserId representedUserId, CancellationToken cancellationToken) =>
        Task.FromResult(Active.Any(replacement =>
            replacement.UserId == userId && replacement.RepresentedUserId == representedUserId));

    public Task AddAsync(UserReplacement replacement, CancellationToken cancellationToken)
    {
        // Wie der Speicher-Interceptor: eine neue Zeile gehört zur Firma der Anfrage.
        if (replacement.TenantId == Guid.Empty)
        {
            replacement.SetTenant(company);
        }

        Replacements.Add(replacement);
        return Task.CompletedTask;
    }

    public void Remove(UserReplacement replacement)
    {
        replacement.MarkDeleted(RemovedAt, RemovedBy);
        Removed.Add(replacement);
    }

    public Task<IReadOnlyList<UserId>> ListRepresentedUserIdsAsync(UserId userId, CancellationToken cancellationToken)
    {
        IReadOnlyList<UserId> ids =
            [.. Active.Where(replacement => replacement.UserId == userId).Select(replacement => replacement.RepresentedUserId)];
        return Task.FromResult(ids);
    }

    public Task<IReadOnlyList<UserId>> ListRepresentingUserIdsAsync(UserId representedUserId, CancellationToken cancellationToken)
    {
        IReadOnlyList<UserId> ids =
            [.. Active.Where(replacement => replacement.RepresentedUserId == representedUserId).Select(replacement => replacement.UserId)];
        return Task.FromResult(ids);
    }

    private bool IsMember(UserId userId) =>
        Memberships.Any(membership =>
            !membership.IsDeleted && membership.TenantId == company.Value && membership.UserId == userId);

    private ReplacementUserRow ToUserRow(User user) =>
        new(
            user.Id,
            user.UserName,
            user.FirstName,
            user.LastName,
            user.IsLocked,
            user.IsDeleted,
            IsMember(user.Id),
            Active.Count(replacement => replacement.UserId == user.Id));

    /// <summary>Wie die Abfrage der Liste: der vertretene Benutzer wird auch gefunden, wenn er gelöscht ist.</summary>
    private ReplacementRow ToRow(UserReplacement replacement)
    {
        var user = Users.Single(entry => entry.Id == replacement.RepresentedUserId);
        return new ReplacementRow(
            replacement.Id,
            replacement.UserId,
            replacement.RepresentedUserId,
            user.UserName,
            user.FirstName,
            user.LastName,
            user.IsLocked,
            user.IsDeleted,
            IsMember(user.Id));
    }
}

/// <summary>Angemeldeter Benutzer mit vorgegebener Id, Firma und frei wählbaren Berechtigungen.</summary>
internal sealed class ReplacementTestUser(TenantId? tenantId, UserId? id, params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => id;

    public string? UserName => id is null ? null : "a.admin";

    public TenantId? TenantId => tenantId;

    public bool IsAuthenticated => id is not null;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);
}
