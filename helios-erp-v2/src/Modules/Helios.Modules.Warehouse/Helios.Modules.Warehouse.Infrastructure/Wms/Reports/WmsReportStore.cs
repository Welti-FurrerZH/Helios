using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Wms.Items;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports;

// Lesespeicher der Listen (Paket OL): nur lesen, ohne Verfolgung, jede Abfrage begrenzt (limit + 1 Zeilen, damit der
// Aufrufer «zu viele» erkennt) und über einen Index: serial_numbers (tenant_id, client_id, state), serial_number_journal
// (serial_number_id, created_at) über die Seriennummern des Lagerkunden, wms_bookings (tenant_id, booking_id),
// stock_movements (tenant_id, item_id, value_date), stock_balances (tenant_id, item_id), wms_order_lines (task_id,
// sequence) bzw. (tenant_id, item_id, processing_state), wms_items (tenant_id, client_id, …).

/// <summary>Kundenartikel einer Liste.</summary>
internal sealed record WmsReportItemRow(
    Guid Id,
    string Number,
    string Name,
    bool HasSerialNumbers,
    bool IsAccessories,
    bool IsDeleted,
    string Color,
    string Material,
    decimal Width,
    decimal Length,
    decimal Height);

/// <summary>Lagerkunde einer Liste.</summary>
internal sealed record WmsReportClientRow(Guid Id, int Number, string Name, Guid? DefaultDistanceId);

/// <summary>Zahl der Seriennummern je Kundenartikel und Fach.</summary>
internal sealed record WmsReportSerialGroupRow(Guid ItemId, Guid? LocationId, int Count);

/// <summary>Eine Seriennummer.</summary>
internal sealed record WmsReportSerialRow(Guid SerialId, string Number, Guid ItemId, SerialState State, Guid? LocationId);

/// <summary>Zahl der Journalzeilen je Kundenartikel, Bewegung, Zustand und Art der Buchung.</summary>
internal sealed record WmsReportJournalSum(Guid ItemId, SerialMove Move, SerialState State, WmsBookingKind? BookingKind, int Count);

/// <summary>
/// Menge der Lagerbewegungen je Kundenartikel, Art, Art der WMS-Buchung, Text der Umlagerung (0, 1 Ausgang, 2 Eingang)
/// und Herkunft «Inventur» (Korrektur, R-L44).
/// </summary>
internal sealed record WmsReportMovementSum(Guid ItemId, StockMovementKind Kind, WmsBookingKind? BookingKind, int RelocationText, decimal Quantity, bool IsInventory = false);

/// <summary>Zahl der Umlagerungsbuchungen einer Seriennummer.</summary>
internal sealed record WmsReportRelocationCount(Guid SerialId, int Count);

/// <summary>Journalzeile einer Seriennummer (L10).</summary>
internal sealed record WmsReportJournalRow(
    Guid SerialId,
    SerialMove Move,
    SerialState State,
    Guid? LocationId,
    Guid? OrderLineId,
    string Remarks,
    string CreatedByName,
    DateTimeOffset CreatedAt);

/// <summary>Seriennummer mit ihrer letzten Ein- oder Auslagerung (L13); <paramref name="HasMove"/> = es gibt eine.</summary>
internal sealed record WmsReportSerialStatusRow(Guid SerialId, string Number, Guid ItemId, SerialState State, Guid? OrderLineId, string? AssetNumber, bool HasMove = true);

/// <summary>Auslagerung einer Seriennummer auf eine Auftragszeile (L12).</summary>
internal sealed record WmsReportIssuedRow(Guid SerialId, string Number, Guid ItemId, Guid OrderLineId, string AssetNumber, DateTimeOffset CreatedAt);

/// <summary>Offene Auslagerungs-Zeile (L16).</summary>
internal sealed record WmsReportOpenLineRow(Guid LineId, Guid TaskId, Guid ItemId, decimal Quantity, decimal DeliveredQuantity, string Room, int LineTypeNumber);

/// <summary>Lesespeicher der Listen.</summary>
internal interface IWmsReportStore
{
    /// <summary>Nicht gelöschte Lagerkunden; <paramref name="clientIds"/> leer = alle (höchstens <see cref="WmsReportStore.MaxClients"/> + 1).</summary>
    Task<IReadOnlyList<WmsReportClientRow>> ClientsAsync(IReadOnlyCollection<Guid>? clientIds, CancellationToken cancellationToken);

    /// <summary>Kundenartikel des Lagerkunden mit «Zubehör» der Gruppe.</summary>
    Task<IReadOnlyList<WmsReportItemRow>> ItemsAsync(Guid clientId, bool includeDeleted, CancellationToken cancellationToken);

    /// <summary>Seriennummern (WMS, Art Seriennummer) in den Zuständen, gezählt je Artikel und Fach.</summary>
    Task<IReadOnlyList<WmsReportSerialGroupRow>> SerialGroupsAsync(Guid clientId, IReadOnlyCollection<SerialState> states, int limit, CancellationToken cancellationToken);

    /// <summary>Seriennummern (WMS, Art Seriennummer, nicht gelöscht); <paramref name="states"/> leer = alle.</summary>
    Task<IReadOnlyList<WmsReportSerialRow>> SerialsAsync(Guid clientId, IReadOnlyCollection<SerialState>? states, bool withLocationOnly, int limit, CancellationToken cancellationToken);

    /// <summary>Seriennummern nach Id, auch gelöschte.</summary>
    Task<IReadOnlyList<WmsReportSerialRow>> SerialsByIdAsync(IReadOnlyCollection<Guid> serialIds, CancellationToken cancellationToken);

    /// <summary>Journalzeilen aller Seriennummern des Lagerkunden im Zeitraum [<paramref name="fromUtc"/>, <paramref name="toUtc"/>), gezählt.</summary>
    Task<IReadOnlyList<WmsReportJournalSum>> JournalSumsAsync(Guid clientId, DateTimeOffset? fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Lagerbewegungen der Artikel mit Valuta im Zeitraum (ohne <paramref name="from"/>: seit Beginn), summiert.</summary>
    Task<IReadOnlyList<WmsReportMovementSum>> MovementSumsAsync(IReadOnlyCollection<Guid> itemIds, DateOnly? from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Bestand je Artikel (alle Orte).</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> StockAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>Seriennummern des Lagerkunden mit ungerader Zahl Umlagerungsbuchungen (Original: Bewegung 3; Helios: Umlagern Aus- und Eingang).</summary>
    Task<IReadOnlyList<WmsReportRelocationCount>> RelocationCountsAsync(Guid clientId, int limit, CancellationToken cancellationToken);

    /// <summary>Alle Journalzeilen der Seriennummern, nach Seriennummer und Zeitpunkt.</summary>
    Task<IReadOnlyList<WmsReportJournalRow>> JournalOfSerialsAsync(IReadOnlyCollection<Guid> serialIds, int limit, CancellationToken cancellationToken);

    /// <summary>Seriennummern des Lagerkunden mit der letzten Ein- oder Auslagerung (ohne Umlagerungen).</summary>
    Task<IReadOnlyList<WmsReportSerialStatusRow>> SerialStatusAsync(Guid clientId, int limit, CancellationToken cancellationToken);

    /// <summary>Etappe je Kundenartikel-Zeile (auch gelöschte Zeilen).</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> TasksOfLinesAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken);

    /// <summary>Kundenartikel-Zeilen (Id → Etappe) der Etappen.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> LinesOfTasksAsync(IReadOnlyCollection<Guid> taskIds, int limit, CancellationToken cancellationToken);

    /// <summary>Auslagerungen (Bewegung «Ausgang») der Seriennummern des Lagerkunden auf die Zeilen.</summary>
    Task<IReadOnlyList<WmsReportIssuedRow>> IssuedSerialsAsync(Guid clientId, IReadOnlyCollection<Guid> lineIds, int limit, CancellationToken cancellationToken);

    /// <summary>Offene Auslagerungs-Zeilen (Stand &lt; 25, Menge &gt; geliefert) der Artikel in nicht gelöschten WMS-Aufträgen des Lagerkunden.</summary>
    Task<IReadOnlyList<WmsReportOpenLineRow>> OpenIssueLinesAsync(Guid clientId, IReadOnlyCollection<Guid> itemIds, int limit, CancellationToken cancellationToken);
}

/// <summary>Umsetzung über <see cref="WarehouseDbContext"/>.</summary>
internal sealed class WmsReportStore(WarehouseDbContext context) : IWmsReportStore
{
    /// <summary>Ids je Abfrage.</summary>
    public const int ChunkSize = 500;

    /// <summary>Höchstens so viele Lagerkunden.</summary>
    public const int MaxClients = 10_000;

    /// <summary>Höchstens so viele Kundenartikel je Lagerkunde.</summary>
    public const int MaxItems = 200_000;

    /// <summary>Text einer Umlagerung, die nur den Ausgang kennt (Buchungstext, übernommene Zeilen A-WK-05).</summary>
    internal static readonly string RelocationOutText = WmsBookingTexts.For(WmsBookingKind.RelocateOut);

    /// <summary>Text einer Umlagerung, die nur den Eingang kennt.</summary>
    internal static readonly string RelocationInText = WmsBookingTexts.For(WmsBookingKind.RelocateIn);

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportClientRow>> ClientsAsync(IReadOnlyCollection<Guid>? clientIds, CancellationToken cancellationToken)
    {
        var query = context.Set<WmsClient>().AsNoTracking();
        if (clientIds is not null)
        {
            var typed = clientIds.Where(id => id != Guid.Empty).Distinct().Take(MaxClients + 1).Select(WmsClientId.From).ToArray();
            query = query.Where(client => typed.Contains(client.Id));
        }

        var rows = await query
            .OrderBy(client => client.Number)
            .Select(client => new { client.Id, client.Number, client.Name, client.DefaultDistanceId })
            .Take(MaxClients + 1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(row => new WmsReportClientRow(row.Id.Value, row.Number, row.Name, row.DefaultDistanceId?.Value)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportItemRow>> ItemsAsync(Guid clientId, bool includeDeleted, CancellationToken cancellationToken)
    {
        var tenantId = context.CurrentTenantId;
        var client = WmsClientId.From(clientId);
        var accessories = (await context.Set<WmsItemGroup>()
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(group => group.TenantId == tenantId && group.ClientId == client && group.IsAccessories)
            .Select(group => group.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)).ToHashSet();
        var items = includeDeleted
            ? context.Set<WmsItem>().AsNoTracking().IgnoreQueryFilters().Where(item => item.TenantId == tenantId)
            : context.Set<WmsItem>().AsNoTracking();
        var rows = await items
            .Where(item => item.ClientId == client)
            .Select(item => new
            {
                item.Id,
                item.Number,
                item.Name,
                item.HasSerialNumbers,
                item.GroupId,
                item.IsDeleted,
                item.Color,
                item.Material,
                item.Width,
                item.Length,
                item.Height,
            })
            .Take(MaxItems + 1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (rows.Count > MaxItems)
        {
            throw new InvalidOperationException($"Der Lagerkunde hat mehr als {MaxItems} Kundenartikel.");
        }

        return rows.Select(row => new WmsReportItemRow(
            row.Id.Value,
            row.Number,
            row.Name,
            row.HasSerialNumbers,
            row.GroupId is { } group && accessories.Contains(group),
            row.IsDeleted,
            row.Color,
            row.Material,
            row.Width,
            row.Length,
            row.Height)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportSerialGroupRow>> SerialGroupsAsync(
        Guid clientId,
        IReadOnlyCollection<SerialState> states,
        int limit,
        CancellationToken cancellationToken)
    {
        var rows = await SerialGroups(context, clientId, states, limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new WmsReportSerialGroupRow(row.ItemId, row.LocationId?.Value, row.Count)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportSerialRow>> SerialsAsync(
        Guid clientId,
        IReadOnlyCollection<SerialState>? states,
        bool withLocationOnly,
        int limit,
        CancellationToken cancellationToken)
    {
        var rows = await Serials(context, clientId, states, withLocationOnly, limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(ToRow).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportSerialRow>> SerialsByIdAsync(IReadOnlyCollection<Guid> serialIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serialIds);
        var tenantId = context.CurrentTenantId;
        var result = new List<WmsReportSerialRow>();
        foreach (var chunk in serialIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            var typed = chunk.Select(SerialNumberId.From).ToArray();
            var rows = await context.Set<SerialNumber>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(serial => serial.TenantId == tenantId && typed.Contains(serial.Id))
                .Select(serial => new SerialRaw(serial.Id, serial.Number, serial.ItemId, serial.State, serial.LocationId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            result.AddRange(rows.Select(ToRow));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportJournalSum>> JournalSumsAsync(Guid clientId, DateTimeOffset? fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        await JournalSums(context, clientId, fromUtc, toUtc).ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportMovementSum>> MovementSumsAsync(
        IReadOnlyCollection<Guid> itemIds,
        DateOnly? from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new List<WmsReportMovementSum>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            result.AddRange(await MovementSums(context, chunk, from, to).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, decimal>> StockAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new Dictionary<Guid, decimal>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            foreach (var row in await WmsStockFigures.StockQuery(context.Set<StockBalance>(), chunk).ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                result[row.ItemId] = row.Quantity;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportRelocationCount>> RelocationCountsAsync(Guid clientId, int limit, CancellationToken cancellationToken)
    {
        var rows = await RelocationCounts(context, clientId, limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new WmsReportRelocationCount(row.SerialId.Value, row.Count)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportJournalRow>> JournalOfSerialsAsync(IReadOnlyCollection<Guid> serialIds, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serialIds);
        var result = new List<WmsReportJournalRow>();
        foreach (var chunk in serialIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            var typed = chunk.Select(SerialNumberId.From).ToArray();
            var rows = await context.Set<SerialJournalEntry>()
                .AsNoTracking()
                .Where(entry => typed.Contains(entry.SerialNumberId))
                .OrderBy(entry => entry.SerialNumberId)
                .ThenBy(entry => entry.CreatedAt)
                .Select(entry => new
                {
                    entry.SerialNumberId,
                    entry.Move,
                    entry.State,
                    entry.LocationId,
                    entry.OrderLineId,
                    entry.Remarks,
                    entry.CreatedByName,
                    entry.CreatedAt,
                })
                .Take(limit + 1 - result.Count)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            result.AddRange(rows.Select(row => new WmsReportJournalRow(
                row.SerialNumberId.Value,
                row.Move,
                row.State,
                row.LocationId?.Value,
                row.OrderLineId,
                row.Remarks,
                row.CreatedByName,
                row.CreatedAt)));
            if (result.Count > limit)
            {
                break;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportSerialStatusRow>> SerialStatusAsync(Guid clientId, int limit, CancellationToken cancellationToken)
    {
        var rows = await SerialStatus(context, clientId, limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new WmsReportSerialStatusRow(row.Id.Value, row.Number, row.ItemId, row.State, row.OrderLineId, row.AssetNumber, row.HasMove)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, Guid>> TasksOfLinesAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var tenantId = context.CurrentTenantId;
        var result = new Dictionary<Guid, Guid>();
        foreach (var chunk in lineIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            var typed = chunk.Select(WmsOrderLineId.From).ToArray();
            var rows = await context.Set<WmsOrderLine>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(line => line.TenantId == tenantId && typed.Contains(line.Id))
                .Select(line => new { line.Id, line.TaskId })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.Id.Value] = row.TaskId;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, Guid>> LinesOfTasksAsync(IReadOnlyCollection<Guid> taskIds, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        var tenantId = context.CurrentTenantId;
        var result = new Dictionary<Guid, Guid>();
        foreach (var chunk in taskIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            var rows = await context.Set<WmsOrderLine>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(line => line.TenantId == tenantId && chunk.Contains(line.TaskId))
                .Select(line => new { line.Id, line.TaskId })
                .Take(limit + 1 - result.Count)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.Id.Value] = row.TaskId;
            }

            if (result.Count > limit)
            {
                break;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportIssuedRow>> IssuedSerialsAsync(
        Guid clientId,
        IReadOnlyCollection<Guid> lineIds,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var result = new List<WmsReportIssuedRow>();
        foreach (var chunk in lineIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            var rows = await IssuedSerials(context, clientId, chunk, limit + 1 - result.Count).ToListAsync(cancellationToken).ConfigureAwait(false);
            result.AddRange(rows.Select(row => new WmsReportIssuedRow(row.Id.Value, row.Number, row.ItemId, row.OrderLineId ?? Guid.Empty, row.AssetNumber, row.CreatedAt)));
            if (result.Count > limit)
            {
                break;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsReportOpenLineRow>> OpenIssueLinesAsync(
        Guid clientId,
        IReadOnlyCollection<Guid> itemIds,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new List<WmsReportOpenLineRow>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            var rows = await OpenIssueLines(context, clientId, chunk, limit + 1 - result.Count).ToListAsync(cancellationToken).ConfigureAwait(false);
            result.AddRange(rows.Select(row => new WmsReportOpenLineRow(
                row.Id.Value,
                row.TaskId,
                row.ItemId.Value,
                row.Quantity,
                row.DeliveredQuantity,
                row.Room,
                row.LineTypeNumber)));
            if (result.Count > limit)
            {
                break;
            }
        }

        return result;
    }

    // ---- Abfragen als IQueryable (für die Prüfung des SQL ohne Datenbank) ---------------------------------------------

    /// <summary>Seriennummern (WMS, Art Seriennummer) in den Zuständen je Artikel und Fach; Index (tenant_id, client_id, state).</summary>
    internal static IQueryable<SerialGroupRaw> SerialGroups(WarehouseDbContext context, Guid clientId, IReadOnlyCollection<SerialState> states, int limit)
    {
        var client = (WmsClientId?)WmsClientId.From(clientId);
        var wanted = states.Distinct().ToArray();
        return context.Set<SerialNumber>()
            .AsNoTracking()
            .Where(serial => serial.ClientId == client
                && serial.Origin == DataOrigin.Wms
                && serial.Kind == SerialKind.Serial
                && wanted.Contains(serial.State))
            .GroupBy(serial => new { serial.ItemId, serial.LocationId })
            .Select(group => new SerialGroupRaw(group.Key.ItemId, group.Key.LocationId, group.Count()))
            .Take(limit + 1);
    }

    /// <summary>Seriennummern (WMS, Art Seriennummer, nicht gelöscht) des Lagerkunden.</summary>
    internal static IQueryable<SerialRaw> Serials(WarehouseDbContext context, Guid clientId, IReadOnlyCollection<SerialState>? states, bool withLocationOnly, int limit)
    {
        var client = (WmsClientId?)WmsClientId.From(clientId);
        var query = context.Set<SerialNumber>()
            .AsNoTracking()
            .Where(serial => serial.ClientId == client && serial.Origin == DataOrigin.Wms && serial.Kind == SerialKind.Serial);
        if (states is { Count: > 0 })
        {
            var wanted = states.Distinct().ToArray();
            query = query.Where(serial => wanted.Contains(serial.State));
        }

        if (withLocationOnly)
        {
            query = query.Where(serial => serial.LocationId != null);
        }

        return query
            .OrderBy(serial => serial.Id)
            .Select(serial => new SerialRaw(serial.Id, serial.Number, serial.ItemId, serial.State, serial.LocationId))
            .Take(limit + 1);
    }

    /// <summary>
    /// Journalzeilen der Seriennummern des Lagerkunden (auch gelöschter, wie das Original, das nur die Journalzeile prüft)
    /// im Zeitraum, gezählt je Artikel, Bewegung, Zustand und Art der WMS-Buchung (links verbunden).
    /// </summary>
    internal static IQueryable<WmsReportJournalSum> JournalSums(WarehouseDbContext context, Guid clientId, DateTimeOffset? fromUtc, DateTimeOffset toUtc)
    {
        var journal = JournalOfClient(context, clientId).Where(entry => entry.CreatedAt < toUtc);
        if (fromUtc is { } from)
        {
            journal = journal.Where(entry => entry.CreatedAt >= from);
        }

        return from entry in journal
               join booking in context.Set<WmsBooking>().AsNoTracking() on entry.BookingId equals (Guid?)booking.BookingId into bookings
               from booking in bookings.DefaultIfEmpty()
               group entry by new
               {
                   entry.ItemId,
                   entry.Move,
                   entry.State,
                   Kind = booking == null ? (WmsBookingKind?)null : booking.Kind,
               }
               into sums
               select new WmsReportJournalSum(sums.Key.ItemId, sums.Key.Move, sums.Key.State, sums.Key.Kind, sums.Count());
    }

    /// <summary>
    /// Lagerbewegungen der Artikel bis <paramref name="to"/> (ab <paramref name="from"/>), summiert je Artikel, Art, Art der
    /// WMS-Buchung (links verbunden über die Vorgangsnummer), Text der einseitigen Umlagerung und Herkunft «Inventur».
    /// </summary>
    internal static IQueryable<WmsReportMovementSum> MovementSums(WarehouseDbContext context, IReadOnlyCollection<Guid> itemIds, DateOnly? from, DateOnly to)
    {
        var outText = RelocationOutText + "%";
        var inText = RelocationInText + "%";
        var movements = context.Set<StockMovement>().AsNoTracking().Where(movement => itemIds.Contains(movement.ItemId) && movement.ValueDate <= to);
        if (from is { } start)
        {
            movements = movements.Where(movement => movement.ValueDate >= start);
        }

        return from movement in movements
               join booking in context.Set<WmsBooking>().AsNoTracking() on movement.BookingId equals booking.BookingId into bookings
               from booking in bookings.DefaultIfEmpty()
               group movement by new
               {
                   movement.ItemId,
                   movement.Kind,
                   BookingKind = booking == null ? (WmsBookingKind?)null : booking.Kind,
                   RelocationText = EF.Functions.Like(movement.Text, outText) ? 1 : EF.Functions.Like(movement.Text, inText) ? 2 : 0,
                   IsInventory = movement.Origin == StockMovementOrigin.Inventory,
               }
               into sums
               select new WmsReportMovementSum(sums.Key.ItemId, sums.Key.Kind, sums.Key.BookingKind, sums.Key.RelocationText, sums.Sum(movement => movement.Quantity), sums.Key.IsInventory);
    }

    /// <summary>
    /// Seriennummern des Lagerkunden mit ungerader Zahl Umlagerungsbuchungen (WR-M90, <c>…GetWrongRelocation.sql:26-36</c>):
    /// Zeilen des Originals mit Bewegung 3 (ohne WMS-Buchung) und die Aus- und Eingänge der Helios-Umlagerung (WK WR-46).
    /// Die Umlagerung in einem Schritt (Handbuchung) zählt nicht.
    /// </summary>
    internal static IQueryable<RelocationCountRaw> RelocationCounts(WarehouseDbContext context, Guid clientId, int limit) =>
        (from entry in JournalOfClient(context, clientId)
         join booking in context.Set<WmsBooking>().AsNoTracking() on entry.BookingId equals (Guid?)booking.BookingId into bookings
         from booking in bookings.DefaultIfEmpty()
         where (booking == null && entry.Move == SerialMove.Relocation)
             || (booking != null && (booking.Kind == WmsBookingKind.RelocateOut || booking.Kind == WmsBookingKind.RelocateIn))
         group entry by entry.SerialNumberId
         into counts
         where counts.Count() % 2 != 0
         select new RelocationCountRaw(counts.Key, counts.Count()))
        .Take(limit + 1);

    /// <summary>
    /// Seriennummern (WMS, Art Seriennummer, nicht gelöscht) mit der letzten Journalzeile «Eingang» oder «Ausgang», die
    /// nicht zu einer Umlagerung gehört (Original: Bewegung 1 oder 2, <c>usp_WMS_ITEM_GetItemSerialExcel.sql:47-51</c>),
    /// und ob es eine solche Zeile gibt (ohne fällt die Seriennummer im Original über den Vergleich mit NULL weg, :64).
    /// </summary>
    internal static IQueryable<SerialStatusRaw> SerialStatus(WarehouseDbContext context, Guid clientId, int limit)
    {
        var client = (WmsClientId?)WmsClientId.From(clientId);
        var bookings = context.Set<WmsBooking>().AsNoTracking();
        var moves = context.Set<SerialJournalEntry>()
            .AsNoTracking()
            .Where(entry => (entry.Move == SerialMove.Inbound || entry.Move == SerialMove.Outbound)
                && (entry.BookingId == null
                    || !bookings.Any(booking => booking.BookingId == entry.BookingId
                        && (booking.Kind == WmsBookingKind.RelocateOut || booking.Kind == WmsBookingKind.RelocateIn))));
        return context.Set<SerialNumber>()
            .AsNoTracking()
            .Where(serial => serial.ClientId == client && serial.Origin == DataOrigin.Wms && serial.Kind == SerialKind.Serial)
            .OrderBy(serial => serial.Id)
            .Select(serial => new SerialStatusRaw(
                serial.Id,
                serial.Number,
                serial.ItemId,
                serial.State,
                moves.Where(entry => entry.SerialNumberId == serial.Id)
                    .OrderByDescending(entry => entry.CreatedAt)
                    .ThenByDescending(entry => entry.Id)
                    .Select(entry => entry.OrderLineId)
                    .FirstOrDefault(),
                moves.Where(entry => entry.SerialNumberId == serial.Id)
                    .OrderByDescending(entry => entry.CreatedAt)
                    .ThenByDescending(entry => entry.Id)
                    .Select(entry => (string?)entry.AssetNumber)
                    .FirstOrDefault(),
                moves.Any(entry => entry.SerialNumberId == serial.Id)))
            .Take(limit + 1);
    }

    /// <summary>Journalzeilen «Ausgang» auf die Auftragszeilen, nur Seriennummern (Art Seriennummer) des Lagerkunden.</summary>
    internal static IQueryable<IssuedRaw> IssuedSerials(WarehouseDbContext context, Guid clientId, IReadOnlyCollection<Guid> lineIds, int take)
    {
        var tenantId = context.CurrentTenantId;
        var client = (WmsClientId?)WmsClientId.From(clientId);
        var keys = lineIds.Select(id => (Guid?)id).ToArray();
        return (from entry in context.Set<SerialJournalEntry>().AsNoTracking()
                join serial in context.Set<SerialNumber>().AsNoTracking().IgnoreQueryFilters() on entry.SerialNumberId equals serial.Id
                where serial.TenantId == tenantId
                    && serial.ClientId == client
                    && serial.Origin == DataOrigin.Wms
                    && serial.Kind == SerialKind.Serial
                    && entry.Move == SerialMove.Outbound
                    && keys.Contains(entry.OrderLineId)
                orderby entry.CreatedAt
                select new IssuedRaw(serial.Id, serial.Number, serial.ItemId, entry.OrderLineId, entry.AssetNumber, entry.CreatedAt))
            .Take(Math.Max(take, 0));
    }

    /// <summary>
    /// Offene Auslagerungs-Zeilen (WK WR-62, FW-19): Auftragsart 1, Stand &lt; 25, Menge &gt; geliefert, Zeile und WMS-Auftrag
    /// nicht gelöscht, Auftrag des Lagerkunden; Index wms_order_lines (tenant_id, item_id, processing_state).
    /// </summary>
    internal static IQueryable<OpenLineRaw> OpenIssueLines(WarehouseDbContext context, Guid clientId, IReadOnlyCollection<Guid> itemIds, int take)
    {
        var client = WmsClientId.From(clientId);
        var typed = itemIds.Select(WmsItemId.From).ToArray();
        var orders = context.Set<WmsOrder>().AsNoTracking();
        return context.Set<WmsOrderLine>()
            .AsNoTracking()
            .Where(line => typed.Contains(line.ItemId)
                && line.LineTypeNumber == WmsLineTypes.Issue
                && line.ProcessingState < WmsProcessingState.Completed
                && line.Quantity > line.DeliveredQuantity
                && orders.Any(order => order.Id == line.WmsOrderId && order.ClientId == client))
            .OrderBy(line => line.TaskId)
            .ThenBy(line => line.Sequence)
            .Select(line => new OpenLineRaw(line.Id, line.TaskId, line.ItemId, line.Quantity, line.DeliveredQuantity, line.Room, line.LineTypeNumber))
            .Take(Math.Max(take, 0));
    }

    /// <summary>Journalzeilen aller Seriennummern des Lagerkunden (über serial_numbers (tenant_id, client_id, …) und serial_number_journal (serial_number_id, created_at)).</summary>
    private static IQueryable<SerialJournalEntry> JournalOfClient(WarehouseDbContext context, Guid clientId)
    {
        var tenantId = context.CurrentTenantId;
        var client = (WmsClientId?)WmsClientId.From(clientId);
        var serialIds = context.Set<SerialNumber>()
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(serial => serial.TenantId == tenantId && serial.ClientId == client && serial.Origin == DataOrigin.Wms)
            .Select(serial => serial.Id);
        return context.Set<SerialJournalEntry>().AsNoTracking().Where(entry => serialIds.Contains(entry.SerialNumberId));
    }

    private static WmsReportSerialRow ToRow(SerialRaw row) => new(row.Id.Value, row.Number, row.ItemId, row.State, row.LocationId?.Value);

    /// <summary>Gruppe aus der Datenbank.</summary>
    internal sealed record SerialGroupRaw(Guid ItemId, StorageLocationId? LocationId, int Count);

    /// <summary>Seriennummer aus der Datenbank.</summary>
    internal sealed record SerialRaw(SerialNumberId Id, string Number, Guid ItemId, SerialState State, StorageLocationId? LocationId);

    /// <summary>Umlagerungsbuchungen aus der Datenbank.</summary>
    internal sealed record RelocationCountRaw(SerialNumberId SerialId, int Count);

    /// <summary>Letzte Bewegung aus der Datenbank.</summary>
    internal sealed record SerialStatusRaw(SerialNumberId Id, string Number, Guid ItemId, SerialState State, Guid? OrderLineId, string? AssetNumber, bool HasMove);

    /// <summary>Auslagerung aus der Datenbank.</summary>
    internal sealed record IssuedRaw(SerialNumberId Id, string Number, Guid ItemId, Guid? OrderLineId, string AssetNumber, DateTimeOffset CreatedAt);

    /// <summary>Offene Zeile aus der Datenbank.</summary>
    internal sealed record OpenLineRaw(WmsOrderLineId Id, Guid TaskId, WmsItemId ItemId, decimal Quantity, decimal DeliveredQuantity, string Room, int LineTypeNumber);
}
