using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.MailTexts;

/// <summary>
/// Datenzugriff auf Mailtexte. Mandanten- und Löschfilter der Mailtexte sowie das Mitladen der
/// Textblöcke sind im Modell hinterlegt und gelten für jede Abfrage. Textblöcke tragen keinen
/// Löschfilter: Ein Mailtext wird mit allen seinen Textblöcken geladen, auch den gelöschten.
/// </summary>
internal sealed class MailTextRepository(
    QuotationDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IMailTextRepository
{
    private DbSet<MailText> MailTexts => context.Set<MailText>();

    /// <summary>Der Mailtext wird von EF Core verfolgt; geänderte Felder und neue Textblöcke erkennt es beim Speichern selbst.</summary>
    public Task<MailText?> GetByIdAsync(MailTextId id, CancellationToken cancellationToken = default) =>
        MailTexts.FirstOrDefaultAsync(mailText => mailText.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(MailTextId id, CancellationToken cancellationToken = default) =>
        MailTexts.AnyAsync(mailText => mailText.Id == id, cancellationToken);

    public async Task AddAsync(MailText entity, CancellationToken cancellationToken = default) =>
        await MailTexts.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(MailText entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            MailTexts.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt mit ihren Textblöcken als Historie erhalten.</summary>
    public void Remove(MailText entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public async Task<IReadOnlyList<MailText>> ListAsync(CancellationToken cancellationToken = default) =>
        await MailTexts
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
