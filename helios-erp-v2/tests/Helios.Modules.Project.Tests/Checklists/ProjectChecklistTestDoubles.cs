using Helios.Modules.Project.Application.Checklists;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Tests.Checklists;

/// <summary>Angemeldeter Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class FakeCurrentUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public FakeCurrentUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Projektcheckliste».</summary>
    public static FakeCurrentUser Editor() =>
        new(ProjectChecklistPermissions.View, ProjectChecklistPermissions.Edit, ProjectChecklistPermissions.Delete);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static FakeCurrentUser Reader() => new(ProjectChecklistPermissions.View);

    /// <summary>Angemeldeter Benutzer ohne Recht auf die Maske.</summary>
    public static FakeCurrentUser WithoutPermissions() => new();

    /// <summary>Nicht angemeldet.</summary>
    public static FakeCurrentUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Uhr mit fester Zeit.</summary>
internal sealed class FakeClock : IDateTimeProvider
{
    public static readonly DateTimeOffset Now = new(2026, 11, 12, 9, 30, 0, TimeSpan.Zero);

    public DateTimeOffset UtcNow => Now;

    public DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => Now;
}

/// <summary>Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryProjectChecklistRepository : IProjectChecklistRepository
{
    private readonly List<ProjectChecklist> _items = [];

    /// <summary>Die nicht gelöschten Checklisten.</summary>
    public IReadOnlyList<ProjectChecklist> All => _items;

    /// <summary>Gelöschte Checklisten; sie bleiben wie in der Datenbank als Historie erhalten.</summary>
    public List<ProjectChecklist> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<ProjectChecklist?> GetByIdAsync(ProjectChecklistId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(checklist => checklist.Id == id));

    public Task<bool> ExistsAsync(ProjectChecklistId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(checklist => checklist.Id == id));

    public Task AddAsync(ProjectChecklist entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(ProjectChecklist entity) => Updates++;

    public void Remove(ProjectChecklist entity)
    {
        _items.Remove(entity);
        entity.MarkDeleted(FakeClock.Now, "anna");
        Removed.Add(entity);
    }

    public Task<IReadOnlyList<ProjectChecklist>> ListAsync(bool includeDeleted = false, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ProjectChecklist>>((includeDeleted ? _items.Concat(Removed) : _items).ToList());

    public Task<ProjectChecklist?> FindIncludingDeletedAsync(ProjectChecklistId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Concat(Removed).FirstOrDefault(checklist => checklist.Id == id));
}

/// <summary>Kurzformen für Testdaten.</summary>
internal static class Sample
{
    public static readonly Guid Department = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid OtherDepartment = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid Branch = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid OtherBranch = Guid.Parse("44444444-4444-4444-4444-444444444444");

    public static ProjectChecklistStepData Step(int sortOrder, string? name) => new(null, sortOrder, name);

    public static ProjectChecklistStepInput StepInput(Guid? id, int sortOrder, string? name) => new(id, sortOrder, name);
}
