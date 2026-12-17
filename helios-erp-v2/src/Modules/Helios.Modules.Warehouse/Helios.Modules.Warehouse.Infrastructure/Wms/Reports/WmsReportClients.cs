using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports;

/// <summary>
/// Lagerkunden der Filterzeile «Lager-Auswertungen» (Paket OL): nur lesend, ohne Verfolgung, über den Mandanten und ohne
/// gelöschte (Abfragefilter des Kontexts), nach Nummer, begrenzt.
/// </summary>
internal sealed class WmsReportClients(WarehouseDbContext context) : IWmsReportClients
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportClientOptionDto>> ListAsync(IReadOnlySet<Guid>? visible, int limit, CancellationToken cancellationToken)
    {
        var rows = await Query(context, visible, limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new WmsReportClientOptionDto(row.Id.Value, row.Number, row.Abbreviation, row.Name, row.IsActive)).ToList();
    }

    /// <summary>Die Abfrage (eigene Methode für die Tests der Übersetzung).</summary>
    internal static IQueryable<Row> Query(WarehouseDbContext context, IReadOnlySet<Guid>? visible, int limit)
    {
        var query = context.Set<WmsClient>().AsNoTracking();
        if (visible is not null)
        {
            var ids = visible.Where(id => id != Guid.Empty).Select(WmsClientId.From).ToArray();
            query = query.Where(client => ids.Contains(client.Id));
        }

        return query
            .OrderBy(client => client.Number)
            .Take(Math.Max(1, limit))
            .Select(client => new Row(client.Id, client.Number, client.Abbreviation, client.Name, client.IsActive));
    }

    /// <summary>Gelesene Zeile.</summary>
    internal sealed record Row(WmsClientId Id, int Number, string Abbreviation, string Name, bool IsActive);
}
