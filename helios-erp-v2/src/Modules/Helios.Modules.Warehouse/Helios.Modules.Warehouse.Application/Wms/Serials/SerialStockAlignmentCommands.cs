using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Serials;

// Angleichung der Seriennummern an den Bestand in zwei Schritten (WR-97, C-097): Vorschau (bucht nichts, schlägt je
// Zelle vor) und Ausführung mit genau der bestätigten Auswahl. Bucht nie Bestand: keine Lagerbewegung, kein Aufruf von
// IStockBookingService. Nur Administrator.

/// <summary>Eine Seriennummer der Vorschau (Kandidat zum Ausbuchen).</summary>
/// <param name="SerialNumberId">Seriennummer.</param>
/// <param name="Number">Nummer.</param>
/// <param name="LastMovementAt">Letzte Bewegung im Journal; leer ohne Journal.</param>
/// <param name="Proposed">Vorgeschlagen (älteste letzte Bewegung zuerst).</param>
public sealed record SerialAlignCandidateDto(Guid SerialNumberId, string Number, DateTimeOffset? LastMovementAt, bool Proposed);

/// <summary>Eine Zelle der Vorschau.</summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung.</param>
/// <param name="LocationId">Fach.</param>
/// <param name="LocationCode">Platzcode bzw. Pfad.</param>
/// <param name="StockQuantity">Bestand (die Ausführung erwartet genau ihn).</param>
/// <param name="SerialCount">Seriennummern an Lager (die Ausführung erwartet genau sie).</param>
/// <param name="Action">Was die Angleichung tut.</param>
/// <param name="Count">So viele Seriennummern legt sie an bzw. bucht sie aus.</param>
/// <param name="Serials">Beim Ausbuchen alle Seriennummern der Zelle, die vorgeschlagenen zuerst markiert; sonst leer.</param>
/// <param name="Rule">Regelname des Hinweises; leer ohne Hinweis.</param>
/// <param name="Note">Hinweis (negativer Bestand, keine ganze Zahl, kein Fach, zu gross).</param>
public sealed record SerialAlignCellDto(
    Guid ClientId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    Guid LocationId,
    string LocationCode,
    decimal StockQuantity,
    int SerialCount,
    SerialAlignAction Action,
    int Count,
    IReadOnlyList<SerialAlignCandidateDto> Serials,
    string? Rule,
    string? Note);

/// <summary>Vorschau der Angleichung.</summary>
/// <param name="Cells">
/// Die Zellen dieses Aufrufs nach Artikelnummer und Platzcode: höchstens <see cref="WmsAlignLimits.MaxDeviationsPerCall"/>
/// mit Handlung, dazu die Zellen mit Hinweis ohne Handlung.
/// </param>
/// <param name="Remaining">Abweichungen mit Handlung, die erst ein weiterer Aufruf angleicht.</param>
/// <param name="Issues">Warnungen (<c>wms.align.more_remaining</c>).</param>
public sealed record SerialAlignPreviewDto(IReadOnlyList<SerialAlignCellDto> Cells, int Remaining, IReadOnlyList<WmsBookingIssue> Issues)
{
    /// <summary>Der Vorschlag als Auswahl für <see cref="AlignSerialStock"/> (alle Zellen mit Handlung, beim Ausbuchen die vorgeschlagenen).</summary>
    public IReadOnlyList<SerialAlignCellInput> ToSelection() =>
        Cells
            .Where(cell => cell.Action != SerialAlignAction.None)
            .Select(cell => new SerialAlignCellInput(
                cell.ItemId,
                cell.LocationId,
                cell.StockQuantity,
                cell.SerialCount,
                cell.Action == SerialAlignAction.Remove
                    ? cell.Serials.Where(serial => serial.Proposed).Select(serial => serial.SerialNumberId).ToList()
                    : []))
            .ToList();
}

/// <summary>Eine bestätigte Zelle der Ausführung.</summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="LocationId">Fach.</param>
/// <param name="ExpectedStock">Bestand laut Vorschau.</param>
/// <param name="ExpectedSerialCount">Seriennummern an Lager laut Vorschau.</param>
/// <param name="SerialNumberIds">Beim Ausbuchen genau die auszubuchenden Seriennummern; beim Anlegen leer.</param>
public sealed record SerialAlignCellInput(Guid ItemId, Guid LocationId, decimal ExpectedStock, int ExpectedSerialCount, IReadOnlyList<Guid> SerialNumberIds);

/// <summary>Eine angelegte bzw. ausgebuchte Seriennummer im Ergebnis (für den Druck der Etiketten).</summary>
public sealed record SerialAlignSerialDto(Guid SerialNumberId, string Number, Guid ItemId, Guid LocationId);

/// <summary>Ergebnis der Angleichung.</summary>
/// <param name="BookingId">Vorgangsschlüssel.</param>
/// <param name="Applied">Angewendet.</param>
/// <param name="WasRepeated">Wiederholung desselben Vorgangs (WR-40): das gespeicherte Ergebnis.</param>
/// <param name="Created">Neu angelegte Seriennummern (Etiketten drucken).</param>
/// <param name="Removed">Ausgebuchte Seriennummern.</param>
/// <param name="Issues">Hinweise und Warnungen.</param>
public sealed record SerialAlignResult(
    Guid BookingId,
    bool Applied,
    bool WasRepeated,
    IReadOnlyList<SerialAlignSerialDto> Created,
    IReadOnlyList<SerialAlignSerialDto> Removed,
    IReadOnlyList<WmsBookingIssue> Issues)
{
    /// <summary>Das gespeicherte Ergebnis eines Vorgangs der Art 9 (Zeilen mit Ziel = angelegt, mit Quelle = ausgebucht).</summary>
    public static SerialAlignResult Repeated(Guid bookingId, WmsBookingRecord? record)
    {
        if (record is null)
        {
            return new SerialAlignResult(bookingId, true, true, [], [], []);
        }

        var serialLines = record.Lines.Where(line => line.SerialNumberId is not null && line.SerialNumber is not null).ToList();
        return new SerialAlignResult(
            bookingId,
            true,
            true,
            serialLines.Where(line => line.TargetLocationId is not null)
                .Select(line => new SerialAlignSerialDto(line.SerialNumberId!.Value, line.SerialNumber!, line.ItemId, line.TargetLocationId!.Value))
                .ToList(),
            serialLines.Where(line => line.TargetLocationId is null && line.SourceLocationId is not null)
                .Select(line => new SerialAlignSerialDto(line.SerialNumberId!.Value, line.SerialNumber!, line.ItemId, line.SourceLocationId!.Value))
                .ToList(),
            record.Issues);
    }
}

/// <summary>Bestand und Zahl der Seriennummern an Lager je Zelle, wie sie jetzt sind.</summary>
internal sealed record SerialAlignCounts(
    IReadOnlyDictionary<SerialAlignCell, decimal> Stock,
    IReadOnlyDictionary<SerialAlignCell, int> Serials);

/// <summary>Die Seriennummern an Lager der Zellen; <c>Truncated</c> = mehr als die Grenze, die Listen sind dann unvollständig.</summary>
internal sealed record SerialAlignCandidates(
    IReadOnlyDictionary<SerialAlignCell, List<SerialAlignCandidate>> Serials,
    bool Truncated);

/// <summary>Gemeinsame Schritte von Vorschau und Ausführung.</summary>
internal static class SerialAlignSupport
{
    /// <summary>
    /// Liest Bestand und Zahl der Seriennummern an Lager der Zellen in Blöcken; gezählt wird in der Datenbank, ohne die
    /// Seriennummern selbst zu laden (Nachprüfung WN, offen 1).
    /// </summary>
    public static async Task<SerialAlignCounts> LoadCountsAsync(
        IWmsSerialAlignReader reader,
        IReadOnlyCollection<SerialAlignCell> cells,
        CancellationToken cancellationToken)
    {
        var stock = new Dictionary<SerialAlignCell, decimal>();
        var serials = new Dictionary<SerialAlignCell, int>();
        var wanted = cells.ToHashSet();
        foreach (var chunk in wanted.Chunk(WmsSerialLimits.ChunkSize))
        {
            foreach (var fact in await reader.ListStockAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                var cell = new SerialAlignCell(fact.ItemId, fact.LocationId);
                if (wanted.Contains(cell))
                {
                    stock[cell] = stock.GetValueOrDefault(cell) + fact.Quantity;
                }
            }

            foreach (var fact in await reader.CountInStockAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                var cell = new SerialAlignCell(fact.ItemId, fact.LocationId);
                if (wanted.Contains(cell))
                {
                    serials[cell] = serials.GetValueOrDefault(cell) + fact.Count;
                }
            }
        }

        return new SerialAlignCounts(stock, serials);
    }

    /// <summary>
    /// Liest die Seriennummern an Lager der Zellen in Blöcken, zusammen höchstens <paramref name="maxRows"/>; darüber
    /// bricht es ab (<c>Truncated</c>), die Zellen des angebrochenen und der folgenden Blöcke fehlen dann.
    /// </summary>
    public static async Task<SerialAlignCandidates> LoadCandidatesAsync(
        IWmsSerialAlignReader reader,
        IReadOnlyCollection<SerialAlignCell> cells,
        int maxRows,
        CancellationToken cancellationToken)
    {
        var serials = new Dictionary<SerialAlignCell, List<SerialAlignCandidate>>();
        var wanted = cells.ToHashSet();
        var read = 0;
        foreach (var chunk in wanted.Chunk(WmsSerialLimits.ChunkSize))
        {
            var left = Math.Max(maxRows - read, 0);
            var found = await reader.ListInStockAsync(chunk, left, cancellationToken).ConfigureAwait(false);
            if (found.Count > left)
            {
                return new SerialAlignCandidates(serials, true);
            }

            foreach (var candidate in found)
            {
                var cell = new SerialAlignCell(candidate.ItemId, candidate.LocationId);
                if (!wanted.Contains(cell))
                {
                    continue;
                }

                if (!serials.TryGetValue(cell, out var list))
                {
                    serials[cell] = list = [];
                }

                list.Add(candidate);
                read++;
            }
        }

        return new SerialAlignCandidates(serials, false);
    }

    /// <summary>
    /// Wie viele Seriennummern eine Zelle in einem Aufruf berührt (Anlegen: die neuen; Ausbuchen: alle des Fachs zur
    /// Auswahl). Vorschau und Ausführung zählen die Grenze <see cref="WmsAlignLimits.MaxSerialsPerCall"/> beide hiermit.
    /// </summary>
    public static int Units(SerialAlignPlan plan, int serialCount) =>
        plan.Action switch
        {
            SerialAlignAction.Create => plan.Count,
            SerialAlignAction.Remove => serialCount,
            _ => 0,
        };

    /// <summary>Warnung «es bleiben weitere Abweichungen».</summary>
    public static WmsBookingIssue MoreRemaining(int remaining, bool truncated)
    {
        var more = truncated ? $"mindestens {remaining}" : remaining.ToString(CultureInfo.InvariantCulture);
        return new WmsBookingIssue(
            0,
            WmsRuleNames.AlignMoreRemaining,
            $"Es bleiben {more} Abweichungen; bitte die Angleichung danach noch einmal ausführen.",
            true);
    }

    /// <summary>Artikel und Fach für Meldungen.</summary>
    public static string Where(SerialItemFact? item, SerialAlignCell cell, WmsLocationCodeInfo? location) =>
        $"{(item is null ? cell.ItemId.ToString() : $"{item.Number} {item.Name}".Trim())} in {location?.Display ?? cell.LocationId.ToString()}";
}

// ---------------------------------------------------------------------------
// Vorschau
// ---------------------------------------------------------------------------

/// <summary>
/// Vorschau der Angleichung an den Bestand (WR-97, C-097): je Zelle Handlung und Zahl, beim Ausbuchen alle Seriennummern
/// der Zelle mit dem Vorschlag (älteste letzte Bewegung zuerst). Bucht nichts und reserviert keine Nummern.
/// </summary>
/// <param name="ClientId">Lagerkunde; leer = alle.</param>
public sealed record PreviewSerialStockAlignment(Guid? ClientId) : IQuery<SerialAlignPreviewDto>;

/// <summary>Prüft die Form.</summary>
public sealed class PreviewSerialStockAlignmentValidator : AbstractValidator<PreviewSerialStockAlignment>
{
    /// <summary>Regeln.</summary>
    public PreviewSerialStockAlignmentValidator() =>
        RuleFor(query => query.ClientId).Must(id => id is null || id != Guid.Empty).WithMessage("Der Lagerkunde ist leer.");
}

/// <summary>
/// Liest die Abweichungen wie die Liste, plant jede Zelle (<see cref="SerialAlignRules.Plan"/>) und nimmt die Zellen
/// mit Handlung in der Reihenfolge der Liste, bis <see cref="WmsAlignLimits.MaxDeviationsPerCall"/> Zellen oder
/// <see cref="WmsAlignLimits.MaxSerialsPerCall"/> Seriennummern erreicht sind (gezählt mit <c>SerialAlignSupport.Units</c>
/// wie in der Ausführung). Ein Fach zum Ausbuchen, dessen Seriennummern nicht so vollständig gelesen werden, wie die
/// Liste sie zählt (gekürzt oder inzwischen geändert), wird zurückgestellt. Bleiben weitere, warnt
/// <c>wms.align.more_remaining</c>.
/// </summary>
public sealed class PreviewSerialStockAlignmentHandler(
    IWmsSerialDeviationReader deviations,
    IWmsLocationCodes codes,
    IWmsSerialAlignReader reader,
    ICurrentUser currentUser)
    : IQueryHandler<PreviewSerialStockAlignment, SerialAlignPreviewDto>
{
    /// <inheritdoc />
    public async Task<Result<SerialAlignPreviewDto>> Handle(PreviewSerialStockAlignment request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!WarehousePermissions.IsAdministrator(currentUser))
        {
            return Result.Fail(ForbiddenError.MissingPermission(WarehousePermissions.Administrator));
        }

        var (entries, truncated) = await SerialDeviationSupport.LoadEntriesAsync(deviations, codes, request.ClientId, cancellationToken).ConfigureAwait(false);
        var planned = entries.Select(entry => (entry.Row, Plan: SerialAlignRules.Plan(entry.Row.StockQuantity, entry.Row.SerialCount, entry.Location))).ToList();

        var taken = new HashSet<SerialAlignCell>();
        var units = 0;
        var actionable = 0;
        var full = false;
        foreach (var (row, plan) in planned.Where(pair => pair.Plan.Action != SerialAlignAction.None))
        {
            actionable++;
            var need = SerialAlignSupport.Units(plan, row.SerialCount);
            if (full || taken.Count >= WmsAlignLimits.MaxDeviationsPerCall || units + need > WmsAlignLimits.MaxSerialsPerCall)
            {
                // Reihenfolge bleibt: der nächste Aufruf beginnt mit dieser Zelle.
                full = true;
                continue;
            }

            taken.Add(new SerialAlignCell(row.ItemId, row.LocationId));
            units += need;
        }

        var removeRows = planned
            .Where(pair => pair.Plan.Action == SerialAlignAction.Remove && taken.Contains(new SerialAlignCell(pair.Row.ItemId, pair.Row.LocationId)))
            .Select(pair => pair.Row)
            .ToList();
        var candidates = await SerialAlignSupport
            .LoadCandidatesAsync(reader, removeRows.Select(row => new SerialAlignCell(row.ItemId, row.LocationId)).ToList(), WmsAlignLimits.MaxSerialsPerCall, cancellationToken)
            .ConfigureAwait(false);

        // Nachprüfung WN, offen 2: Ein Fach, dessen Seriennummern nicht vollständig gelesen sind (gekürzt) oder sich seit
        // der Liste geändert haben, gibt keinen ausführbaren Vorschlag; es folgt im nächsten Aufruf (mit Warnung).
        foreach (var row in removeRows)
        {
            var cell = new SerialAlignCell(row.ItemId, row.LocationId);
            if ((candidates.Serials.GetValueOrDefault(cell)?.Count ?? 0) != row.SerialCount)
            {
                taken.Remove(cell);
            }
        }

        var cells = new List<SerialAlignCellDto>();
        foreach (var (row, plan) in planned)
        {
            var cell = new SerialAlignCell(row.ItemId, row.LocationId);
            if (plan.Action != SerialAlignAction.None && !taken.Contains(cell))
            {
                continue;
            }

            IReadOnlyList<SerialAlignCandidateDto> serials = [];
            if (plan.Action == SerialAlignAction.Remove)
            {
                var ordered = SerialAlignRules.ProposalOrder(candidates.Serials.GetValueOrDefault(cell) ?? []);
                serials = ordered.Select((candidate, index) => new SerialAlignCandidateDto(
                        candidate.SerialNumberId,
                        candidate.Number,
                        candidate.LastMovementAt,
                        index < plan.Count))
                    .ToList();
            }

            cells.Add(new SerialAlignCellDto(
                row.ClientId,
                row.ItemId,
                row.ItemNumber,
                row.ItemName,
                row.LocationId,
                row.LocationCode,
                row.StockQuantity,
                row.SerialCount,
                plan.Action,
                plan.Count,
                serials,
                plan.Rule,
                plan.Note));
        }

        var remaining = actionable - taken.Count;
        IReadOnlyList<WmsBookingIssue> issues = remaining > 0 || truncated ? [SerialAlignSupport.MoreRemaining(remaining, truncated)] : [];
        return Result.Ok(new SerialAlignPreviewDto(cells, remaining, issues));
    }
}

// ---------------------------------------------------------------------------
// Ausführung
// ---------------------------------------------------------------------------

/// <summary>
/// Gleicht die Seriennummern an den Bestand an (WR-97, C-097), mit genau der bestätigten Auswahl der Vorschau: fehlende
/// Seriennummern neu (Nummernkreis WR-25, «an Lager» im Fach), überzählige ausgebucht (Zustand 4). Bucht keinen Bestand.
/// Hat sich eine Zelle seit der Vorschau geändert, wird nichts gebucht (<c>wms.align.changed</c>). Dieselbe
/// <paramref name="BookingId"/> noch einmal liefert das gespeicherte Ergebnis (WR-40).
/// </summary>
/// <param name="ClientId">Lagerkunde; leer = alle.</param>
/// <param name="BookingId">Vorgangsschlüssel des Aufrufers.</param>
/// <param name="Cells">Die bestätigten Zellen (höchstens <see cref="WmsAlignLimits.MaxDeviationsPerCall"/>).</param>
public sealed record AlignSerialStock(Guid? ClientId, Guid BookingId, IReadOnlyList<SerialAlignCellInput> Cells) : ICommand<SerialAlignResult>;

/// <summary>Prüft die Form.</summary>
public sealed class AlignSerialStockValidator : AbstractValidator<AlignSerialStock>
{
    /// <summary>Regeln.</summary>
    public AlignSerialStockValidator()
    {
        RuleFor(command => command.BookingId).NotEmpty();
        RuleFor(command => command.ClientId).Must(id => id is null || id != Guid.Empty).WithMessage("Der Lagerkunde ist leer.");
        RuleFor(command => command.Cells)
            .NotEmpty().WithMessage("Die Auswahl ist leer; zuerst die Vorschau laden.")
            .Must(cells => cells is null || cells.Count <= WmsAlignLimits.MaxDeviationsPerCall)
            .WithMessage($"Höchstens {WmsAlignLimits.MaxDeviationsPerCall} Abweichungen je Aufruf.");
        RuleForEach(command => command.Cells).ChildRules(cell =>
        {
            cell.RuleFor(input => input.ItemId).NotEmpty();
            cell.RuleFor(input => input.LocationId).NotEmpty();
            cell.RuleFor(input => input.ExpectedSerialCount).GreaterThanOrEqualTo(0);
            cell.RuleForEach(input => input.SerialNumberIds).NotEmpty();
        });
    }
}

/// <summary>
/// Prüft zuerst alles (Kundenartikel, Stand jeder Zelle gegen die Vorschau, Auswahl, Grenze) und ändert erst dann:
/// Ausbuchen mit <see cref="WmsBookingKind.AlignStock"/> nach Zustand 4, Anlegen mit «erfasst» und
/// <see cref="WmsBookingKind.AlignStock"/> nach Zustand 1. Ein Vorgang der Art 9 mit Herkunft 1, ohne Bewegungen und
/// ohne <c>StockBookingId</c>.
/// </summary>
/// <remarks>
/// Nachprüfung WN: Von den Fächern, in denen angelegt wird, liest die Ausführung nur Bestand und Zahl; die Seriennummern
/// selbst nur von den Fächern, aus denen ausgebucht wird, und sie zählt die Grenze wie die Vorschau (offen 1). Alles nach
/// der Prüfung des Rechts läuft in <see cref="IWmsSerialAlignGuard"/>, einer Transaktion mit Sperre je Mandant: eine
/// zweite Ausführung für dasselbe Fach liest den gespeicherten Stand der ersten (offen 3).
/// </remarks>
public sealed class AlignSerialStockHandler(
    IWmsSerialAlignReader reader,
    IWmsLocationCodes codes,
    ISerialNumberRepository serials,
    IWmsCounter counter,
    IWmsClientDirectory clients,
    IWmsBookingRepository bookings,
    IWmsSerialAlignGuard guard,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<AlignSerialStock, SerialAlignResult>
{
    /// <inheritdoc />
    public async Task<Result<SerialAlignResult>> Handle(AlignSerialStock command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!WarehousePermissions.IsAdministrator(currentUser))
        {
            return Result.Fail(ForbiddenError.MissingPermission(WarehousePermissions.Administrator));
        }

        return await guard.ExecuteAsync(token => AlignAsync(command, token), cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<SerialAlignResult>> AlignAsync(AlignSerialStock command, CancellationToken cancellationToken)
    {
        var earlier = await bookings.FindAsync(command.BookingId, cancellationToken).ConfigureAwait(false);
        if (earlier is not null)
        {
            if (earlier.Kind != WmsBookingKind.AlignStock)
            {
                return Result.Fail(WarehouseErrors.Rule(WmsBookingRuleNames.BookingIdUsed, "Die Id des Vorgangs gehört schon zu einer anderen Buchung."));
            }

            return Result.Ok(SerialAlignResult.Repeated(command.BookingId, WmsBookingRecord.TryParse(earlier.ResultJson)));
        }

        var inputs = command.Cells ?? [];
        var shape = CheckShape(inputs);
        if (shape.Count > 0)
        {
            return Result.Fail(shape);
        }

        var cells = inputs.Select(input => new SerialAlignCell(input.ItemId, input.LocationId)).ToList();
        var items = new Dictionary<Guid, SerialItemFact>();
        foreach (var chunk in cells.Select(cell => cell.ItemId).Distinct().Chunk(WmsSerialLimits.ChunkSize))
        {
            foreach (var item in await reader.GetItemsAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                items[item.ItemId] = item;
            }
        }

        var locations = await SerialDeviationSupport.LocationsAsync(codes, cells.Select(cell => cell.LocationId), cancellationToken).ConfigureAwait(false);
        var errors = new List<IError>();
        foreach (var cell in cells)
        {
            var item = items.GetValueOrDefault(cell.ItemId);
            if (item is null || !item.HasSerialNumbers || (command.ClientId is { } client && item.ClientId != client))
            {
                errors.Add(Selection($"{SerialAlignSupport.Where(item, cell, locations.GetValueOrDefault(cell.LocationId))}: kein Kundenartikel mit Seriennummern dieses Lagerkunden."));
            }
        }

        if (errors.Count > 0)
        {
            return Result.Fail(errors);
        }

        var counts = await SerialAlignSupport.LoadCountsAsync(reader, cells, cancellationToken).ConfigureAwait(false);
        var work = new List<(SerialAlignCellInput Input, SerialAlignCell Cell, SerialItemFact Item, SerialAlignPlan Plan)>();
        var units = 0;
        foreach (var (input, cell) in inputs.Zip(cells))
        {
            var item = items[cell.ItemId];
            var location = locations.GetValueOrDefault(cell.LocationId);
            var where = SerialAlignSupport.Where(item, cell, location);
            var stock = counts.Stock.GetValueOrDefault(cell);
            var count = counts.Serials.GetValueOrDefault(cell);
            if (stock != input.ExpectedStock || count != input.ExpectedSerialCount)
            {
                errors.Add(Changed(
                    $"{where}: Bestand {SerialAlignRules.Format(stock)} statt {SerialAlignRules.Format(input.ExpectedStock)}, " +
                    $"Seriennummern {count} statt {input.ExpectedSerialCount}; bitte die Vorschau neu laden."));
                continue;
            }

            var plan = SerialAlignRules.Plan(stock, count, location);
            var selected = input.SerialNumberIds ?? [];
            switch (plan.Action)
            {
                case SerialAlignAction.None:
                    errors.Add(Selection($"{where}: nichts anzugleichen. {plan.Note}".TrimEnd()));
                    continue;
                case SerialAlignAction.Create when selected.Count > 0:
                    errors.Add(Selection($"{where}: hier werden Seriennummern angelegt, nicht ausgebucht; die Auswahl muss leer sein."));
                    continue;
                case SerialAlignAction.Remove when selected.Count != plan.Count:
                    errors.Add(Selection($"{where}: genau {plan.Count} Seriennummern auswählen, nicht {selected.Count}."));
                    continue;
            }

            units += SerialAlignSupport.Units(plan, count);
            work.Add((input, cell, item, plan));
        }

        if (errors.Count > 0)
        {
            return Result.Fail(errors);
        }

        if (units > WmsAlignLimits.MaxSerialsPerCall)
        {
            return Result.Fail(Selection(
                $"Die Auswahl berührt {units} Seriennummern (neue und alle der Fächer, aus denen ausgebucht wird), höchstens " +
                $"{WmsAlignLimits.MaxSerialsPerCall} je Aufruf; bitte die Vorschau neu laden und in mehreren Aufrufen angleichen."));
        }

        // Die Seriennummern selbst nur der Fächer, aus denen ausgebucht wird (zusammen höchstens die Grenze, siehe oben).
        var removeWork = work.Where(entry => entry.Plan.Action == SerialAlignAction.Remove).ToList();
        var candidates = await SerialAlignSupport
            .LoadCandidatesAsync(reader, removeWork.Select(entry => entry.Cell).ToList(), WmsAlignLimits.MaxSerialsPerCall, cancellationToken)
            .ConfigureAwait(false);
        foreach (var (input, cell, item, _) in removeWork)
        {
            var where = SerialAlignSupport.Where(item, cell, locations.GetValueOrDefault(cell.LocationId));
            var current = candidates.Serials.GetValueOrDefault(cell) ?? [];
            if (current.Count != input.ExpectedSerialCount)
            {
                errors.Add(Changed($"{where}: Seriennummern {current.Count} statt {input.ExpectedSerialCount}; bitte die Vorschau neu laden."));
                continue;
            }

            var here = current.Select(candidate => candidate.SerialNumberId).ToHashSet();
            var missing = (input.SerialNumberIds ?? []).Where(id => !here.Contains(id)).ToList();
            if (missing.Count > 0)
            {
                errors.Add(Changed($"{where}: {missing.Count} der gewählten Seriennummern sind nicht mehr an Lager in diesem Fach; bitte die Vorschau neu laden."));
            }
        }

        if (errors.Count > 0)
        {
            return Result.Fail(errors);
        }

        var clientNumbers = new Dictionary<Guid, int>();
        var createClients = work.Where(entry => entry.Plan.Action == SerialAlignAction.Create).Select(entry => entry.Item.ClientId).Distinct().ToList();
        foreach (var chunk in createClients.Chunk(WmsSerialLimits.ChunkSize))
        {
            foreach (var client in await clients.GetManyAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                clientNumbers[client.Id] = client.Number;
            }
        }

        var unknownClient = createClients.Where(id => !clientNumbers.ContainsKey(id)).ToList();
        if (unknownClient.Count > 0)
        {
            return Result.Fail(unknownClient.Select(id => (IError)Selection($"Der Lagerkunde {id} ist unbekannt; ohne ihn gibt es keine Etikettennummer.")).ToList());
        }

        try
        {
            return Result.Ok(await ApplyAsync(command, work, clientNumbers, cancellationToken).ConfigureAwait(false));
        }
        catch (DomainException exception) when (exception is not ConcurrencyConflictException)
        {
            // Nichts wird gespeichert (die Klammer nimmt alles zurück, auch die reservierten Etikettennummern).
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }

    private async Task<SerialAlignResult> ApplyAsync(
        AlignSerialStock command,
        IReadOnlyList<(SerialAlignCellInput Input, SerialAlignCell Cell, SerialItemFact Item, SerialAlignPlan Plan)> work,
        IReadOnlyDictionary<Guid, int> clientNumbers,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var byName = WmsValues.Truncate(string.IsNullOrWhiteSpace(currentUser.UserName) ? "System" : currentUser.UserName, WmsValues.UserNameMaxLength);
        var lines = new List<WmsBookedLine>();
        var created = new List<SerialAlignSerialDto>();
        var removed = new List<SerialAlignSerialDto>();
        var issues = new List<WmsBookingIssue>();

        // Ausbuchen: genau die gewählten Seriennummern, nach Zustand 4 (Journal «Ausgang» mit dem Fach).
        var removeIds = work.Where(entry => entry.Plan.Action == SerialAlignAction.Remove)
            .SelectMany(entry => entry.Input.SerialNumberIds ?? [])
            .Select(SerialNumberId.From)
            .ToList();
        var loaded = new Dictionary<SerialNumberId, SerialNumber>();
        foreach (var chunk in removeIds.Chunk(WmsSerialLimits.ChunkSize))
        {
            foreach (var serial in await serials.GetManyAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                loaded[serial.Id] = serial;
            }
        }

        foreach (var (input, cell, item, plan) in work)
        {
            if (plan.Rule is not null && plan.Note is not null)
            {
                issues.Add(new WmsBookingIssue(0, plan.Rule, $"{item.Number} {item.Name}".Trim() + ": " + plan.Note, true));
            }

            if (plan.Action != SerialAlignAction.Remove)
            {
                continue;
            }

            var location = StorageLocationId.From(cell.LocationId);
            foreach (var id in (input.SerialNumberIds ?? []).Select(SerialNumberId.From))
            {
                if (!loaded.TryGetValue(id, out var serial) || serial.LocationId != location || !serial.IsInStock || serial.ItemId != cell.ItemId)
                {
                    throw new BusinessRuleViolationException(
                        WmsAlignRuleNames.Changed,
                        $"Die Seriennummer {serial?.Number ?? id.Value.ToString()} ist nicht mehr an Lager in diesem Fach; bitte die Vorschau neu laden.");
                }

                serial.Apply(Transition(command.BookingId, SerialState.Disposed, location), now, byName);
                serials.Update(serial);
                removed.Add(new SerialAlignSerialDto(serial.Id.Value, serial.Number, cell.ItemId, cell.LocationId));
                lines.Add(Line(lines.Count + 1, serial, cell, remove: true));
            }
        }

        // Anlegen: Nummern aus dem Nummernkreis des Lagerkunden (WR-25), «erfasst», dann an Lager im Fach.
        foreach (var (_, cell, item, plan) in work.Where(entry => entry.Plan.Action == SerialAlignAction.Create))
        {
            var location = StorageLocationId.From(cell.LocationId);
            var numbers = await ReserveAsync(clientNumbers[item.ClientId], plan.Count, cancellationToken).ConfigureAwait(false);
            foreach (var number in numbers)
            {
                var serial = SerialNumber.Register(SerialNumberId.New(), DataOrigin.Wms, SerialKind.Serial, number, cell.ItemId, WmsClientId.From(item.ClientId));
                serials.Add(serial);
                serial.Apply(new SerialTransition(WmsBookingKind.Register, SerialState.Captured, null, 1m, command.BookingId, null, null, null, null, string.Empty, WmsAlignLimits.Text), now, byName);
                serial.Apply(Transition(command.BookingId, SerialState.InStock, location), now, byName);
                created.Add(new SerialAlignSerialDto(serial.Id.Value, serial.Number, cell.ItemId, cell.LocationId));
                lines.Add(Line(lines.Count + 1, serial, cell, remove: false));
            }
        }

        var record = new WmsBookingRecord(lines.Count, lines.Count, issues, [], lines, null);
        bookings.Add(WmsBooking.Record(
            Guid.CreateVersion7(),
            command.BookingId,
            WmsBookingKind.AlignStock,
            command.ClientId is { } clientId ? WmsClientId.From(clientId) : null,
            null,
            currentUser.Id?.Value,
            WmsBookingEngine.OriginMask,
            now,
            lines.Count,
            record.ToJson()));
        return new SerialAlignResult(command.BookingId, true, false, created, removed, issues);
    }

    /// <summary>
    /// Reserviert <paramref name="count"/> freie Nummern in Blöcken zu höchstens <see cref="WmsCounterKeys.MaxSerialLabels"/>;
    /// schon belegte Nummern (z. B. von Hand vergeben) werden übersprungen.
    /// </summary>
    private async Task<IReadOnlyList<string>> ReserveAsync(int clientNumber, int count, CancellationToken cancellationToken)
    {
        var result = new List<string>(count);
        var rounds = 0;
        var maxRounds = (count / WmsCounterKeys.MaxSerialLabels) + 10;
        while (result.Count < count)
        {
            if (++rounds > maxRounds)
            {
                throw new BusinessRuleViolationException(
                    WmsRuleNames.SerialExists,
                    $"Der Nummernkreis des Lagerkunden {clientNumber} liefert nur belegte Nummern; bitte den Zähler prüfen.");
            }

            var reserved = await counter
                .ReserveSerialLabelsAsync(clientNumber, Math.Min(count - result.Count, WmsCounterKeys.MaxSerialLabels), cancellationToken)
                .ConfigureAwait(false);
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var chunk in reserved.Chunk(WmsSerialLimits.ChunkSize))
            {
                foreach (var existing in await serials.FindByNumbersAsync(DataOrigin.Wms, chunk, cancellationToken).ConfigureAwait(false))
                {
                    used.Add(existing.Number);
                }
            }

            result.AddRange(reserved.Where(number => !used.Contains(number)).Take(count - result.Count));
        }

        return result;
    }

    private static SerialTransition Transition(Guid bookingId, SerialState next, StorageLocationId location) =>
        new(WmsBookingKind.AlignStock, next, location, 1m, bookingId, null, null, null, null, string.Empty, WmsAlignLimits.Text);

    private static WmsBookedLine Line(int lineNumber, SerialNumber serial, SerialAlignCell cell, bool remove) =>
        new(lineNumber, serial.Number, serial.Id.Value, cell.ItemId, 1m, remove ? cell.LocationId : null, remove ? null : cell.LocationId, WmsAlignLimits.Text, null);

    private static List<IError> CheckShape(IReadOnlyList<SerialAlignCellInput> inputs)
    {
        var errors = new List<IError>();
        if (inputs.Count == 0)
        {
            errors.Add(Selection("Die Auswahl ist leer; zuerst die Vorschau laden."));
        }
        else if (inputs.Count > WmsAlignLimits.MaxDeviationsPerCall)
        {
            errors.Add(Selection($"Höchstens {WmsAlignLimits.MaxDeviationsPerCall} Abweichungen je Aufruf."));
        }

        if (inputs.GroupBy(input => (input.ItemId, input.LocationId)).Any(group => group.Count() > 1))
        {
            errors.Add(Selection("Eine Zelle (Kundenartikel und Fach) steht mehrfach in der Auswahl."));
        }

        var ids = inputs.SelectMany(input => input.SerialNumberIds ?? []).ToList();
        if (ids.Count != ids.Distinct().Count())
        {
            errors.Add(Selection("Eine Seriennummer steht mehrfach in der Auswahl."));
        }

        if (ids.Count > WmsAlignLimits.MaxSerialsPerCall)
        {
            errors.Add(Selection($"Höchstens {WmsAlignLimits.MaxSerialsPerCall} Seriennummern je Aufruf."));
        }

        return errors;
    }

    private static IError Selection(string message) => WarehouseErrors.Rule(WmsAlignRuleNames.Selection, message);

    private static IError Changed(string message) => WarehouseErrors.Rule(WmsAlignRuleNames.Changed, message);
}
