using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Document.Infrastructure.Persistence.TextBlocks;

/// <summary>
/// Datenzugriff auf die Gruppen der Textblöcke. Mandanten- und Löschfilter der Gruppen sowie
/// das Mitladen der Textblöcke sind im Modell hinterlegt und gelten für jede Abfrage. Die
/// Textblöcke tragen keinen Löschfilter: Eine Gruppe wird mit allen ihren Textblöcken geladen,
/// auch den gelöschten.
/// </summary>
internal sealed class TextBlockGroupRepository(
    DocumentDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ITextBlockGroupRepository
{
    private DbSet<TextBlockGroup> Groups => context.Set<TextBlockGroup>();

    public Task<TextBlockGroup?> GetByIdAsync(TextBlockGroupId id, CancellationToken cancellationToken = default) =>
        Groups.FirstOrDefaultAsync(group => group.Id == id, cancellationToken);

    public async Task AddAsync(TextBlockGroup entity, CancellationToken cancellationToken = default) =>
        await Groups.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Gruppen werden von EF Core verfolgt; geänderte Felder und neue Textblöcke erkennt
    /// es selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(TextBlockGroup entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Groups.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: Die Zeile bleibt mit ihren Textblöcken als Historie erhalten.</summary>
    public void Remove(TextBlockGroup entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(TextBlockGroupId id, CancellationToken cancellationToken = default) =>
        Groups.AnyAsync(group => group.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TextBlockGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        await Groups.ToListAsync(cancellationToken).ConfigureAwait(false);
}
