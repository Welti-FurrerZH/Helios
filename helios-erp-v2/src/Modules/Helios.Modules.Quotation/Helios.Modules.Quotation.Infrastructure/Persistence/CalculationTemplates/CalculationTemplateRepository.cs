using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.CalculationTemplates;

/// <summary>
/// Datenzugriff auf Kalkulationsschemas. Mandanten- und Löschfilter sowie das Mitladen der nicht
/// gelöschten Zeilen sind im Modell hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class CalculationTemplateRepository(
    QuotationDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ICalculationTemplateRepository
{
    private DbSet<CalculationTemplate> Templates => context.Set<CalculationTemplate>();

    /// <summary>Das Schema wird von EF Core verfolgt; geänderte Felder und neue Zeilen erkennt es beim Speichern selbst.</summary>
    public Task<CalculationTemplate?> GetByIdAsync(CalculationTemplateId id, CancellationToken cancellationToken = default) =>
        Templates.FirstOrDefaultAsync(template => template.Id == id, cancellationToken);

    public async Task AddAsync(CalculationTemplate entity, CancellationToken cancellationToken = default) =>
        await Templates.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(CalculationTemplate entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Templates.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt mit ihren Unterzeilen als Historie erhalten.</summary>
    public void Remove(CalculationTemplate entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(CalculationTemplateId id, CancellationToken cancellationToken = default) =>
        Templates.AnyAsync(template => template.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CalculationTemplate>> ListAsync(CancellationToken cancellationToken = default) =>
        await Templates
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
