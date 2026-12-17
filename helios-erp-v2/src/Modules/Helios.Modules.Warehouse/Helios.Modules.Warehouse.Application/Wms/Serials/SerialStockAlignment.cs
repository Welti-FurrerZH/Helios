using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Serials;

// Abweichungen zwischen Bestand und Seriennummern und ihre Angleichung (Entwurf «WMS-Kern» WR-23, WR-97, 8.5).
// Entscheid C-097 (15.12.2026, Q-WK-8): Im Zweifel gilt der Bestand – die Angleichung richtet die Seriennummern nach
// dem Bestand, nicht mehr den Bestand nach den Seriennummern. Vorlage im Original: das Werkzeug ohne Aufrufer
// usp_ITEM_SyncItemQtyWithSerialNo (WSQL/procedures/usp_ITEM_SyncItemQtyWithSerialNo.sql:3-15), umgekehrte Richtung.
// Nur Administrator.

/// <summary>Regelnamen der Angleichung, die der Kern (<c>WmsRuleNames</c>) nicht führt.</summary>
public static class WmsAlignRuleNames
{
    /// <summary>Bestand oder Seriennummern einer Zelle haben sich seit der Vorschau geändert; nichts ist gebucht.</summary>
    public const string Changed = "wms.align.changed";

    /// <summary>Die Auswahl passt nicht zur Vorschau (Zelle, Zahl oder Seriennummern); nichts ist gebucht.</summary>
    public const string Selection = "wms.align.selection";

    /// <summary>Hinweis: negativer Bestand zählt als 0 (Bestand selbst bitte mit der Handbuchung klären).</summary>
    public const string NegativeStock = "wms.align.negative_stock";

    /// <summary>Hinweis: der Bestand ist keine ganze Zahl; die Zelle wird nicht angeglichen.</summary>
    public const string Fraction = "wms.align.fraction";

    /// <summary>Hinweis: fehlende Seriennummern entstehen nur in einem bestehenden Fach.</summary>
    public const string NoBin = "wms.align.no_bin";

    /// <summary>Hinweis: die Zelle braucht mehr Seriennummern, als ein Aufruf anlegt oder ausbucht.</summary>
    public const string TooLarge = "wms.align.too_large";
}

/// <summary>Text und Grenzen der Angleichung.</summary>
public static class WmsAlignLimits
{
    /// <summary>Bemerkung im Seriennummer-Journal und Text der Zeilen des Vorgangs.</summary>
    public const string Text = "Angleichung an Bestand";

    /// <summary>Höchstens so viele Abweichungen (Zellen) gleicht ein Aufruf an.</summary>
    public const int MaxDeviationsPerCall = 2_000;

    /// <summary>Höchstens so viele Abweichungen liest die Liste.</summary>
    public const int MaxRows = 10_000;

    /// <summary>
    /// Höchstens so viele Seriennummern berührt ein Aufruf: neu angelegte plus die Seriennummern der Zellen, aus denen
    /// ausgebucht wird (die Vorschau listet sie alle zur Auswahl). Vorschau und Ausführung zählen gleich
    /// (<c>SerialAlignSupport.Units</c>); die schon vorhandenen Seriennummern einer Zelle, in der angelegt wird, zählen
    /// nicht (die Ausführung liest von ihr nur die Zahl).
    /// </summary>
    public const int MaxSerialsPerCall = 10_000;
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
    /// <summary>Zahl der Seriennummern − Bestand: positiv = Seriennummern überzählig, negativ = Seriennummern fehlen.</summary>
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
/// <param name="Difference">
/// Seriennummern − Bestand: positiv = so viele Seriennummern bucht die Angleichung aus, negativ = so viele legt sie neu an
/// (negativer Bestand zählt dabei als 0).
/// </param>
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

/// <summary>Eine Zelle der Angleichung: Kundenartikel und Fach.</summary>
public readonly record struct SerialAlignCell(Guid ItemId, Guid LocationId);

/// <summary>Eine Seriennummer an Lager in einer Zelle, mit dem Zeitpunkt ihrer letzten Bewegung (Journal).</summary>
/// <param name="SerialNumberId">Seriennummer.</param>
/// <param name="Number">Nummer.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="LocationId">Fach.</param>
/// <param name="LastMovementAt">Jüngste Zeile ihres Journals; leer ohne Journal.</param>
public sealed record SerialAlignCandidate(Guid SerialNumberId, string Number, Guid ItemId, Guid LocationId, DateTimeOffset? LastMovementAt);

/// <summary>
/// Leser der Angleichung (Infrastruktur; ohne Verfolgung, über Indizes). Jeder Aufruf nimmt höchstens
/// <see cref="WmsSerialLimits.ChunkSize"/> Ids bzw. Zellen.
/// </summary>
public interface IWmsSerialAlignReader
{
    /// <summary>Die nicht gelöschten Kundenartikel unter den Ids.</summary>
    Task<IReadOnlyList<SerialItemFact>> GetItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>Bestand genau dieser Zellen (Summe je Artikel und Ort; Zellen ohne Bestand fehlen).</summary>
    Task<IReadOnlyList<StockFact>> ListStockAsync(IReadOnlyCollection<SerialAlignCell> cells, CancellationToken cancellationToken);

    /// <summary>
    /// Zahl der Seriennummern an Lager (Herkunft WMS, Art Seriennummer, Zustand 1 oder 2) genau dieser Zellen, gezählt
    /// in der Datenbank (höchstens eine Zeile je Zelle; Zellen ohne Seriennummer fehlen).
    /// </summary>
    Task<IReadOnlyList<SerialCountFact>> CountInStockAsync(IReadOnlyCollection<SerialAlignCell> cells, CancellationToken cancellationToken);

    /// <summary>
    /// Seriennummern an Lager genau dieser Zellen (Herkunft WMS, Art Seriennummer, Zustand 1 oder 2), mit der letzten
    /// Bewegung; die Zellen filtert schon die Abfrage, erst danach wird begrenzt: höchstens <paramref name="maxRows"/> + 1
    /// Zeilen (mehr heisst: gekürzt).
    /// </summary>
    Task<IReadOnlyList<SerialAlignCandidate>> ListInStockAsync(IReadOnlyCollection<SerialAlignCell> cells, int maxRows, CancellationToken cancellationToken);
}

/// <summary>
/// Klammer der Ausführung von <c>AlignSerialStock</c> (Nachprüfung WN, offen 3): eine Transaktion mit einer Sperre je
/// Mandant. Zwei Ausführungen mit verschiedener <c>BookingId</c> für dasselbe Fach (Route und Werkzeug zugleich, zwei
/// Vorschauen) laufen so nacheinander; die zweite liest den gespeicherten Stand der ersten und lehnt mit
/// <c>wms.align.changed</c> ab, statt die fehlenden Seriennummern ein zweites Mal anzulegen.
/// </summary>
/// <remarks>
/// Umsetzung in <c>Helios.Modules.Warehouse.Infrastructure</c> (PostgreSQL <c>pg_advisory_xact_lock</c>). Das Speichern
/// geschieht in der Klammer, weil die Sperre nur bis zum Ende der Transaktion gilt; das Speichern des Befehls danach
/// findet nichts mehr vor.
/// </remarks>
public interface IWmsSerialAlignGuard
{
    /// <summary>
    /// Öffnet eine Transaktion (oder arbeitet in der laufenden mit), sperrt die Angleichung des Mandanten bis zu ihrem
    /// Ende, führt <paramref name="work"/> aus und speichert nur bei Erfolg. Liefert <paramref name="work"/> einen Fehler
    /// oder wirft es, wird alles zurückgenommen und die nicht gespeicherten Änderungen werden verworfen.
    /// </summary>
    Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken);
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

/// <summary>Was die Angleichung in einer Zelle tut.</summary>
public enum SerialAlignAction
{
    /// <summary>Nichts (Gleichstand oder Hinweis, z. B. Bestand keine ganze Zahl).</summary>
    None = 0,

    /// <summary>Fehlende Seriennummern neu anlegen, an Lager in diesem Fach.</summary>
    Create = 1,

    /// <summary>Überzählige Seriennummern ausbuchen (Zustand 4).</summary>
    Remove = 2,
}

/// <summary>Plan einer Zelle: Handlung, Zahl der Seriennummern und gegebenenfalls ein Hinweis mit Regelname.</summary>
public sealed record SerialAlignPlan(SerialAlignAction Action, int Count, string? Rule, string? Note);

/// <summary>Die reine Regel der Angleichung an den Bestand (WR-97, C-097).</summary>
public static class SerialAlignRules
{
    /// <summary>
    /// Plan einer Zelle: Ziel ist der Bestand, negativer Bestand zählt als 0 (mit Hinweis). Fehlen Seriennummern, legt
    /// die Angleichung sie neu an (nur in einem bestehenden Fach); sind es zu viele, bucht sie die überzähligen aus. Ein
    /// Bestand, der keine ganze Zahl ist, und Zellen über <see cref="WmsAlignLimits.MaxSerialsPerCall"/> bleiben mit
    /// Hinweis stehen.
    /// </summary>
    /// <param name="stock">Bestand der Zelle.</param>
    /// <param name="serialCount">Seriennummern an Lager in der Zelle.</param>
    /// <param name="location">Der Ort; leer, wenn unbekannt.</param>
    public static SerialAlignPlan Plan(decimal stock, int serialCount, WmsLocationCodeInfo? location)
    {
        var target = Math.Max(stock, 0m);
        if (target != decimal.Truncate(target))
        {
            return new SerialAlignPlan(
                SerialAlignAction.None,
                0,
                WmsAlignRuleNames.Fraction,
                $"Der Bestand {Format(stock)} ist keine ganze Zahl; bitte mit der Handbuchung berichtigen.");
        }

        if (serialCount > WmsAlignLimits.MaxSerialsPerCall || target - serialCount > WmsAlignLimits.MaxSerialsPerCall)
        {
            return new SerialAlignPlan(
                SerialAlignAction.None,
                0,
                WmsAlignRuleNames.TooLarge,
                $"Mehr als {WmsAlignLimits.MaxSerialsPerCall} Seriennummern in einer Zelle; bitte mit dem Fachbereich klären.");
        }

        var missing = (int)target - serialCount;
        var (rule, note) = stock < 0m
            ? (WmsAlignRuleNames.NegativeStock, $"Negativer Bestand {Format(stock)} zählt als 0; den Bestand bitte mit der Handbuchung berichtigen.")
            : ((string?)null, (string?)null);
        if (missing > 0)
        {
            return location is { Kind: StorageLocationKind.Bin, IsDeleted: false }
                ? new SerialAlignPlan(SerialAlignAction.Create, missing, null, null)
                : new SerialAlignPlan(
                    SerialAlignAction.None,
                    0,
                    WmsAlignRuleNames.NoBin,
                    "Neue Seriennummern entstehen nur in einem bestehenden Fach; dieser Ort ist keines.");
        }

        return missing < 0
            ? new SerialAlignPlan(SerialAlignAction.Remove, -missing, rule, note)
            : new SerialAlignPlan(SerialAlignAction.None, 0, rule, note);
    }

    /// <summary>
    /// Reihenfolge des Vorschlags beim Ausbuchen: älteste letzte Bewegung zuerst (ohne Journal ganz vorn), dann Nummer,
    /// dann Id.
    /// </summary>
    public static IReadOnlyList<SerialAlignCandidate> ProposalOrder(IEnumerable<SerialAlignCandidate> candidates) =>
        candidates
            .OrderBy(candidate => candidate.LastMovementAt ?? DateTimeOffset.MinValue)
            .ThenBy(candidate => candidate.Number, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.SerialNumberId)
            .ToList();

    /// <summary>Menge ohne überflüssige Nullen.</summary>
    internal static string Format(decimal quantity) => quantity.ToString("0.######", CultureInfo.InvariantCulture);
}

/// <summary>Eine Abweichung mit Platzcode und dem Ort, wie ihn die Lagerorte kennen.</summary>
internal sealed record SerialDeviationEntry(SerialStockDeviationDto Row, WmsLocationCodeInfo? Location);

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
        var (entries, truncated) = await LoadEntriesAsync(reader, codes, clientId, cancellationToken).ConfigureAwait(false);
        return (entries.Select(entry => entry.Row).ToList(), truncated);
    }

    /// <summary>Wie <see cref="LoadAsync"/>, mit dem Ort jeder Zeile (Art, gelöscht).</summary>
    public static async Task<(IReadOnlyList<SerialDeviationEntry> Entries, bool Truncated)> LoadEntriesAsync(
        IWmsSerialDeviationReader reader,
        IWmsLocationCodes codes,
        Guid? clientId,
        CancellationToken cancellationToken)
    {
        var rows = await reader.ListAsync(clientId, WmsAlignLimits.MaxRows, cancellationToken).ConfigureAwait(false);
        var truncated = rows.Count > WmsAlignLimits.MaxRows;
        var kept = truncated ? FirstItems(rows, WmsAlignLimits.MaxRows) : rows;
        var locations = await LocationsAsync(codes, kept.Select(row => row.LocationId), cancellationToken).ConfigureAwait(false);

        IReadOnlyList<SerialDeviationEntry> result = kept
            .Select(row =>
            {
                var location = locations.GetValueOrDefault(row.LocationId);
                return new SerialDeviationEntry(
                    new SerialStockDeviationDto(
                        row.ClientId,
                        row.ItemId,
                        row.ItemNumber,
                        row.ItemName,
                        row.LocationId,
                        location?.Display ?? row.LocationId.ToString(),
                        row.StockQuantity,
                        row.SerialCount,
                        row.Difference),
                    location);
            })
            .OrderBy(entry => entry.Row.ItemNumber, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Row.ItemId)
            .ThenBy(entry => entry.Row.LocationCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Row.LocationId)
            .Take(WmsAlignLimits.MaxRows)
            .ToList();
        return (result, truncated);
    }

    /// <summary>Die Orte unter den Ids, in Blöcken.</summary>
    public static async Task<Dictionary<Guid, WmsLocationCodeInfo>> LocationsAsync(
        IWmsLocationCodes codes,
        IEnumerable<Guid> locationIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WmsLocationCodeInfo>();
        foreach (var chunk in locationIds.Distinct().Chunk(WmsSerialLimits.ChunkSize))
        {
            foreach (var (id, info) in await codes.GetAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[id] = info;
            }
        }

        return result;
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
