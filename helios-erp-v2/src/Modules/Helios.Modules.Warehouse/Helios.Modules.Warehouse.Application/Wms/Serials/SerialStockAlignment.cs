using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Serials;

// Abweichungen zwischen Bestand und Seriennummern und ihre Angleichung (Entwurf «WMS-Kern» WR-23, WR-97, 8.5;
// Nachbesserung 08.12.2026). Nur Administrator.

/// <summary>Regelnamen der Angleichung, die der Kern (<c>WmsRuleNames</c>) nicht führt.</summary>
public static class WmsAlignRuleNames
{
    /// <summary>Der Buchungsweg hat einen Teil abgelehnt; nichts ist gebucht (Meldung 8.10).</summary>
    public const string Refused = "wms.align.refused";
}

/// <summary>Text und Grenzen der Angleichung.</summary>
public static class WmsAlignLimits
{
    /// <summary>Text der Bewegungen und des Vorgangs.</summary>
    public const string Text = "Angleichung an Seriennummern";

    /// <summary>Höchstens so viele Abweichungen gleicht ein Aufruf an.</summary>
    public const int MaxDeviationsPerCall = 2_000;

    /// <summary>Höchstens so viele Abweichungen liest die Liste.</summary>
    public const int MaxRows = 10_000;
}

/// <summary>Ein Kundenartikel mit Seriennummern für die Abweichungsliste.</summary>
public sealed record SerialItemFact(Guid ItemId, Guid ClientId, string Number, string Name, bool HasSerialNumbers);

/// <summary>Bestand eines Artikels an einem Ort (<c>stock_balances</c>).</summary>
public sealed record StockFact(Guid ItemId, Guid LocationId, decimal Quantity);

/// <summary>Zahl der Seriennummern an Lager (Zustand 1, 2) je Artikel und Fach.</summary>
public sealed record SerialCountFact(Guid ItemId, Guid LocationId, int Count);

/// <summary>Eine Abweichung je Kundenartikel und Fach (ohne Platzcode).</summary>
public sealed record SerialStockDeviationRow(
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    Guid ClientId,
    Guid LocationId,
    decimal StockQuantity,
    int SerialCount)
{
    /// <summary>Zahl der Seriennummern − Bestand: positiv = einlagern, negativ = auslagern.</summary>
    public decimal Difference => SerialCount - StockQuantity;
}

/// <summary>Eine Abweichung der Liste (WR-97).</summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung.</param>
/// <param name="LocationId">Fach.</param>
/// <param name="LocationCode">Platzcode bzw. Pfad, wenn das Fach keinen vollständigen Platzcode hat.</param>
/// <param name="StockQuantity">Bestand.</param>
/// <param name="SerialCount">Seriennummern an Lager.</param>
/// <param name="Difference">Seriennummern − Bestand (das bucht die Angleichung).</param>
public sealed record SerialStockDeviationDto(
    Guid ClientId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    Guid LocationId,
    string LocationCode,
    decimal StockQuantity,
    int SerialCount,
    decimal Difference);

/// <summary>Leser der Abweichungen (Infrastruktur; liest ohne Verfolgung, in Blöcken über Indizes).</summary>
public interface IWmsSerialDeviationReader
{
    /// <summary>
    /// Abweichungen der Kundenartikel mit Seriennummern (des Lagerkunden bzw. aller), je Kundenartikel vollständig.
    /// Die Kundenartikel werden nach Artikelnummer (ohne Gross/Klein), dann Id gelesen; sind mehr als
    /// <paramref name="maxRows"/> Zeilen erreicht, liest der Leser keine weiteren Kundenartikel (die Liste hat dann mehr
    /// als <paramref name="maxRows"/> Zeilen). Die Zeilen selbst sind ungeordnet.
    /// </summary>
    Task<IReadOnlyList<SerialStockDeviationRow>> ListAsync(Guid? clientId, int maxRows, CancellationToken cancellationToken);
}

/// <summary>Die reine Regel der Abweichung (WR-23): Bestand je Artikel und Fach = Zahl der Seriennummern an Lager.</summary>
public static class SerialStockDeviationRules
{
    /// <summary>
    /// Vergleicht Bestand und Seriennummern je Artikel und Ort. Nur Artikel aus <paramref name="items"/> mit
    /// Seriennummern zählen; Mengenartikel erscheinen nie (WR-24). Gleichstand fällt weg.
    /// </summary>
    public static IReadOnlyList<SerialStockDeviationRow> Compute(
        IReadOnlyCollection<SerialItemFact> items,
        IEnumerable<StockFact> stock,
        IEnumerable<SerialCountFact> serials)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(serials);
        var byId = items.Where(item => item.HasSerialNumbers).GroupBy(item => item.ItemId).ToDictionary(group => group.Key, group => group.First());
        var cells = new Dictionary<(Guid ItemId, Guid LocationId), (decimal Stock, int Serials)>();
        foreach (var balance in stock.Where(balance => byId.ContainsKey(balance.ItemId)))
        {
            var key = (balance.ItemId, balance.LocationId);
            var current = cells.GetValueOrDefault(key);
            cells[key] = (current.Stock + balance.Quantity, current.Serials);
        }

        foreach (var count in serials.Where(count => byId.ContainsKey(count.ItemId)))
        {
            var key = (count.ItemId, count.LocationId);
            var current = cells.GetValueOrDefault(key);
            cells[key] = (current.Stock, current.Serials + count.Count);
        }

        return cells
            .Where(cell => cell.Value.Stock != cell.Value.Serials)
            .Select(cell =>
            {
                var item = byId[cell.Key.ItemId];
                return new SerialStockDeviationRow(item.ItemId, item.Number, item.Name, item.ClientId, cell.Key.LocationId, cell.Value.Stock, cell.Value.Serials);
            })
            .ToList();
    }
}

/// <summary>Liest, ergänzt und ordnet die Abweichungen.</summary>
internal static class SerialDeviationSupport
{
    /// <summary>
    /// Die Abweichungen mit Platzcode, nach Artikelnummer und Platzcode; <c>Truncated</c> = die Grenze ist
    /// überschritten, dann die ersten <see cref="WmsAlignLimits.MaxRows"/> dieser Reihenfolge (erst geordnet, dann
    /// gekürzt).
    /// </summary>
    public static async Task<(IReadOnlyList<SerialStockDeviationDto> Rows, bool Truncated)> LoadAsync(
        IWmsSerialDeviationReader reader,
        IWmsLocationCodes codes,
        Guid? clientId,
        CancellationToken cancellationToken)
    {
        var rows = await reader.ListAsync(clientId, WmsAlignLimits.MaxRows, cancellationToken).ConfigureAwait(false);
        var truncated = rows.Count > WmsAlignLimits.MaxRows;
        var kept = truncated ? FirstItems(rows, WmsAlignLimits.MaxRows) : rows;
        var locationCodes = new Dictionary<Guid, WmsLocationCodeInfo>();
        foreach (var chunk in kept.Select(row => row.LocationId).Distinct().Chunk(WmsSerialLimits.ChunkSize))
        {
            foreach (var (id, info) in await codes.GetAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                locationCodes[id] = info;
            }
        }

        IReadOnlyList<SerialStockDeviationDto> result = kept
            .Select(row => new SerialStockDeviationDto(
                row.ClientId,
                row.ItemId,
                row.ItemNumber,
                row.ItemName,
                row.LocationId,
                locationCodes.TryGetValue(row.LocationId, out var info) ? info.Display : row.LocationId.ToString(),
                row.StockQuantity,
                row.SerialCount,
                row.Difference))
            .OrderBy(row => row.ItemNumber, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.ItemId)
            .ThenBy(row => row.LocationCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.LocationId)
            .Take(WmsAlignLimits.MaxRows)
            .ToList();
        return (result, truncated);
    }

    /// <summary>
    /// Die Zeilen der ersten Kundenartikel nach Artikelnummer (ohne Gross/Klein), dann Id, bis mindestens
    /// <paramref name="maxRows"/> Zeilen erreicht sind; der letzte Kundenartikel bleibt vollständig, damit die
    /// Ordnung nach Platzcode in ihm über alle seine Fächer gilt.
    /// </summary>
    internal static IReadOnlyList<SerialStockDeviationRow> FirstItems(IReadOnlyList<SerialStockDeviationRow> rows, int maxRows)
    {
        var byItem = rows.OrderBy(row => row.ItemNumber, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.ItemId).ToList();
        if (maxRows < 1 || byItem.Count <= maxRows)
        {
            return byItem;
        }

        var last = byItem[maxRows - 1].ItemId;
        var end = maxRows;
        while (end < byItem.Count && byItem[end].ItemId == last)
        {
            end++;
        }

        return byItem.Take(end).ToList();
    }
}

// ---------------------------------------------------------------------------
// Liste der Abweichungen
// ---------------------------------------------------------------------------

/// <summary>Abweichungen zwischen Bestand und Seriennummern je Kundenartikel und Fach (WR-97), nach Artikel und Platzcode.</summary>
/// <param name="ClientId">Lagerkunde; leer = alle.</param>
public sealed record ListSerialStockDeviations(Guid? ClientId) : IQuery<IReadOnlyList<SerialStockDeviationDto>>;

/// <summary>Prüft die Form.</summary>
public sealed class ListSerialStockDeviationsValidator : AbstractValidator<ListSerialStockDeviations>
{
    /// <summary>Regeln.</summary>
    public ListSerialStockDeviationsValidator() =>
        RuleFor(query => query.ClientId).Must(id => id is null || id != Guid.Empty).WithMessage("Der Lagerkunde ist leer.");
}

/// <summary>Liest die Liste (höchstens 10'000 Zeilen, sonst <c>warehouse.list.too_many_rows</c>).</summary>
public sealed class ListSerialStockDeviationsHandler(IWmsSerialDeviationReader reader, IWmsLocationCodes codes, ICurrentUser currentUser)
    : IQueryHandler<ListSerialStockDeviations, IReadOnlyList<SerialStockDeviationDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SerialStockDeviationDto>>> Handle(ListSerialStockDeviations request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!WarehousePermissions.IsAdministrator(currentUser))
        {
            return Result.Fail(ForbiddenError.MissingPermission(WarehousePermissions.Administrator));
        }

        var (rows, truncated) = await SerialDeviationSupport.LoadAsync(reader, codes, request.ClientId, cancellationToken).ConfigureAwait(false);
        return truncated
            ? Result.Fail(WarehouseErrors.ListTooManyRows(WmsAlignLimits.MaxRows))
            : Result.Ok(rows);
    }
}

// ---------------------------------------------------------------------------
// Angleichung
// ---------------------------------------------------------------------------

/// <summary>
/// Gleicht den Bestand an die Seriennummern an (WR-97): bucht die Differenz je Kundenartikel und Fach über
/// <see cref="IStockBookingService"/> mit der Herkunft «Maske» (1, nie 9), zuerst alle Abgänge, dann alle Zugänge, in
/// Teilen zu <see cref="BookingLimits.MaxLines"/> Zeilen; höchstens 2'000 Abweichungen je Aufruf; alles oder nichts.
/// Ändert keine Seriennummer und kein Seriennummer-Journal. Dieselbe <paramref name="BookingId"/> noch einmal liefert
/// das gespeicherte Ergebnis.
/// </summary>
/// <param name="ClientId">Lagerkunde; leer = alle.</param>
/// <param name="BookingId">Vorgangsschlüssel des Aufrufers.</param>
public sealed record AlignSerialStock(Guid? ClientId, Guid BookingId) : ICommand<WmsBookingResult>;

/// <summary>Prüft die Form.</summary>
public sealed class AlignSerialStockValidator : AbstractValidator<AlignSerialStock>
{
    /// <summary>Regeln.</summary>
    public AlignSerialStockValidator()
    {
        RuleFor(command => command.BookingId).NotEmpty();
        RuleFor(command => command.ClientId).Must(id => id is null || id != Guid.Empty).WithMessage("Der Lagerkunde ist leer.");
    }
}

/// <summary>
/// Bucht die Angleichung (Ablauf wie die Inventur, <c>BookInventoryCorrections</c>): Lehnt der Buchungsweg einen Teil
/// ab, wird alles Angewendete verworfen und der Befehl scheitert mit <c>wms.align.refused</c> je Zeile (ein
/// gescheiterter Befehl speichert nie). Sonst ein Vorgang der Art <see cref="WmsBookingKind.AlignStock"/> mit
/// Herkunft 1 und leerer <c>StockBookingId</c> (mehrere Teile).
/// </summary>
public sealed class AlignSerialStockHandler(
    IWmsSerialDeviationReader reader,
    IWmsLocationCodes codes,
    IWmsBookingRepository bookings,
    IStockBookingService stockBookings,
    IStockBookingSession session,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<AlignSerialStock, WmsBookingResult>
{
    private static readonly (BookingMode Mode, bool Remove)[] _passes = [(BookingMode.Remove, true), (BookingMode.Store, false)];

    /// <inheritdoc />
    public async Task<Result<WmsBookingResult>> Handle(AlignSerialStock command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!WarehousePermissions.IsAdministrator(currentUser))
        {
            return Result.Fail(ForbiddenError.MissingPermission(WarehousePermissions.Administrator));
        }

        var earlier = await bookings.FindAsync(command.BookingId, cancellationToken).ConfigureAwait(false);
        if (earlier is not null)
        {
            if (earlier.Kind != WmsBookingKind.AlignStock)
            {
                return Result.Fail(WarehouseErrors.Rule(
                    WmsBookingRuleNames.BookingIdUsed,
                    "Die Id des Vorgangs gehört schon zu einer anderen Buchung."));
            }

            return Result.Ok(WmsBookingRecord.TryParse(earlier.ResultJson)?.ToRepeatedResult(command.BookingId)
                ?? new WmsBookingResult(command.BookingId, true, true, 0, 0m, [], []));
        }

        var (all, truncated) = await SerialDeviationSupport.LoadAsync(reader, codes, command.ClientId, cancellationToken).ConfigureAwait(false);
        if (all.Count == 0)
        {
            return Result.Ok(new WmsBookingResult(command.BookingId, false, false, 0, 0m, [], []));
        }

        var taken = all.Take(WmsAlignLimits.MaxDeviationsPerCall).ToList();
        var remaining = all.Count - taken.Count;
        var userId = currentUser.Id?.Value;
        var movementIds = new List<Guid>(taken.Count);
        var warnings = new List<WmsBookingIssue>();
        var lines = new List<WmsBookedLine>(taken.Count);

        try
        {
            foreach (var (mode, remove) in _passes)
            {
                var part = taken.Where(row => remove ? row.Difference < 0 : row.Difference > 0).ToList();
                foreach (var chunk in part.Chunk(BookingLimits.MaxLines))
                {
                    var request = new StockBookingRequest(
                        Guid.CreateVersion7(),
                        mode,
                        clock.Today,
                        IsReturn: false,
                        chunk.Select((row, index) => Line(index + 1, row, remove)).ToList(),
                        null,
                        SkipScopeCheck: true);
                    var booked = await stockBookings
                        .BookAsync(request, StockMovementOrigin.Mask, userId, cancellationToken)
                        .ConfigureAwait(false);
                    if (booked.IsFailed)
                    {
                        session.DiscardUnsavedChanges();
                        return Result.Fail(booked.Errors);
                    }

                    if (booked.Value.Issues.Count > 0)
                    {
                        // Alles oder nichts: Auch frühere Teile werden verworfen; die Fehler nennen Artikel und Fach.
                        session.DiscardUnsavedChanges();
                        return Result.Fail(Refused(chunk, booked.Value.Issues));
                    }

                    if (booked.Value.MovementIds.Count != chunk.Length)
                    {
                        throw new InvalidOperationException("Die Angleichung ergab nicht je Zeile eine Bewegung.");
                    }

                    movementIds.AddRange(booked.Value.MovementIds);
                    warnings.AddRange(booked.Value.Warnings.Select(text => new WmsBookingIssue(0, WmsBookingRuleNames.StockNotice, text, true)));
                    var start = lines.Count;
                    lines.AddRange(chunk.Select((row, index) => new WmsBookedLine(
                        start + index + 1,
                        null,
                        null,
                        row.ItemId,
                        Math.Abs(row.Difference),
                        remove ? row.LocationId : null,
                        remove ? null : row.LocationId,
                        WmsAlignLimits.Text,
                        null)));
                }
            }
        }
        catch (DomainException exception) when (exception is not ConcurrencyConflictException)
        {
            session.DiscardUnsavedChanges();
            return Result.Fail(WarehouseErrors.FromException(exception));
        }

        if (remaining > 0 || truncated)
        {
            var more = truncated ? $"mindestens {remaining}" : remaining.ToString(System.Globalization.CultureInfo.InvariantCulture);
            warnings.Add(new WmsBookingIssue(
                0,
                WmsRuleNames.AlignMoreRemaining,
                $"Es bleiben {more} Abweichungen; bitte die Angleichung noch einmal ausführen.",
                true));
        }

        var quantity = lines.Sum(line => line.Quantity);
        var record = new WmsBookingRecord(0, quantity, warnings, movementIds, lines, null);
        bookings.Add(WmsBooking.Record(
            Guid.CreateVersion7(),
            command.BookingId,
            WmsBookingKind.AlignStock,
            command.ClientId is { } clientId ? WmsClientId.From(clientId) : null,
            null,
            userId,
            WmsBookingEngine.OriginMask,
            clock.UtcNow,
            lines.Count,
            record.ToJson()));
        return Result.Ok(new WmsBookingResult(command.BookingId, true, false, 0, quantity, warnings, movementIds));
    }

    private static StockBookingLineInput Line(int lineNumber, SerialStockDeviationDto row, bool remove) =>
        new(
            lineNumber,
            row.ItemId,
            Math.Abs(row.Difference),
            remove ? row.LocationId : null,
            remove ? null : row.LocationId,
            WmsAlignLimits.Text,
            null,
            null,
            null);

    private static List<IError> Refused(IReadOnlyList<SerialStockDeviationDto> chunk, IReadOnlyList<BookingIssue> issues) =>
        issues
            .Select(issue =>
            {
                var row = issue.LineNumber >= 1 && issue.LineNumber <= chunk.Count ? chunk[issue.LineNumber - 1] : null;
                var what = row is null ? "Angleichung" : $"{row.ItemNumber} {row.ItemName}".Trim();
                var where = row?.LocationCode ?? "–";
                return (IError)WarehouseErrors.Rule(WmsAlignRuleNames.Refused, $"Angleichung nicht gebucht: {what} in {where} – {issue.Message}");
            })
            .ToList();
}
