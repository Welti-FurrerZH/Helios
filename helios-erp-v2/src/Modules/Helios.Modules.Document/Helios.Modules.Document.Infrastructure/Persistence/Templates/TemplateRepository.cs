using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Document.Infrastructure.Persistence.Templates;

/// <summary>
/// Datenzugriff auf Druckvorlagen. Mandanten- und Löschfilter sind im Modell hinterlegt und
/// gelten für jede Abfrage.
/// </summary>
internal sealed class TemplateRepository(
    DocumentDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ITemplateRepository
{
    private DbSet<Template> Templates => context.Set<Template>();

    public Task<Template?> GetByIdAsync(TemplateId id, CancellationToken cancellationToken = default) =>
        Templates.FirstOrDefaultAsync(template => template.Id == id, cancellationToken);

    public async Task AddAsync(Template entity, CancellationToken cancellationToken = default) =>
        await Templates.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Vorlagen werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(Template entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Templates.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: Die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(Template entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(TemplateId id, CancellationToken cancellationToken = default) =>
        Templates.AnyAsync(template => template.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Template>> ListAsync(CancellationToken cancellationToken = default) =>
        await Templates.ToListAsync(cancellationToken).ConfigureAwait(false);
}
