using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>
/// Klammer des Abschliessens (Entwurf 5.5 Schritt 2): eine Datenbank-Transaktion auf dem Kontext der
/// Rechnung. In ihr vergibt <see cref="InvoiceNumberAllocator"/> die Nummer und wird der
/// Statuswechsel gespeichert; scheitert etwas, wird alles zurückgenommen – auch der Zähler (R-60, F-18).
/// </summary>
/// <remarks>
/// Läuft bereits eine Transaktion auf dem Kontext, arbeitet die Klammer in dieser mit und überlässt
/// Abschluss und Rücknahme dem, der sie geöffnet hat.
/// </remarks>
internal sealed class InvoiceFinalizeTransaction(InvoiceDbContext context) : IInvoiceFinalizeTransaction
{
    public async Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(work);

        var outer = context.Database.CurrentTransaction;
        IDbContextTransaction? own = outer is null
            ? await context.Database.BeginTransactionAsync(ct).ConfigureAwait(false)
            : null;

        try
        {
            var result = await work(ct).ConfigureAwait(false);
            if (result.IsFailed)
            {
                await RollbackAsync(own).ConfigureAwait(false);
                return result;
            }

            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            if (own is not null)
            {
                await own.CommitAsync(ct).ConfigureAwait(false);
            }

            return result;
        }
        catch (ConcurrencyConflictException)
        {
            await RollbackAsync(own).ConfigureAwait(false);
            return Result.Fail<T>(InvoiceErrors.VersionConflict());
        }
        catch (DomainException exception)
        {
            await RollbackAsync(own).ConfigureAwait(false);
            return Result.Fail<T>(InvoiceErrors.FromException(exception));
        }
        catch (DbUpdateException)
        {
            await RollbackAsync(own).ConfigureAwait(false);
            return Result.Fail<T>(new Helios.Shared.Application.Errors.Error(ErrorCodes.Technical.Unexpected, "Die Rechnung konnte nicht abgeschlossen werden: Die Änderungen wurden nicht gespeichert."));
        }
        catch
        {
            await RollbackAsync(own).ConfigureAwait(false);
            throw;
        }
        finally
        {
            if (own is not null)
            {
                await own.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Nimmt die eigene Transaktion zurück und verwirft die noch nicht gespeicherten Änderungen des Kontexts.</summary>
    private async Task RollbackAsync(IDbContextTransaction? own)
    {
        context.ChangeTracker.Clear();
        if (own is null)
        {
            return;
        }

        try
        {
            // Ohne Abbruchsignal: Die Rücknahme soll auch nach einem Abbruch der Anfrage geschehen.
            await own.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // Die Verbindung ist bereits geschlossen: Die Datenbank hat die Transaktion verworfen.
        }
    }
}
