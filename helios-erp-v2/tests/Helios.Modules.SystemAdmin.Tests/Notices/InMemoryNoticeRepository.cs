using Helios.Modules.SystemAdmin.Application.Notices;
using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Notices;

/// <summary>
/// Datenzugriff der internen Mitteilungen im Speicher. Verhält sich wie der echte Speicher:
/// sichtbar ist nur, was zur Firma der Anfrage gehört und nicht gelöscht ist; eine neue
/// Mitteilung erhält beim Hinzufügen die Firma der Anfrage; Löschen markiert die Zeile nur.
/// </summary>
internal sealed class InMemoryNoticeRepository(TenantId company, IDateTimeProvider clock) : INoticeRepository
{
    /// <summary>Name, den der Speicher beim Löschen einträgt (Anmeldename von <c>StubCurrentUser</c>).</summary>
    public const string Actor = "a.admin";

    /// <summary>Alle Zeilen der Tabelle, auch gelöschte und solche anderer Firmen.</summary>
    public List<Notice> Rows { get; } = [];

    /// <summary>Anzahl der Aufrufe von <see cref="Update"/>.</summary>
    public int Updates { get; private set; }

    /// <summary>Anzahl der Lesezugriffe, gleich welcher Methode.</summary>
    public int Reads { get; private set; }

    private IEnumerable<Notice> Visible =>
        Rows.Where(notice => !notice.IsDeleted && notice.TenantId == company.Value);

    /// <summary>Legt eine Mitteilung unmittelbar in der Tabelle ab; ohne Angabe in der Firma der Anfrage.</summary>
    public Notice Seed(
        string title,
        DateOnly issueDate,
        int sortOrder = 0,
        bool isActive = true,
        string? text = null,
        TenantId? inCompany = null)
    {
        var notice = Notice.Create(NoticeId.New(), issueDate, title, text, sortOrder, isActive);
        notice.SetTenant(inCompany ?? company);
        Rows.Add(notice);
        return notice;
    }

    public Task<IReadOnlyList<Notice>> ListAsync(CancellationToken cancellationToken = default)
    {
        Reads++;
        IReadOnlyList<Notice> result = [.. Visible];
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<Notice>> ListVisibleOnAsync(DateOnly day, CancellationToken cancellationToken = default)
    {
        Reads++;
        IReadOnlyList<Notice> result = [.. Visible.Where(notice => notice.IsVisibleOn(day))];
        return Task.FromResult(result);
    }

    public Task<Notice?> GetByIdAsync(NoticeId id, CancellationToken cancellationToken = default)
    {
        Reads++;
        return Task.FromResult(Visible.FirstOrDefault(notice => notice.Id == id));
    }

    public Task AddAsync(Notice notice, CancellationToken cancellationToken = default)
    {
        // Wie der Speicher-Interceptor: eine neue Zeile erhält die Firma der Anfrage.
        if (notice.TenantId == Guid.Empty)
        {
            notice.SetTenant(company);
        }

        Rows.Add(notice);
        return Task.CompletedTask;
    }

    public void Update(Notice notice) => Updates++;

    public void Remove(Notice notice) => notice.MarkDeleted(clock.UtcNow, Actor);
}

/// <summary>Niemand ist angemeldet.</summary>
internal sealed class AnonymousUser : ICurrentUser
{
    public UserId? Id => null;

    public string? UserName => null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated => false;

    public IReadOnlyCollection<string> Permissions => [];

    public bool HasPermission(string permission) => false;
}
