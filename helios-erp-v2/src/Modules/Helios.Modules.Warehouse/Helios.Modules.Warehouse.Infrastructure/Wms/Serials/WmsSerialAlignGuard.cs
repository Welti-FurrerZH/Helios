using System.Buffers.Binary;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Serials;

/// <summary>
/// Umsetzung von <see cref="IWmsSerialAlignGuard"/> (Nachprüfung WN, offen 3): eine Transaktion auf dem Kontext des
/// Lagers, darin <c>pg_advisory_xact_lock</c> mit einem festen Namensraum und einem Wert aus dem Mandanten. Die Sperre
/// braucht keine Tabelle und endet mit der Transaktion; eine zweite Angleichung desselben Mandanten wartet so lange und
/// liest danach den gespeicherten Stand (READ COMMITTED: jede Anweisung sieht, was vor ihr abgeschlossen wurde).
/// </summary>
/// <remarks>
/// Muster wie <c>InvoiceFinalizeTransaction</c> und <c>InvoiceSaveGuard</c> des Moduls Rechnung. Läuft bereits eine
/// Transaktion, arbeitet die Klammer in ihr mit und überlässt Abschluss und Rücknahme dem, der sie geöffnet hat; die
/// Sperre gilt dann bis zu deren Ende. Die Etikettennummern (<c>warehouse_counters</c>) werden in derselben Transaktion
/// vergeben und bei einem Fehler mit zurückgenommen.
/// </remarks>
internal sealed class WmsSerialAlignGuard(WarehouseDbContext context) : IWmsSerialAlignGuard
{
    /// <summary>Erster Schlüssel der Sperre: Namensraum «Angleichung an den Bestand» (ASCII «WAL1»).</summary>
    public const int LockNamespace = 0x5741_4C31;

    /// <inheritdoc />
    public async Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant gibt es keine Sperre der Angleichung an den Bestand.");
        }

        var own = context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;
        try
        {
            await context.Database.ExecuteSqlAsync(LockSql(tenantId), cancellationToken).ConfigureAwait(false);
            var result = await work(cancellationToken).ConfigureAwait(false);
            if (result.IsFailed)
            {
                await RollbackAsync(own).ConfigureAwait(false);
                return result;
            }

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (own is not null)
            {
                await own.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return result;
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

    /// <summary>Die Anweisung der Sperre (zwei Parameter vom Typ <c>integer</c>).</summary>
    internal static FormattableString LockSql(Guid tenantId) =>
        $"SELECT pg_advisory_xact_lock({LockNamespace}, {Key(tenantId)})";

    /// <summary>Fester Wert aus der Id des Mandanten (die vier Teile zu je 32 Bit verknüpft); gleich in jedem Prozess.</summary>
    internal static int Key(Guid id)
    {
        ReadOnlySpan<byte> bytes = id.ToByteArray();
        return BinaryPrimitives.ReadInt32LittleEndian(bytes)
            ^ BinaryPrimitives.ReadInt32LittleEndian(bytes[4..])
            ^ BinaryPrimitives.ReadInt32LittleEndian(bytes[8..])
            ^ BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
    }

    /// <summary>Nimmt die eigene Transaktion zurück und verwirft die nicht gespeicherten Änderungen des Kontexts.</summary>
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
            // Die Transaktion ist schon abgeschlossen oder die Verbindung geschlossen: nichts mehr zurückzunehmen.
        }
    }
}
