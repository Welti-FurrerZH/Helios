using Helios.Modules.Document.Application.TextBlocks;
using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Tests.TextBlocks;

/// <summary>Angemeldeter oder anonymer Benutzer mit einer festen Liste von Rechten.</summary>
internal sealed class TextBlockUser : ICurrentUser
{
    public const string Name = "anna";

    private TextBlockUser(bool isAuthenticated, IReadOnlyCollection<string> permissions)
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

    public static TextBlockUser With(params string[] permissions) => new(true, permissions);

    /// <summary>Darf die Maske lesen, ändern und darin löschen.</summary>
    public static TextBlockUser Editor() =>
        With(TextBlockPermissions.View, TextBlockPermissions.Edit, TextBlockPermissions.Delete);

    public static TextBlockUser Anonymous() => new(false, []);
}

/// <summary>Uhr, die stehen bleibt.</summary>
internal sealed class TextBlockClock(DateTimeOffset utcNow) : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; } = utcNow;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public DateTimeOffset NowInSwitzerland => TimeZoneInfo.ConvertTime(UtcNow, SwissTimeZone);

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);
}

/// <summary>
/// Repository im Speicher. Gelöschte Gruppen bleiben wie in der Datenbank erhalten; eine Gruppe
/// wird immer mit allen ihren Textblöcken geliefert, auch den gelöschten.
/// </summary>
internal sealed class InMemoryTextBlockGroupRepository : ITextBlockGroupRepository
{
    private static readonly DateTimeOffset DeletedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly List<TextBlockGroup> _items = [];

    /// <summary>Alle Gruppen einschliesslich der gelöschten.</summary>
    public IReadOnlyList<TextBlockGroup> All => _items;

    public int Updates { get; private set; }

    /// <summary>Legt eine Gruppe unmittelbar ab.</summary>
    public TextBlockGroup Seed(int sortOrder, string name, Guid? departmentId = null, string? nameFr = null)
    {
        var group = TextBlockGroup.Create(
            TextBlockGroupId.New(),
            departmentId,
            sortOrder,
            new TextBlockTranslations(name, nameFr));
        _items.Add(group);
        return group;
    }

    public Task<TextBlockGroup?> GetByIdAsync(TextBlockGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(group => group.Id == id && !group.IsDeleted));

    public Task AddAsync(TextBlockGroup entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(TextBlockGroup entity) => Updates++;

    public void Remove(TextBlockGroup entity) => entity.MarkDeleted(DeletedAt, TextBlockUser.Name);

    public Task<bool> ExistsAsync(TextBlockGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(group => group.Id == id && !group.IsDeleted));

    public Task<IReadOnlyList<TextBlockGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TextBlockGroup>>(_items.Where(group => !group.IsDeleted).ToList());
}
