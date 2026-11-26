using Helios.Modules.Quotation.Application.MailTexts;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Tests.MailTexts;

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

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Mailtext».</summary>
    public static FakeCurrentUser Editor() =>
        new(MailTextPermissions.View, MailTextPermissions.Edit, MailTextPermissions.Delete);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static FakeCurrentUser Reader() => new(MailTextPermissions.View);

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
internal sealed class InMemoryMailTextRepository : IMailTextRepository
{
    private readonly List<MailText> _items = [];

    public IReadOnlyList<MailText> All => _items;

    public List<MailText> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<MailText?> GetByIdAsync(MailTextId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(mailText => mailText.Id == id));

    public Task<bool> ExistsAsync(MailTextId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(mailText => mailText.Id == id));

    public Task AddAsync(MailText entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(MailText entity) => Updates++;

    public void Remove(MailText entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<IReadOnlyList<MailText>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MailText>>(_items.ToList());
}

/// <summary>Kurzformen für Testdaten.</summary>
internal static class Sample
{
    public static readonly Guid Department = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid OtherDepartment = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static MailTextContent German(string title, string body = "") => new(LanguageCode.De, title, body);

    public static MailTextContent French(string title, string body = "") => new(LanguageCode.Fr, title, body);

    public static MailTextBlockData Block(int sortOrder, params MailTextContent[] texts) => new(null, sortOrder, texts);

    public static MailTextContentInput GermanInput(string? title, string? body = "") => new("de", title, body);

    public static MailTextBlockInput BlockInput(Guid? id, int sortOrder, params MailTextContentInput[] texts) => new(id, sortOrder, texts);
}
