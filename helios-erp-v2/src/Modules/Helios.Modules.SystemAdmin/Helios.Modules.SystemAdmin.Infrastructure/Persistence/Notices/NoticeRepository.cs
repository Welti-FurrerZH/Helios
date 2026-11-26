using Helios.Modules.SystemAdmin.Application.Notices;
using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Notices;

/// <summary>
/// Datenzugriff der internen Mitteilungen. Mandanten- und Löschfilter sind im Modell hinterlegt
/// und gelten für jede Abfrage: gefunden wird nur, was zur Firma der laufenden Anfrage gehört
/// und nicht gelöscht ist.
/// </summary>
internal sealed class NoticeRepository(
    SystemAdminDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : INoticeRepository
{
    private DbSet<Notice> Notices => context.Set<Notice>();

    public async Task<IReadOnlyList<Notice>> ListAsync(CancellationToken cancellationToken = default) =>
        await Notices
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Dieselbe Bedingung wie <see cref="Notice.IsVisibleOn"/>, hier als Abfrage.</summary>
    public async Task<IReadOnlyList<Notice>> ListVisibleOnAsync(DateOnly day, CancellationToken cancellationToken = default) =>
        await Notices
            .AsNoTracking()
            .Where(notice => notice.IsActive)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Die Mitteilung wird von EF Core verfolgt; geänderte Felder erkennt es beim Speichern selbst.</summary>
    public Task<Notice?> GetByIdAsync(NoticeId id, CancellationToken cancellationToken = default) =>
        Notices.FirstOrDefaultAsync(notice => notice.Id == id, cancellationToken);

    public async Task AddAsync(Notice notice, CancellationToken cancellationToken = default) =>
        await Notices.AddAsync(notice, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(Notice notice)
    {
        if (context.Entry(notice).State == EntityState.Detached)
        {
            Notices.Update(notice);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(Notice notice)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        notice.MarkDeleted(clock.UtcNow, actor);
    }
}
