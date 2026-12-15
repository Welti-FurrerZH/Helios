using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Bookings;

/// <summary>Auftrag einer Buchung auf Auftrag (WR-53, WR-54); gesetzt von WA (Abschluss) und WH (Handbuchung).</summary>
/// <param name="OrderId">Helios-Auftrag.</param>
/// <param name="TaskId">Helios-Etappe.</param>
/// <param name="OrderNumber">Auftragsnummer (Text «‹Nr›-M‹Etappe›»).</param>
/// <param name="TaskNumber">Etappennummer.</param>
/// <param name="Direction">Richtung: Auslagern (<see cref="WmsBookingKind.IssueForOrder"/>) bzw. Einlagern.</param>
/// <param name="AllowOverbooking">Rest über die offene Menge auf die letzte Zeile (sonst <c>wms.line.overbooked</c>).</param>
/// <param name="AllowAdditionalItems">Kundenartikel ohne Zeile als neue Zeile (sonst <c>wms.line.not_on_task</c>).</param>
public sealed record WmsOrderBookingContext(
    Guid OrderId,
    Guid TaskId,
    int OrderNumber,
    int TaskNumber,
    WmsDirection Direction,
    bool AllowOverbooking,
    bool AllowAdditionalItems);

/// <summary>
/// Gemeinsamer Kern aller WMS-Buchungen (Entwurf «WMS-Kern» 4.5, 5, 8.6): Gerät (Teil 3), Handbuchung (WH) und
/// Abschluss auf Auftrag (WA).
/// </summary>
public interface IWmsBookingEngine
{
    /// <summary>
    /// Prüft alle Zeilen, verdichtet, ruft <see cref="IStockBookingService.BookAsync"/> und ändert erst danach
    /// Seriennummern, Journal, Tracking, Umlagerungen und (mit Auftrag) die Zeilen; schreibt <c>wms_bookings</c>;
    /// speichert NICHT (der Befehl speichert einmal, WR-40). Bei <see cref="WmsBookingResult.Applied"/> = <c>false</c>
    /// bleibt keine verfolgte Änderung und keine Zeile in <c>wms_bookings</c>; dieselbe <c>BookingId</c> lässt sich
    /// mit berichtigten Zeilen wieder verwenden.
    /// </summary>
    /// <param name="kind">Art (nicht <see cref="WmsBookingKind.AlignStock"/>).</param>
    /// <param name="input">Die Buchung.</param>
    /// <param name="order">Auftrag; Pflicht bei <see cref="WmsBookingKind.IssueForOrder"/> und <see cref="WmsBookingKind.ReceiveForOrder"/>, sonst leer.</param>
    /// <param name="userId">Buchender Benutzer.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<WmsBookingResult>> BookAsync(
        WmsBookingKind kind,
        WmsBookingInput input,
        WmsOrderBookingContext? order,
        Guid? userId,
        CancellationToken cancellationToken);

    /// <summary>Das gespeicherte Ergebnis eines Vorgangs (<c>WasRepeated</c> = <c>true</c>); <c>null</c>, wenn es ihn nicht gibt.</summary>
    Task<WmsBookingResult?> FindAsync(Guid bookingId, CancellationToken cancellationToken);
}

/// <summary>
/// Der Buchungsdienst (Paket WB). Ablauf (5): (1) Vorgang vorhanden → gespeichertes Ergebnis; (2) Seriennummern,
/// Artikelcodes, Kundenartikel, Platzcodes, Bestände der Quellen, offene Umlagerungen und Auftrag lesen; (3) Regeln
/// je Zeile (WR-41 bis WR-46, WR-53, WR-54), Fehler → Antwort ohne Änderung; (4) <see cref="IStockBookingService"/>
/// mit einer Zeile je Artikel und Fach (WR-45), lehnt er ab → Antwort ohne Änderung; (5) Seriennummern und Journal,
/// Umlagerungen, Zeilen des Auftrags, Tracking-Grundstufen (WR-T68) und Vorgang. Gespeichert wird im Befehl.
/// </summary>
/// <remarks>
/// Berichtigungen gegenüber den Prozeduren <c>usp_WMS_SD_WARE_Save*</c>: Fehler je Zeile statt stillem Verwerfen
/// (F-WK-02), unbekannter Platz abgelehnt statt Bestand ohne Fach (F-WK-03, F-WK-04), Quelle der Mengenartikel
/// angegeben oder eindeutig und Bestand geprüft (F-WK-05, F-WK-06), eine Bewegung je Artikel und Fach (F-WK-08),
/// Menge im Journal (F-WK-09), Tracking mit Auftrag (F-WK-10), alle Zeilen der Richtung abgeschlossen (F-WK-15),
/// Fremdartikel nur mit Erlaubnis (F-WK-16), Einlagern aus «unterwegs» schliesst die Umlagerung und aus «entsorgt»
/// gibt eine Warnung (F-WK-30).
/// </remarks>
public sealed class WmsBookingEngine(
    IWmsBookingRepository bookings,
    ISerialNumberRepository serials,
    IWmsRelocationRepository relocations,
    IWmsOrderRepository orders,
    IWmsItemReader items,
    IWmsLocationReader locationCodes,
    IWarehouseTreeReader trees,
    IStockRepository stock,
    IStockBookingService stockBookings,
    IStockBookingSession session,
    IWmsTrackingJournal tracking,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IWmsBookingEngine
{
    /// <summary>Herkunft «Maske» (Handbuchung).</summary>
    public const int OriginMask = 1;

    /// <summary>Herkunft «Gerät».</summary>
    public const int OriginDevice = 2;

    /// <summary>Höchstlänge von Seriennummer, Artikelcode, Platzcode und Asset-Nr. (WR-20).</summary>
    public const int MaxCodeLength = WmsValues.SerialNumberMaxLength;

    private const int Chunk = WmsBookingLimits.MaxIdsPerQuery;

    private const int ItemChunk = 200;

    /// <inheritdoc />
    public async Task<Result<WmsBookingResult>> BookAsync(
        WmsBookingKind kind,
        WmsBookingInput input,
        WmsOrderBookingContext? order,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (CheckRequest(kind, input, order) is { } invalid)
        {
            return Result.Fail<WmsBookingResult>(invalid);
        }

        // (1) WR-40: derselbe Vorgang noch einmal ändert nichts.
        if (await FindAsync(input.BookingId, cancellationToken).ConfigureAwait(false) is { } earlier)
        {
            return Result.Ok(earlier);
        }

        var mode = WmsBookingTexts.ModeOf(kind);
        if (mode is not null && await stock.BookingExistsAsync(input.BookingId, cancellationToken).ConfigureAwait(false))
        {
            // Der Buchungsweg kennt die Id schon aus einer anderen Buchung: er lieferte deren Bewegungen, und die
            // Seriennummern würden ein zweites Mal geändert.
            return Result.Fail<WmsBookingResult>(WarehouseErrors.Rule(
                WmsBookingRuleNames.BookingIdUsed,
                "Die Id des Vorgangs gehört schon zu einer anderen Lagerbuchung."));
        }

        // (2) Lesen, (3) Regeln.
        var run = new BookingRun(kind, input, order, userId, clock.UtcNow);
        await LoadAsync(run, cancellationToken).ConfigureAwait(false);
        if (CheckOrder(run) is { } wrongOrder)
        {
            return Result.Fail<WmsBookingResult>(wrongOrder);
        }

        WmsBookingPlanner.Plan(run);
        if (!run.CanApply)
        {
            return Result.Ok(Refused(input.BookingId, run.Issues));
        }

        // (4) Bestand und Bewegung über den Buchungsweg (WR-45).
        IReadOnlyList<Guid> movementIds = [];
        Guid? stockBookingId = null;
        var pieces = run.StockPieces();
        if (mode is { } bookingMode && pieces.Count > 0)
        {
            var condensed = WmsStockLineCondenser.Condense(pieces);
            if (condensed.Count > BookingLimits.MaxLines)
            {
                return Result.Ok(Refused(input.BookingId, [new WmsBookingIssue(
                    0,
                    WmsBookingRuleNames.TooManyStockLines,
                    $"Die Buchung ergibt {condensed.Count} Zeilen je Kundenartikel und Fach; höchstens {BookingLimits.MaxLines} sind möglich. Bitte aufteilen.",
                    false)]));
            }

            var request = new StockBookingRequest(
                input.BookingId,
                bookingMode,
                clock.Today,
                false,
                condensed.Select(line => line.Line).ToList(),
                null,
                SkipScopeCheck: true);
            var booked = await stockBookings
                .BookAsync(request, input.Origin == OriginMask ? StockMovementOrigin.Mask : StockMovementOrigin.Scanner, userId, cancellationToken)
                .ConfigureAwait(false);
            if (booked.IsFailed)
            {
                return Result.Fail<WmsBookingResult>(booked.Errors);
            }

            if (booked.Value.Issues.Count > 0)
            {
                return Result.Ok(Refused(input.BookingId, WmsBookingPlanner.FromStockIssues(run, booked.Value.Issues, condensed)));
            }

            movementIds = booked.Value.MovementIds;
            stockBookingId = input.BookingId;
            run.Issues.AddRange(booked.Value.Warnings.Select(text => new WmsBookingIssue(0, WmsBookingRuleNames.StockNotice, text, true)));
        }

        // (5) Eigene Änderungen, erst nach dem Buchungsweg.
        try
        {
            var result = await ApplyAsync(run, movementIds, stockBookingId, cancellationToken).ConfigureAwait(false);
            return Result.Ok(result);
        }
        catch (DomainException exception) when (exception is not ConcurrencyConflictException)
        {
            session.DiscardUnsavedChanges();
            return Result.Fail<WmsBookingResult>(WarehouseErrors.FromException(exception));
        }
    }

    /// <inheritdoc />
    public async Task<WmsBookingResult?> FindAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        if (bookingId == Guid.Empty)
        {
            return null;
        }

        var booking = await bookings.FindAsync(bookingId, cancellationToken).ConfigureAwait(false);
        if (booking is null)
        {
            return null;
        }

        return WmsBookingRecord.TryParse(booking.ResultJson) is { } record
            ? record.ToRepeatedResult(bookingId)
            : new WmsBookingResult(bookingId, true, true, 0, 0m, [], []);
    }

    // ---- Anfrage ---------------------------------------------------------------------------------

    private static Shared.Application.Errors.BusinessRuleError? CheckRequest(WmsBookingKind kind, WmsBookingInput input, WmsOrderBookingContext? order)
    {
        if (!Enum.IsDefined(kind) || kind == WmsBookingKind.AlignStock)
        {
            return WarehouseErrors.Rule(WmsBookingRuleNames.KindNotSupported, "Diese Art bucht nicht über den Buchungsdienst.");
        }

        if (input.BookingId == Guid.Empty)
        {
            return WarehouseErrors.Rule(BookingRuleNames.BookingIdRequired, "Die Buchung braucht eine Id.");
        }

        if (input.ClientId == Guid.Empty)
        {
            return WarehouseErrors.Rule(WmsRuleNames.SerialClientRequired, "Die Buchung braucht den Lagerkunden.");
        }

        if (input.Origin is not (OriginMask or OriginDevice))
        {
            return WarehouseErrors.Rule(WmsRuleNames.ValueInvalid, "Herkunft 1 (Maske) oder 2 (Gerät).");
        }

        if (input.Lines is null || input.Lines.Count is 0 or > WmsBookingLimits.MaxLines || input.Lines.Any(line => line is null))
        {
            return WarehouseErrors.Rule(
                BookingRuleNames.LinesInvalid,
                $"Eine Buchung hat 1 bis {WmsBookingLimits.MaxLines} Zeilen.");
        }

        if (input.Lines.Any(line => line.LineNumber < 1))
        {
            return WarehouseErrors.Rule(BookingRuleNames.LineNumberInvalid, "Die Zeilennummern beginnen bei 1.");
        }

        var isOrderKind = WmsBookingTexts.IsOrderKind(kind);
        if (isOrderKind != order is not null)
        {
            return WarehouseErrors.Rule(
                WmsRuleNames.OrderRequired,
                isOrderKind ? "Eine Buchung auf Auftrag braucht Auftrag und Etappe." : "Nur Aus- und Einlagern auf Auftrag tragen einen Auftrag.");
        }

        if (order is not null
            && (order.TaskId == Guid.Empty
                || order.OrderId == Guid.Empty
                || order.Direction != (kind == WmsBookingKind.IssueForOrder ? WmsDirection.Issue : WmsDirection.Receipt)))
        {
            return WarehouseErrors.Rule(WmsRuleNames.OrderRequired, "Auftrag, Etappe und Richtung passen nicht zur Art der Buchung.");
        }

        return null;
    }

    /// <summary>
    /// WR-42 («bzw. der Auftrag»): Die Etappe hat einen Lagerauftrag, er gehört zum genannten Auftrag und zum Lagerkunden
    /// des Vorgangs. Der Dienst prüft das selbst, statt sich auf die Aufrufer (WA, WH) zu verlassen: sonst hängt ein
    /// Aufrufer mit <c>AllowAdditionalItems</c> Kundenartikel als neue Zeilen an den Auftrag eines anderen Lagerkunden.
    /// </summary>
    private static Shared.Application.Errors.BusinessRuleError? CheckOrder(BookingRun run)
    {
        if (run.OrderContext is not { } context)
        {
            return null;
        }

        if (run.Order is not { } wmsOrder)
        {
            return WarehouseErrors.Rule(WmsRuleNames.TaskNotFound, "Die Etappe hat keinen Lagerauftrag.");
        }

        if (wmsOrder.OrderId != context.OrderId)
        {
            return WarehouseErrors.Rule(WmsRuleNames.OrderRequired, "Die Etappe gehört zu einem anderen Auftrag.");
        }

        return wmsOrder.ClientId.Value != run.Input.ClientId
            ? WarehouseErrors.Rule(WmsRuleNames.LineWrongClient, "Der Lagerauftrag gehört einem anderen Lagerkunden.")
            : null;
    }

    private static WmsBookingResult Refused(Guid bookingId, IReadOnlyList<WmsBookingIssue> issues) =>
        new(bookingId, false, false, 0, 0m, issues.OrderBy(issue => issue.LineNumber).ThenBy(issue => issue.IsWarning).ToList(), []);

    // ---- (2) Lesen ---------------------------------------------------------------------------------

    private async Task LoadAsync(BookingRun run, CancellationToken cancellationToken)
    {
        // Seriennummern und Artikelcodes: eine Abfrage je 500 Nummern über (tenant_id, origin, number).
        var numbers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in run.Input.Lines)
        {
            if (SerialNumberText.Normalize(line.SerialNumber).Number is { } number)
            {
                numbers.Add(number);
            }

            if (WmsValues.Clean(line.ItemCode) is { Length: > 0 } code)
            {
                numbers.Add(code);
            }
        }

        foreach (var chunk in numbers.Chunk(Chunk))
        {
            foreach (var found in await serials.FindByNumbersAsync(DataOrigin.Wms, chunk, cancellationToken).ConfigureAwait(false))
            {
                run.TakenNumbers.Add(found.Number);
                if (found.Kind != SerialKind.ItemCode)
                {
                    run.Serials.TryAdd(found.Number, found);
                }
                else if (!run.ItemCodes.TryGetValue(found.Number, out var known) || (!IsOwn(run, known) && IsOwn(run, found)))
                {
                    // Artikelcodes sind nicht eindeutig (nur Seriennummern haben einen eindeutigen Index): bei gleicher
                    // Nummer gilt der Code eines Kundenartikels des Lagerkunden des Vorgangs.
                    run.ItemCodes[found.Number] = found;
                }
            }
        }

        // Kundenartikel.
        var itemIds = run.Input.Lines
            .Select(line => line.ItemId)
            .OfType<Guid>()
            .Concat(run.Serials.Values.Select(serial => serial.ItemId))
            .Concat(run.ItemCodes.Values.Select(code => code.ItemId))
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        foreach (var chunk in itemIds.Chunk(ItemChunk))
        {
            foreach (var item in await items.GetManyAsync(chunk, WmsBookingLimits.Language, cancellationToken).ConfigureAwait(false))
            {
                run.Items.TryAdd(item.ItemId, item);
            }
        }

        // Artikelcodes der Mengenzeilen, die nur den Kundenartikel nennen (F-WK-09): einer je Artikel über (tenant_id, item_id).
        if (run.Kind != WmsBookingKind.Register)
        {
            var known = run.ItemCodes.Values.Select(code => code.ItemId).ToHashSet();
            var withoutCode = run.Input.Lines
                .Where(line => string.IsNullOrWhiteSpace(line.SerialNumber) && WmsValues.Clean(line.ItemCode).Length == 0)
                .Select(line => NonEmpty(line.ItemId))
                .OfType<Guid>()
                .Where(id => !known.Contains(id) && run.Items.TryGetValue(id, out var item) && !item.HasSerialNumbers)
                .Distinct()
                .ToList();
            var missing = new List<Guid>();
            foreach (var itemId in withoutCode)
            {
                if (await serials.FindItemCodeAsync(itemId, cancellationToken).ConfigureAwait(false) is { } code)
                {
                    run.ItemCodesByItem[itemId] = code;
                }
                else
                {
                    missing.Add(itemId);
                }
            }

            foreach (var code in run.ItemCodes.Values)
            {
                run.ItemCodesByItem.TryAdd(code.ItemId, code);
            }

            // Ohne Artikelcode (jeder in Helios neu angelegte Mengenartikel) legt ApplyAsync ihn an (WR-24). Belegt eine
            // Zeile des WMS die Artikelnummer schon, erhält der Code eine Endung (wie im Original: Nummern eindeutig).
            var candidates = missing
                .Where(id => !run.ItemCodesByItem.ContainsKey(id))
                .Select(id => WmsItemCodeNumber.Of(run.Items[id].Number, id))
                .Where(number => !run.TakenNumbers.Contains(number))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            foreach (var chunk in candidates.Chunk(Chunk))
            {
                foreach (var found in await serials.FindByNumbersAsync(DataOrigin.Wms, chunk, cancellationToken).ConfigureAwait(false))
                {
                    run.TakenNumbers.Add(found.Number);
                }
            }
        }

        // Platzcodes (WR-33): eine Abfrage über die Kürzel.
        var codes = run.Input.Lines
            .SelectMany(line => new[] { line.SourceLocationCode, line.TargetLocationCode })
            .Select(WmsValues.Clean)
            .Where(code => code.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        foreach (var chunk in codes.Chunk(Chunk))
        {
            foreach (var bin in await locationCodes.ResolveCodesAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                run.LocationCodes.TryAdd(bin.Code, bin);
            }
        }

        if (WmsBookingTexts.NeedsSource(run.Kind) || WmsBookingTexts.NeedsTarget(run.Kind))
        {
            run.Tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        }

        if (WmsBookingTexts.NeedsSource(run.Kind))
        {
            await LoadSourceStockAsync(run, cancellationToken).ConfigureAwait(false);
        }

        // Offene Umlagerungen der betroffenen Artikel (Eingang; Einlagern aus «unterwegs»).
        if (run.Kind is WmsBookingKind.RelocateIn or WmsBookingKind.Store)
        {
            var relocated = run.Serials.Values
                .Where(serial => serial.State == SerialState.InTransit)
                .Select(serial => serial.ItemId);
            if (run.Kind == WmsBookingKind.RelocateIn)
            {
                relocated = relocated.Concat(run.Input.Lines.Select(line => QuantityItemOf(run, line)).OfType<Guid>());
            }

            foreach (var itemId in relocated.Distinct())
            {
                run.OpenRelocations[itemId] = (await relocations.ListOpenAsync(itemId, cancellationToken).ConfigureAwait(false))
                    .Where(relocation => relocation.State == WmsRelocationState.Open)
                    .OrderBy(relocation => relocation.StartedAt)
                    .ThenBy(relocation => relocation.Id.Value)
                    .ToList();
            }
        }

        if (run.OrderContext is { } order)
        {
            run.Order = await orders.GetByTaskAsync(order.TaskId, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task LoadSourceStockAsync(BookingRun run, CancellationToken cancellationToken)
    {
        var bins = new HashSet<StorageLocationId>();
        var withoutSource = new HashSet<Guid>();
        foreach (var line in run.Input.Lines)
        {
            if (NonEmpty(line.SourceLocationId) is { } id)
            {
                bins.Add(StorageLocationId.From(id));
            }
            else if (WmsValues.Clean(line.SourceLocationCode) is { Length: > 0 } code)
            {
                if (run.LocationCodes.TryGetValue(code, out var bin) && bin.LocationId is { } resolved)
                {
                    bins.Add(resolved);
                }
            }
            else if (QuantityItemOf(run, line) is { } itemId)
            {
                withoutSource.Add(itemId);
            }
        }

        foreach (var serial in run.Serials.Values.Where(serial => serial.LocationId is not null))
        {
            bins.Add(serial.LocationId!.Value);
        }

        foreach (var chunk in bins.Chunk(Chunk))
        {
            foreach (var balance in await stock.ListAtAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                run.Balances[(balance.LocationId, balance.ItemId)] = balance.Quantity;
            }
        }

        // Mengenartikel ohne Quelle: das einzige Fach mit Bestand (WR-43), über (tenant_id, item_id).
        foreach (var itemId in withoutSource)
        {
            var balances = await stock.ListOfItemAsync(itemId, cancellationToken).ConfigureAwait(false);
            run.ItemBalances[itemId] = balances;
            foreach (var balance in balances)
            {
                run.Balances[(balance.LocationId, balance.ItemId)] = balance.Quantity;
            }
        }
    }

    /// <summary>Artikel einer Mengenzeile (Artikelcode oder Kundenartikel ohne Seriennummer).</summary>
    private static Guid? QuantityItemOf(BookingRun run, WmsBookingLineInput line)
    {
        if (SerialNumberText.Normalize(line.SerialNumber).Number is { } number)
        {
            return run.ItemCodes.TryGetValue(number, out var code) && !run.Serials.ContainsKey(number) ? code.ItemId : null;
        }

        if (WmsValues.Clean(line.ItemCode) is { Length: > 0 } itemCode)
        {
            return run.ItemCodes.TryGetValue(itemCode, out var code) ? code.ItemId : null;
        }

        return NonEmpty(line.ItemId);
    }

    // ---- (5) Eigene Änderungen ---------------------------------------------------------------------

    private async Task<WmsBookingResult> ApplyAsync(
        BookingRun run,
        IReadOnlyList<Guid> movementIds,
        Guid? stockBookingId,
        CancellationToken cancellationToken)
    {
        var bookingId = run.Input.BookingId;
        var byName = UserName();

        // Auftrag: zuerst die neuen Zeilen der Fremdartikel, damit ihre Stücke die Zeile tragen (WR-53).
        if (run.OrderContext is { } context && run.Order is { } order)
        {
            foreach (var (itemId, quantity) in run.AdditionalLines)
            {
                var created = order.AddLine(
                    context.TaskId,
                    new WmsLineInput(WmsItemId.From(itemId), quantity, WmsBookingPlanner.LineTypeOf(context.Direction), string.Empty, 0m, null),
                    isAdditional: true);
                run.Deliveries[created.Id.Value] = quantity;
                foreach (var line in run.Lines.Where(line => line.IsValid && line.ItemId == itemId))
                {
                    line.OrderLineId = created.Id.Value;
                }
            }
        }

        var booked = new List<WmsBookedLine>();
        var quantityRelocations = new Dictionary<(Guid Item, StorageLocationId From), decimal>();
        foreach (var line in run.Lines.Where(line => line.IsValid))
        {
            if (line.RegisterNew)
            {
                // WR-47: erfasst (Journal «erfasst») und – beim Einlagern – im selben Vorgang eingelagert.
                line.Serial = SerialNumber.Register(
                    SerialNumberId.New(),
                    DataOrigin.Wms,
                    SerialKind.Serial,
                    line.Number!,
                    line.ItemId,
                    WmsClientId.From(run.Input.ClientId));
                serials.Add(line.Serial);
                line.Serial.Apply(Transition(run, line, WmsBookingKind.Register, SerialState.Captured, null, 1m), run.Now, byName);
            }

            if (line.Serial is { } serial)
            {
                if (run.Kind != WmsBookingKind.Register)
                {
                    // Ziel bei «an Lager», sonst die Quelle (Journal des Ausgangs mit dem Fach, aus dem das Stück kam).
                    serial.Apply(Transition(run, line, run.Kind, line.NextState!.Value, line.Target ?? line.Source, 1m), run.Now, byName);
                }
            }
            else if (!line.IsSerial)
            {
                // F-WK-09, WR-91, WR-96: Mengenartikel im Journal am Artikelcode mit der Menge; fehlt der Code, entsteht
                // er im selben Vorgang (WR-24: genau einer je Mengenartikel).
                var code = line.ItemCode ?? EnsureItemCode(run, line);
                code.Apply(Transition(run, line, run.Kind, code.State, line.Target ?? line.Source, line.Quantity), run.Now, byName);
            }

            // WR-46: Ausgang legt die Umlagerung an, Eingang (und Einlagern aus «unterwegs») schliesst sie.
            if (run.Kind == WmsBookingKind.RelocateOut && line.Source is { } from)
            {
                if (line.Serial is { } moved)
                {
                    relocations.Add(WmsRelocation.Start(WmsRelocationId.New(), bookingId, line.ItemId, moved.Id, 1m, from, run.Now, run.UserId));
                }
                else
                {
                    quantityRelocations[(line.ItemId, from)] = quantityRelocations.GetValueOrDefault((line.ItemId, from)) + line.Quantity;
                }
            }

            if (line.Relocation is { State: WmsRelocationState.Open } open)
            {
                open.Close(open.OpenQuantity, bookingId, run.Now);
            }

            booked.Add(new WmsBookedLine(
                line.Input.LineNumber,
                line.Serial?.Number,
                line.Serial?.Id.Value,
                line.ItemId,
                line.Quantity,
                line.Source?.Value,
                line.Target?.Value,
                line.Text,
                line.OrderLineId));
        }

        foreach (var ((itemId, from), quantity) in quantityRelocations)
        {
            relocations.Add(WmsRelocation.Start(WmsRelocationId.New(), bookingId, itemId, null, quantity, from, run.Now, run.UserId));
        }

        if (run.Kind == WmsBookingKind.RelocateIn)
        {
            CloseQuantityRelocations(run, bookingId);
        }

        if (run.OrderContext is { } completed && run.Order is { } wmsOrder)
        {
            await CompleteOrderAsync(run, completed, wmsOrder, byName, cancellationToken).ConfigureAwait(false);
        }

        var applied = run.Lines.Where(line => line.IsValid).ToList();
        var warnings = run.Issues.Select(issue => issue with { IsWarning = true }).ToList();
        var record = new WmsBookingRecord(
            applied.Count(line => line.IsSerial),
            applied.Sum(line => line.Quantity),
            warnings,
            movementIds,
            booked,
            stockBookingId);
        var entry = WmsBooking.Record(
            Guid.CreateVersion7(),
            bookingId,
            run.Kind,
            WmsClientId.From(run.Input.ClientId),
            run.OrderContext?.TaskId,
            run.UserId,
            run.Input.Origin,
            run.Now,
            applied.Count,
            record.ToJson());
        if (stockBookingId is { } stockId)
        {
            entry.SetStockBooking(stockId);
        }

        bookings.Add(entry);
        return new WmsBookingResult(bookingId, true, false, record.SerialCount, record.Quantity, warnings, movementIds);
    }

    /// <summary>
    /// Der Artikelcode eines Mengenartikels, der noch keinen hat (in Helios neu angelegt): Nummer = Artikelnummer ohne
    /// Leerzeichen, bei belegter Nummer mit Endung (<see cref="WmsItemCodeNumber"/>); ohne Journalzeile «erfasst» (der
    /// Code hat keinen Zustand), die Buchung schreibt ihre Zeile mit der Menge daran.
    /// </summary>
    private SerialNumber EnsureItemCode(BookingRun run, PlannedLine line)
    {
        if (!run.ItemCodesByItem.TryGetValue(line.ItemId, out var code))
        {
            var number = WmsItemCodeNumber.Of(line.Item?.Number, line.ItemId);
            if (run.TakenNumbers.Contains(number))
            {
                number = WmsItemCodeNumber.WithSuffix(number, line.ItemId);
            }

            code = SerialNumber.Register(
                SerialNumberId.New(),
                DataOrigin.Wms,
                SerialKind.ItemCode,
                number,
                line.ItemId,
                WmsClientId.From(run.Input.ClientId));
            serials.Add(code);
            run.TakenNumbers.Add(code.Number);
            run.ItemCodesByItem[line.ItemId] = code;
        }

        line.ItemCode = code;
        return code;
    }

    private static bool IsOwn(BookingRun run, SerialNumber code) => code.ClientId is { } client && client.Value == run.Input.ClientId;

    private static SerialTransition Transition(
        BookingRun run,
        PlannedLine line,
        WmsBookingKind kind,
        SerialState next,
        StorageLocationId? location,
        decimal quantity) =>
        new(
            kind,
            next,
            location,
            quantity,
            run.Input.BookingId,
            line.OrderLineId,
            null,
            null,
            null,
            WmsValues.Truncate(line.Input.AssetNumber, WmsValues.ShortTextMaxLength),
            line.Text);

    /// <summary>WR-46: Eingang von Mengen schliesst die ältesten offenen Umlagerungen des Artikels zuerst.</summary>
    private static void CloseQuantityRelocations(BookingRun run, Guid bookingId)
    {
        foreach (var group in run.Lines.Where(line => line.IsValid && !line.IsSerial).GroupBy(line => line.ItemId))
        {
            var rest = group.Sum(line => line.Quantity);
            foreach (var open in run.OpenRelocations.GetValueOrDefault(group.Key, []).Where(relocation => relocation.SerialNumberId is null))
            {
                if (rest <= 0m)
                {
                    break;
                }

                if (open.State == WmsRelocationState.Open && open.OpenQuantity > 0m)
                {
                    rest -= open.Close(Math.Min(rest, open.OpenQuantity), bookingId, run.Now);
                }
            }
        }
    }

    /// <summary>
    /// WR-53, WR-54: gelieferte Mengen auf die Zeilen, alle Zeilen der Richtung 25 und Sperre frei (F-WK-15);
    /// Tracking-Grundstufe 20 bzw. 30 je Stück mit Auftrag (WR-T68, F-WK-10).
    /// </summary>
    private async Task CompleteOrderAsync(
        BookingRun run,
        WmsOrderBookingContext order,
        WmsOrder wmsOrder,
        string byName,
        CancellationToken cancellationToken)
    {
        foreach (var (lineId, quantity) in run.Deliveries.Where(delivery => delivery.Value > 0m))
        {
            wmsOrder.RecordDelivery(WmsOrderLineId.From(lineId), quantity);
        }

        wmsOrder.CompleteDirection(order.TaskId, order.Direction);

        var direction = order.Direction == WmsDirection.Issue ? TrackingDirection.Outbound : TrackingDirection.Inbound;
        var stages = run.Lines
            .Where(line => line.IsValid)
            .Select(line => new WmsBaseStageInput(
                order.OrderId,
                order.TaskId,
                line.OrderLineId,
                run.Input.ClientId,
                line.ItemId,
                line.Serial?.Id.Value,
                direction,
                line.Quantity,
                run.Now,
                run.UserId,
                byName))
            .ToList();
        if (stages.Count > 0)
        {
            await tracking.RecordBaseStagesAsync(stages, cancellationToken).ConfigureAwait(false);
        }
    }

    private string UserName() =>
        WmsValues.Truncate(string.IsNullOrWhiteSpace(currentUser.UserName) ? "System" : currentUser.UserName, WmsValues.UserNameMaxLength);

    private static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}
