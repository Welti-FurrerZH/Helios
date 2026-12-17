using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports;

/// <summary>
/// Frist der SQL-Befehle über den <see cref="WarehouseDbContext"/> der Anfrage (Abgleich N K8):
/// <see cref="DatabaseFacade.SetCommandTimeout(int?)"/> gilt für alle Befehle dieses Kontexts, also für Lesespeicher,
/// Historie und Lagerplätze der Listen, bis die Rückgabe freigegeben wird. Der Kontext lebt je Anfrage; andere Anfragen
/// behalten ihre Frist.
/// </summary>
internal sealed class WmsReportCommandTimeout(WarehouseDbContext context) : IWmsReportCommandTimeout
{
    /// <inheritdoc />
    public IDisposable Extend(TimeSpan timeout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        var database = context.Database;
        var previous = database.GetCommandTimeout();
        var seconds = (int)Math.Min(int.MaxValue, Math.Ceiling(timeout.TotalSeconds));

        // Ohne Eintrag im Kontext gilt die Frist der Verbindung («Command Timeout», Vorgabe 30 s; 0 = ohne Frist).
        var effective = previous ?? (database.GetDbConnection() as NpgsqlConnection)?.CommandTimeout;
        if (effective is { } current && (current == 0 || current >= seconds))
        {
            return Unchanged.Instance;
        }

        database.SetCommandTimeout(seconds);
        return new Restore(database, previous);
    }

    /// <summary>Setzt die bisherige Frist zurück (einmal).</summary>
    private sealed class Restore(DatabaseFacade database, int? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            database.SetCommandTimeout(previous);
        }
    }

    /// <summary>Die Frist war schon lang genug.</summary>
    private sealed class Unchanged : IDisposable
    {
        public static readonly Unchanged Instance = new();

        public void Dispose()
        {
        }
    }
}
