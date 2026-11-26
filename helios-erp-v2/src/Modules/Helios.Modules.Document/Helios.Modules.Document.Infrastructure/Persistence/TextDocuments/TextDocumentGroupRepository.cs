using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Document.Infrastructure.Persistence.TextDocuments;

/// <summary>
/// Datenzugriff auf die Gruppen der Dokumente. Mandanten- und Löschfilter der Gruppen sowie
/// das Mitladen der Dokumente sind im Modell hinterlegt und gelten für jede Abfrage. Die
/// Dokumente tragen keinen Löschfilter: Eine Gruppe wird mit allen ihren Dokumenten geladen,
/// auch den gelöschten.
/// </summary>
internal sealed class TextDocumentGroupRepository(
    DocumentDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ITextDocumentGroupRepository
{
    private DbSet<TextDocumentGroup> Groups => context.Set<TextDocumentGroup>();

    public Task<TextDocumentGroup?> GetByIdAsync(TextDocumentGroupId id, CancellationToken cancellationToken = default) =>
        Groups.FirstOrDefaultAsync(group => group.Id == id, cancellationToken);

    public async Task AddAsync(TextDocumentGroup entity, CancellationToken cancellationToken = default) =>
        await Groups.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Gruppen werden von EF Core verfolgt; geänderte Felder und neue Dokumente erkennt
    /// es selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(TextDocumentGroup entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Groups.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: Die Zeile bleibt mit ihren Dokumenten als Historie erhalten.</summary>
    public void Remove(TextDocumentGroup entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(TextDocumentGroupId id, CancellationToken cancellationToken = default) =>
        Groups.AnyAsync(group => group.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TextDocumentGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        await Groups.ToListAsync(cancellationToken).ConfigureAwait(false);
}
