using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Document.Infrastructure.Persistence.PrintLayouts;

/// <summary>
/// Datenzugriff auf Drucklayouts. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten
/// für jede Abfrage.
/// </summary>
internal sealed class PrintLayoutRepository(
    DocumentDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IPrintLayoutRepository
{
    private DbSet<PrintLayout> Layouts => context.Set<PrintLayout>();

    public Task<PrintLayout?> GetByIdAsync(PrintLayoutId id, CancellationToken cancellationToken = default) =>
        Layouts.FirstOrDefaultAsync(layout => layout.Id == id, cancellationToken);

    public async Task AddAsync(PrintLayout entity, CancellationToken cancellationToken = default) =>
        await Layouts.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Layouts werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(PrintLayout entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Layouts.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: Die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(PrintLayout entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(PrintLayoutId id, CancellationToken cancellationToken = default) =>
        Layouts.AnyAsync(layout => layout.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PrintLayout>> ListAsync(CancellationToken cancellationToken = default) =>
        await Layouts.ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Höchstens eine Zeile (eindeutiger Index); bei mehreren gälte die älteste.</summary>
    public Task<PrintLayout?> FindDefaultAsync(Guid? departmentId, CancellationToken cancellationToken = default) =>
        departmentId is { } department
            ? Layouts
                .Where(layout => layout.IsDefault && layout.DepartmentId == department)
                .OrderBy(layout => layout.CreatedAt)
                .ThenBy(layout => layout.Id)
                .FirstOrDefaultAsync(cancellationToken)
            : Layouts
                .Where(layout => layout.IsDefault && layout.DepartmentId == null)
                .OrderBy(layout => layout.CreatedAt)
                .ThenBy(layout => layout.Id)
                .FirstOrDefaultAsync(cancellationToken);
}
