using Helios.Modules.Finance.Domain.Vat;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Finance.Infrastructure.Persistence.Vat;

/// <summary>
/// Datenzugriff auf MwSt.-Codes. Mandanten- und Löschfilter sowie das Mitladen der
/// Sätze sind im Modell hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class VatCodeRepository(
    FinanceDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IVatCodeRepository
{
    private DbSet<VatCode> Codes => context.Set<VatCode>();

    public Task<VatCode?> GetByIdAsync(VatCodeId id, CancellationToken cancellationToken = default) =>
        Codes.FirstOrDefaultAsync(code => code.Id == id, cancellationToken);

    public async Task AddAsync(VatCode entity, CancellationToken cancellationToken = default) =>
        await Codes.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Codes werden von EF Core verfolgt; geänderte Felder und neue Sätze
    /// erkennt es selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(VatCode entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Codes.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(VatCode entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(VatCodeId id, CancellationToken cancellationToken = default) =>
        Codes.AnyAsync(code => code.Id == id, cancellationToken);

    public async Task<IReadOnlyList<VatCode>> ListAsync(CancellationToken cancellationToken = default) =>
        await Codes.ToListAsync(cancellationToken).ConfigureAwait(false);
}
