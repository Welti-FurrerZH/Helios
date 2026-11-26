using Helios.Modules.Quotation.Application.CalculationTemplates;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Tests.CalculationTemplates;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen.</summary>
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

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Kalkulationsschema».</summary>
    public static FakeCurrentUser Editor() =>
        new(CalculationTemplatePermissions.View, CalculationTemplatePermissions.Edit, CalculationTemplatePermissions.Delete);

    /// <summary>Benutzer, der lesen und ändern, aber nicht löschen darf.</summary>
    public static FakeCurrentUser EditorWithoutDelete() =>
        new(CalculationTemplatePermissions.View, CalculationTemplatePermissions.Edit);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static FakeCurrentUser Reader() => new(CalculationTemplatePermissions.View);

    /// <summary>Angemeldeter Benutzer ohne ein Recht auf die Maske «Kalkulationsschema».</summary>
    public static FakeCurrentUser SignedInOnly() => new();

    /// <summary>Kein angemeldeter Benutzer.</summary>
    public static FakeCurrentUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Uhr mit festem Zeitpunkt.</summary>
internal sealed class FixedClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; } = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>
/// Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun. Löschen entfernt das
/// Schema aus der sichtbaren Liste, wie es der Löschfilter des echten Speichers tut.
/// </summary>
internal sealed class InMemoryCalculationTemplateRepository : ICalculationTemplateRepository
{
    private readonly List<CalculationTemplate> _items = [];

    public IReadOnlyList<CalculationTemplate> All => _items;

    public List<CalculationTemplate> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<CalculationTemplate?> GetByIdAsync(CalculationTemplateId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(template => template.Id == id));

    public Task AddAsync(CalculationTemplate entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(CalculationTemplate entity) => Updates++;

    public void Remove(CalculationTemplate entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(CalculationTemplateId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(template => template.Id == id));

    public Task<IReadOnlyList<CalculationTemplate>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CalculationTemplate>>(_items.ToList());
}

/// <summary>Kurzformen für Zeilen in den Tests.</summary>
internal static class Lines
{
    public static CalculationTemplateLineData Data(
        int sortOrder,
        string? description,
        bool isIncluded = true,
        decimal price = 0m,
        decimal salesPrice = 0m,
        string? calcCode = null,
        bool isServiceItem = false,
        bool isSalesItem = false) =>
        new(sortOrder, description, isServiceItem, isSalesItem, isIncluded, price, salesPrice, calcCode);

    public static CalculationTemplateLineInput Input(
        Guid? id,
        int sortOrder,
        string? description,
        bool isIncluded = true,
        decimal price = 0m,
        decimal salesPrice = 0m,
        string? calcCode = null) =>
        new(id, sortOrder, description, false, false, isIncluded, price, salesPrice, calcCode);
}
