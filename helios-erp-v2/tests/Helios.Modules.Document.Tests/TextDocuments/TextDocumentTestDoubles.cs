using Helios.Modules.Document.Application.TextDocuments;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Tests.TextDocuments;

/// <summary>Angemeldeter oder anonymer Benutzer mit einer festen Liste von Rechten.</summary>
internal sealed class TextDocumentUser : ICurrentUser
{
    public const string Name = "anna";

    private TextDocumentUser(bool isAuthenticated, IReadOnlyCollection<string> permissions)
    {
        IsAuthenticated = isAuthenticated;
        Permissions = permissions;
    }

    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? Name : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; }

    public IReadOnlyCollection<string> Permissions { get; }

    public bool HasPermission(string permission) => Permissions.Contains(permission);

    public static TextDocumentUser With(params string[] permissions) => new(true, permissions);

    /// <summary>Darf die Maske lesen, ändern und darin löschen.</summary>
    public static TextDocumentUser Editor() =>
        With(TextDocumentPermissions.View, TextDocumentPermissions.Edit, TextDocumentPermissions.Delete);

    public static TextDocumentUser Anonymous() => new(false, []);
}

/// <summary>Uhr, die stehen bleibt.</summary>
internal sealed class TextDocumentClock(DateTimeOffset utcNow) : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; } = utcNow;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public DateTimeOffset NowInSwitzerland => TimeZoneInfo.ConvertTime(UtcNow, SwissTimeZone);

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);
}

/// <summary>
/// Repository im Speicher. Gelöschte Gruppen bleiben wie in der Datenbank erhalten; eine Gruppe
/// wird immer mit allen ihren Dokumenten geliefert, auch den gelöschten.
/// </summary>
internal sealed class InMemoryTextDocumentGroupRepository : ITextDocumentGroupRepository
{
    private static readonly DateTimeOffset DeletedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly List<TextDocumentGroup> _items = [];

    /// <summary>Alle Gruppen einschliesslich der gelöschten.</summary>
    public IReadOnlyList<TextDocumentGroup> All => _items;

    public int Updates { get; private set; }

    /// <summary>Legt eine Gruppe unmittelbar ab.</summary>
    public TextDocumentGroup Seed(int sortOrder, string name, Guid? departmentId = null)
    {
        var group = TextDocumentGroup.Create(TextDocumentGroupId.New(), departmentId, sortOrder, name);
        _items.Add(group);
        return group;
    }

    public Task<TextDocumentGroup?> GetByIdAsync(TextDocumentGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(group => group.Id == id && !group.IsDeleted));

    public Task AddAsync(TextDocumentGroup entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(TextDocumentGroup entity) => Updates++;

    public void Remove(TextDocumentGroup entity) => entity.MarkDeleted(DeletedAt, TextDocumentUser.Name);

    public Task<bool> ExistsAsync(TextDocumentGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(group => group.Id == id && !group.IsDeleted));

    public Task<IReadOnlyList<TextDocumentGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TextDocumentGroup>>(_items.Where(group => !group.IsDeleted).ToList());
}
