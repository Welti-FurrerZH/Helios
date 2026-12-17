using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Orders;

/// <summary>
/// Gemeinsamer Teil der Regeln «Auftrag Auslagern» und «Auftrag Einlagern» (Entwurf «Scanner-App» 4.4, 5.4, 5.5).
/// Jeder Scan prüft zuerst die eigene Annahme über Teil 1 (WR-S36; berichtigt B-S12/VF-S18: heute prüft keine Prozedur
/// die Sperre), dann Lagerkunde und Zustand des Codes über Teil 1 (WR-S24, WR-S35), dann Liste und Positionen.
/// Der Abschluss bucht über <see cref="IWmsDeviceOrders.CompleteAsync"/> (Kern WR-53, WR-54) alles oder nichts (WR-S27).
/// </summary>
internal abstract class OrderScanPolicy(
    IWmsDeviceOrders deviceOrders,
    IWmsTaskDirectory tasks,
    IWmsScanLookup lookup,
    IStockBookingSession session,
    ILogger logger)
    : IScanFunctionPolicy
{
    /// <inheritdoc />
    public abstract ScanFunction Function { get; }

    /// <inheritdoc />
    public string Permission => WmsScannerPermissions.ForFunction(Function);

    /// <summary>Richtung der Etappe.</summary>
    protected abstract WmsDirection Direction { get; }

    /// <summary>Buchungsart von Teil 1 (Zustandsregel des Codes).</summary>
    protected abstract WmsBookingKind Kind { get; }

    /// <inheritdoc />
    public async Task<ScanDecision> EvaluateAsync(ScanDraft draft, ScanClass scan, ScanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(request);
        if (draft.Function != Function || draft.TaskId is not { } taskId)
        {
            return ScanDecision.Rejected(ScanRuleNames.FunctionInvalid, "Die Liste gehört zu keiner Etappe dieser Richtung.");
        }

        var mine = await ScannerOrderSupport.EnsureOwnLockAsync(deviceOrders, taskId, Direction, draft.UserId, cancellationToken).ConfigureAwait(false);
        if (mine.IsFailed)
        {
            return ScanDecision.Rejected(ScannerOrderSupport.RuleOf(mine), mine.Errors[0].Message);
        }

        return scan.Kind switch
        {
            ScanClassKind.Location => OnLocation(scan),
            ScanClassKind.KnownCode when scan.CodeInfo is { } code => await OnCodeAsync(draft, taskId, code, request, cancellationToken).ConfigureAwait(false),
            ScanClassKind.ItemNumber => ScanDecision.Rejected(ScanRuleNames.ItemNumberScanned, "Artikelnummer, bitte Seriennummer scannen."),
            ScanClassKind.Empty => ScanDecision.Rejected(ScanRuleNames.ScanEmpty, "Leerer Scan."),
            _ => ScanDecision.Rejected(ScanRuleNames.CodeUnknown, $"Code {scan.Code} unbekannt."),
        };
    }

    /// <inheritdoc />
    public async Task<Result<ScanCompletionDto>> CompleteAsync(ScanDraft draft, Guid bookingId, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Function != Function || draft.TaskId is not { } taskId)
        {
            return Result.Fail<ScanCompletionDto>(WmsErrors.Rule(ScanRuleNames.FunctionInvalid, "Die Liste gehört zu keiner Etappe dieser Richtung."));
        }

        if (draft.Lines.Count == 0)
        {
            return Result.Fail<ScanCompletionDto>(WmsErrors.Rule(ScannerOrderRuleNames.DraftEmpty, "Die Liste ist leer."));
        }

        if (CheckBeforeCompletion(draft) is { } refused)
        {
            return Result.Fail<ScanCompletionDto>(refused);
        }

        var task = await tasks.GetTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (task is null || task.IsDeleted)
        {
            return Result.Fail<ScanCompletionDto>(ScannerOrderSupport.TaskNotFound(taskId));
        }

        // Rückfragen gegen den heutigen Stand der Positionen (die Etappe kann sich seit dem Scan geändert haben).
        var orderLines = await OpenLinesAsync(taskId, cancellationToken).ConfigureAwait(false);
        var issues = CheckItems(draft, orderLines);
        if (issues.Count > 0)
        {
            return Result.Ok(new ScanCompletionDto(bookingId, false, false, 0, 0, issues));
        }

        var input = new WmsBookingInput(
            bookingId,
            task.ClientId,
            [.. draft.Lines.OrderBy(line => line.LineNumber).Select(EngineLine)],
            WmsBookingEngine.OriginDevice);
        Result<WmsBookingResult> completed;
        try
        {
            completed = await deviceOrders
                .CompleteAsync(taskId, Direction, input, AllowOverbooking(draft), draft.Lines.Any(line => line.IsForeign), userId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            session.DiscardUnsavedChanges();
            throw;
        }

        // Abgelehnt: alles Ungespeicherte verwerfen (Kern 6.6), die Liste bleibt (WR-S27).
        if (completed.IsFailed)
        {
            session.DiscardUnsavedChanges();
            return ScannerOrderSupport.RuleOf(completed) == WmsRuleNames.TaskNotLocked
                ? Result.Fail<ScanCompletionDto>(WmsErrors.Rule(WmsRuleNames.TaskNotLocked, ScannerOrderSupport.NotMine))
                : completed.ToResult<ScanCompletionDto>();
        }

        var booked = completed.Value;
        if (!booked.Applied)
        {
            session.DiscardUnsavedChanges();
            return Result.Ok(new ScanCompletionDto(bookingId, false, false, 0, 0, Issues(draft, orderLines, booked.Issues)));
        }

        // Nur beim Auslagern: Nachmeldung als letzter Schritt; scheitert sie, gilt die Buchung (Kern WR-61).
        if (Direction == WmsDirection.Issue && !booked.WasRepeated)
        {
            await NotifyAsync(taskId, cancellationToken).ConfigureAwait(false);
        }

        // Gebucht: Meldungen von Teil 1 sind Warnungen (z. B. «Seriennummer hat kein Fach»); sie gehen ans Gerät, S1 löscht
        // die Liste trotzdem (Abgleich W6).
        return Result.Ok(new ScanCompletionDto(
            booked.BookingId, true, booked.WasRepeated, booked.MovementIds.Count, 0, Issues(draft, orderLines, booked.Issues)));
    }

    /// <summary>Ein gescannter Platz (WR-S11).</summary>
    protected abstract ScanDecision OnLocation(ScanClass scan);

    /// <summary>Ein schon gescannter Mengen-Code; <c>null</c> = die neue Menge ersetzt die bisherige (WR-S21).</summary>
    protected virtual ScanDecision? RefuseExistingCode(ScanDraftLine existing) => null;

    /// <summary>Rückfrage zu einem Scan (WR-S33, WR-S34).</summary>
    protected abstract ScanConfirmation ConfirmationFor(
        bool isSerial,
        bool onTask,
        decimal ordered,
        decimal scannedBefore,
        decimal scannedAfter,
        bool overbookingAlreadyConfirmed,
        bool foreignAlreadyConfirmed);

    /// <summary>Prüfung vor dem Abschluss (WR-S37); <c>null</c> = keine Einwände.</summary>
    protected virtual Shared.Application.Errors.BusinessRuleError? CheckBeforeCompletion(ScanDraft draft) => null;

    /// <summary>Überbuchen erlaubt (WR-S33).</summary>
    protected abstract bool AllowOverbooking(ScanDraft draft);

    /// <summary>Ein Artikel ist überbucht, ohne dass eine Zeile das Überbuchen bestätigt (nur Auslagern).</summary>
    protected abstract bool IsUnconfirmedOverbooking(decimal ordered, IReadOnlyList<ScanDraftLine> lines);

    /// <summary>Zeile des Buchungsdienstes zu einer Zeile der Liste.</summary>
    protected abstract WmsBookingLineInput EngineLine(ScanDraftLine line);

    /// <summary>Prüft der Scan eines Mengen-Codes Quelle und Bestand (nur Auslagern; WR-S24, Kern WR-43).</summary>
    protected virtual bool ChecksSourceOfQuantityCodes => false;

    /// <summary>
    /// Offene Positionen der Richtung (Stand 15 bis 21 wie <c>usp_WMS_SD_ORDE_GetOrderDetailList.sql:92</c>), ohne
    /// Fachhinweise. Auch beim Einlagern alle Positionen der Richtung, unabhängig vom Tracking: Nur die Soll-Anzeige der
    /// Liste richtet sich nach dem Tracking der Einlagerung (<c>usp_WMS_SD_ORDE_GetOrderDetailListMoveIn.sql:59-79</c>);
    /// ob ein Artikel auf der Etappe steht (WR-S34), entscheiden die Positionen wie im Kern (WR-54).
    /// </summary>
    protected async Task<IReadOnlyList<WmsTaskLineView>> OpenLinesAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var lines = await tasks.ListLinesAsync(taskId, Direction, cancellationToken).ConfigureAwait(false);
        return [.. lines.Where(line => line.State < WmsProcessingState.Completed)];
    }

    private async Task<ScanDecision> OnCodeAsync(ScanDraft draft, Guid taskId, WmsCodeInfo code, ScanRequest request, CancellationToken cancellationToken)
    {
        // WR-S24, WR-S35: Zustand und Lagerkunde der Etappe (auch beim Einlagern, B-S08).
        var check = await lookup.CheckForPurposeAsync(Kind, code, taskId, cancellationToken).ConfigureAwait(false);
        if (!check.IsAllowed)
        {
            return ScanDecision.Rejected(check.Rule ?? WmsRuleNames.SerialState, check.Message);
        }

        var orderLines = (await OpenLinesAsync(taskId, cancellationToken).ConfigureAwait(false))
            .Where(line => line.ItemId == code.ItemId)
            .ToList();
        var onTask = orderLines.Count > 0;
        var ordered = orderLines.Sum(line => line.Quantity);
        var itemLines = draft.LinesOf(code.ItemId);
        var before = draft.ScannedQuantity(code.ItemId);
        decimal quantity;
        decimal after;
        WmsItemLocationDto? plannedSource = null;
        if (code.IsSerialItem)
        {
            if (draft.HasSerial(code.Code) || draft.Lines.Any(line => line.IsSerial && line.SerialId == code.SerialId))
            {
                return ScanDecision.Duplicate($"Seriennummer {code.Code} bereits erfasst.");
            }

            quantity = 1m;
            after = before + 1m;
        }
        else
        {
            // Auslagern: Quelle schon vor der Mengenabfrage (WR-S24 beim Scan statt erst beim Abschluss; Kern WR-43): das
            // einzige Fach mit Bestand oder die Rückfrage «Aus welchem Fach?» (Fachwahl W6b, ScanSourceChoice).
            WmsItemLocationDto? source = null;
            if (ChecksSourceOfQuantityCodes)
            {
                var resolved = await ScanSourceChoice.ResolveAsync(lookup, code, request.SourceLocationId, cancellationToken).ConfigureAwait(false);
                if (resolved.Answer is { } answer)
                {
                    return answer;
                }

                source = resolved.Bin;
            }

            var existing = draft.FindQuantityCode(code.Code, source?.LocationId);
            if (existing is not null && RefuseExistingCode(existing) is { } refused)
            {
                return refused;
            }

            if (request.Quantity is not { } wanted)
            {
                return ScanDecision.NeedsQuantity($"{code.ItemNumber} {code.ItemName}".Trim(), existing?.Quantity ?? 1m);
            }

            if (!DraftLimits.IsValidQuantity(wanted))
            {
                return ScanDecision.Rejected(
                    ScanRuleNames.QuantityInvalid,
                    string.Create(CultureInfo.InvariantCulture, $"Die Menge muss eine ganze Zahl von {DraftLimits.MinQuantity:0} bis {DraftLimits.MaxQuantity:0} sein."));
            }

            quantity = wanted;
            after = before - (existing?.Quantity ?? 0m) + wanted;

            // Alle Zeilen des Artikels aus diesem Fach zusammen höchstens dessen Bestand (Kern WR-43).
            if (source is not null && ScanSourceChoice.CheckQuantity(draft, code, source, wanted, existing) is { } insufficient)
            {
                return insufficient;
            }

            plannedSource = source;
        }

        var needed = ConfirmationFor(
            code.IsSerialItem,
            onTask,
            ordered,
            before,
            after,
            itemLines.Any(line => line.OverbookingConfirmed),
            itemLines.Any(line => line.IsForeign));
        if (needed != ScanConfirmation.None && request.Confirm != needed)
        {
            return ScanDecision.NeedsConfirmation(
                needed,
                needed == ScanConfirmation.Overbooking ? ScannerOrderSupport.OverbookingQuestion : ScannerOrderSupport.ForeignQuestion,
                code.IsSerialItem ? null : quantity);
        }

        var line = new ScanLinePlan(
            code.Code,
            code.SerialId,
            code.ItemId,
            code.IsSerialItem,
            quantity,
            IsForeign: !onTask,
            OverbookingConfirmed: needed == ScanConfirmation.Overbooking,
            SourceLocationId: plannedSource?.LocationId,
            SourceCode: plannedSource?.LocationCode);
        return check.IsWarning
            ? new ScanDecision(ScanVerdict.Added, check.Rule, check.Message, ScanConfirmation.None, null, line)
            : ScanDecision.Added(string.Empty, line);
    }

    private List<ScanIssueDto> CheckItems(ScanDraft draft, IReadOnlyList<WmsTaskLineView> orderLines)
    {
        var issues = new List<ScanIssueDto>();
        foreach (var group in draft.Lines.GroupBy(line => line.ItemId).OrderBy(group => group.Min(line => line.LineNumber)))
        {
            var lines = group.OrderBy(line => line.LineNumber).ToList();
            var ordered = orderLines.Where(line => line.ItemId == group.Key).ToList();
            var number = ordered.FirstOrDefault()?.ItemNumber ?? string.Empty;
            if (ordered.Count == 0 && !lines.Exists(line => line.IsForeign))
            {
                issues.Add(new ScanIssueDto(
                    lines[0].LineNumber,
                    lines[0].Code,
                    number,
                    WmsRuleNames.LineNotOnTask,
                    "Der Artikel steht nicht (mehr) auf der Etappe; bitte die Zeilen löschen und neu scannen."));
                continue;
            }

            if (ordered.Count > 0 && IsUnconfirmedOverbooking(ordered.Sum(line => line.Quantity), lines))
            {
                issues.Add(new ScanIssueDto(
                    lines[0].LineNumber,
                    lines[0].Code,
                    number,
                    WmsRuleNames.LineOverbooked,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Von {number} sind {ScanDraftViews.FormatQuantity(ordered.Sum(line => line.Quantity))} bestellt und {ScanDraftViews.FormatQuantity(lines.Sum(line => line.Quantity))} gescannt; bitte eine Zeile löschen und neu scannen, um das Überbuchen zu bestätigen.")));
            }
        }

        return issues;
    }

    private static List<ScanIssueDto> Issues(ScanDraft draft, IReadOnlyList<WmsTaskLineView> orderLines, IReadOnlyList<WmsBookingIssue> issues)
    {
        var numbers = orderLines.GroupBy(line => line.ItemId).ToDictionary(group => group.Key, group => group.First().ItemNumber);
        return [.. issues.Select(issue =>
        {
            var line = draft.Lines.FirstOrDefault(candidate => candidate.LineNumber == issue.LineNumber);
            return new ScanIssueDto(
                issue.LineNumber,
                line?.Code ?? string.Empty,
                line is not null ? numbers.GetValueOrDefault(line.ItemId, string.Empty) : string.Empty,
                issue.Rule,
                issue.Message);
        })];
    }

    private async Task NotifyAsync(Guid taskId, CancellationToken cancellationToken)
    {
        try
        {
            var notified = await deviceOrders.NotifyTaskStatusAsync(taskId, cancellationToken).ConfigureAwait(false);
            if (notified.IsFailed)
            {
                logger.LogWarning("Nachmeldung der Etappe {TaskId} nach dem Auslagern am Scanner gescheitert; der Abgleich holt sie nach.", taskId);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Nachmeldung der Etappe {TaskId} nach dem Auslagern am Scanner gescheitert; der Abgleich holt sie nach.", taskId);
        }
    }
}

/// <summary>
/// «Auftrag Auslagern» (WR-S32 bis WR-S36; <c>OrderMoveOutViewModel.cs:300-450</c>): Codes an Lager des Lagerkunden der
/// Etappe; Mengenartikel aus dem einzigen Fach mit Bestand, bei mehreren aus dem am Gerät gewählten (Rückfrage «Aus
/// welchem Fach?», Fachwahl W6b), je höchstens dessen Bestand (beim Scan geprüft); Rückfragen «Überbuchen»
/// (Serienartikel beim ersten Scan über Soll, Mengenartikel bei jeder Erhöhung über Soll) und «Fremdartikel».
/// Abschluss → <see cref="WmsBookingKind.IssueForOrder"/>, danach die Nachmeldung.
/// </summary>
internal sealed class OrderIssuePolicy(
    IWmsDeviceOrders deviceOrders,
    IWmsTaskDirectory tasks,
    IWmsScanLookup lookup,
    IStockBookingSession session,
    ILogger<OrderIssuePolicy> logger)
    : OrderScanPolicy(deviceOrders, tasks, lookup, session, logger)
{
    /// <inheritdoc />
    public override ScanFunction Function => ScanFunction.OrderIssue;

    /// <inheritdoc />
    protected override WmsDirection Direction => WmsDirection.Issue;

    /// <inheritdoc />
    protected override WmsBookingKind Kind => WmsBookingKind.IssueForOrder;

    /// <inheritdoc />
    protected override bool ChecksSourceOfQuantityCodes => true;

    /// <inheritdoc />
    protected override ScanDecision OnLocation(ScanClass scan) =>
        ScanDecision.Rejected(ScanRuleNames.LocationNotSerial, "Lagerplatz, keine Seriennummer.");

    /// <inheritdoc />
    protected override ScanConfirmation ConfirmationFor(
        bool isSerial,
        bool onTask,
        decimal ordered,
        decimal scannedBefore,
        decimal scannedAfter,
        bool overbookingAlreadyConfirmed,
        bool foreignAlreadyConfirmed) =>
        OrderLineRules.NeedsConfirmation(isSerial, onTask, ordered, scannedBefore, scannedAfter, overbookingAlreadyConfirmed, foreignAlreadyConfirmed);

    /// <inheritdoc />
    protected override bool AllowOverbooking(ScanDraft draft) => draft.Lines.Any(line => line.OverbookingConfirmed);

    /// <inheritdoc />
    protected override bool IsUnconfirmedOverbooking(decimal ordered, IReadOnlyList<ScanDraftLine> lines) =>
        lines.Sum(line => line.Quantity) > ordered && !lines.Any(line => line.OverbookingConfirmed);

    /// <inheritdoc />
    /// <remarks>
    /// Quelle: das Fach der Seriennummer bzw. das beim Scan gewählte oder einzige Fach des Mengenartikels (Fachwahl W6b);
    /// eine Zeile ohne Quelle nimmt Teil 1 aus dem einzigen Fach mit Bestand (Kern WR-43). Der Code bestimmt nie den Ort
    /// (WR-24).
    /// </remarks>
    protected override WmsBookingLineInput EngineLine(ScanDraftLine line) =>
        new(
            line.LineNumber,
            line.IsSerial ? line.Code : null,
            line.ItemId,
            line.IsSerial ? null : line.Code,
            line.Quantity,
            null,
            line.IsSerial ? null : line.SourceLocationId,
            null,
            null,
            null);
}

/// <summary>
/// «Auftrag Einlagern» (WR-S34 bis WR-S37; <c>OrderMoveInViewModel.cs:280-370</c>): erst nach «Annehmen» (B-S08), Codes
/// des Lagerkunden der Etappe (WR-S35, heute ohne Prüfung), Rückfrage «Fremdartikel» (B-S11). Ohne Rückfrage
/// «Überbuchen» wie heute. Code 128 setzt den Platz; «Zwischenspeichern» ordnet die offenen Zeilen dem Platz zu; der
/// Abschluss verlangt, dass keine Zeile offen ist (B-S13: heute gehen sie still verloren, VF-S08).
/// </summary>
internal sealed class OrderReceiptPolicy(
    IWmsDeviceOrders deviceOrders,
    IWmsTaskDirectory tasks,
    IWmsScanLookup lookup,
    IStockBookingSession session,
    ILogger<OrderReceiptPolicy> logger)
    : OrderScanPolicy(deviceOrders, tasks, lookup, session, logger)
{
    /// <inheritdoc />
    public override ScanFunction Function => ScanFunction.OrderReceipt;

    /// <inheritdoc />
    protected override WmsDirection Direction => WmsDirection.Receipt;

    /// <inheritdoc />
    protected override WmsBookingKind Kind => WmsBookingKind.ReceiveForOrder;

    /// <summary>«n Zeilen ohne Lagerplatz – …» (WR-S37).</summary>
    public static string WithoutTarget(int count) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{count} {(count == 1 ? "Zeile" : "Zeilen")} ohne Lagerplatz – bitte Platz scannen und zwischenspeichern oder löschen");

    /// <inheritdoc />
    protected override ScanDecision OnLocation(ScanClass scan)
    {
        // WR-S15: Der Platz muss genau ein Fach treffen (heute ohne Prüfung, VF-S06); sonst die Ursache von Teil 1.
        if (scan.Location is { LocationId: { } locationId } location)
        {
            var code = location.Code.Length > 0 ? location.Code : scan.Code;
            return ScanDecision.TargetSet($"Lagerplatz {code}", new ScanTargetPlan(locationId, code));
        }

        var message = scan.Location?.Message is { Length: > 0 } text ? text : "Lagerplatz unbekannt.";
        return ScanDecision.Rejected(scan.Location?.Rule ?? WmsRuleNames.LocationUnknown, message);
    }

    /// <inheritdoc />
    protected override ScanDecision? RefuseExistingCode(ScanDraftLine existing) =>
        existing.IsCommitted
            ? ScanDecision.Rejected(
                ScannerOrderRuleNames.CodeCommitted,
                $"Code {existing.Code} ist schon zwischengespeichert (Platz {existing.TargetCode}); bitte die Zeile löschen und neu scannen.")
            : null;

    /// <inheritdoc />
    protected override ScanConfirmation ConfirmationFor(
        bool isSerial,
        bool onTask,
        decimal ordered,
        decimal scannedBefore,
        decimal scannedAfter,
        bool overbookingAlreadyConfirmed,
        bool foreignAlreadyConfirmed) =>
        onTask || foreignAlreadyConfirmed ? ScanConfirmation.None : ScanConfirmation.ForeignItem;

    /// <inheritdoc />
    protected override Shared.Application.Errors.BusinessRuleError? CheckBeforeCompletion(ScanDraft draft)
    {
        if (draft.UncommittedCount > 0)
        {
            return WmsErrors.Rule(ScanRuleNames.TargetRequired, WithoutTarget(draft.UncommittedCount));
        }

        return draft.Lines.Any(line => line.IsCommitted)
            ? null
            : WmsErrors.Rule(ScanRuleNames.TargetRequired, "Bitte zuerst einen Lagerplatz scannen und zwischenspeichern.");
    }

    /// <inheritdoc />
    protected override bool AllowOverbooking(ScanDraft draft) => true;

    /// <inheritdoc />
    protected override bool IsUnconfirmedOverbooking(decimal ordered, IReadOnlyList<ScanDraftLine> lines) => false;

    /// <inheritdoc />
    protected override WmsBookingLineInput EngineLine(ScanDraftLine line) =>
        new(
            line.LineNumber,
            line.IsSerial ? line.Code : null,
            line.ItemId,
            line.IsSerial ? null : line.Code,
            line.Quantity,
            null,
            null,
            null,
            line.TargetLocationId,
            null);
}
