using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Functions;

/// <summary>
/// Gemeinsamer Teil von «Einlagern», «Entsorgen», «Umlagern Ausgang» und «Umlagern Eingang» (Entwurf «Scanner-App»
/// 5.7 bis 5.9, WR-S41 bis WR-S43; <c>MoveInViewModel.cs:217-301</c>, <c>MoveOutViewModel.cs:166-255</c>,
/// <c>TransferOutViewModel.cs:115-183</c>, <c>TransferInViewModel.cs:162-297</c>). Jeder Scan wird sofort über Teil 1
/// geprüft (WR-S24): bekannter Code, Zustandsregel je Buchungsart (<see cref="IWmsScanLookup.CheckForPurposeAsync"/>),
/// dazu die Regel der Funktion. Der Abschluss bucht über <see cref="IWmsBookingEngine"/> (Herkunft Gerät) alles oder
/// nichts (WR-S27), je Lagerkunde der Liste ein Vorgang.
/// </summary>
/// <remarks>
/// Berichtigt: Die Prozeduren <c>usp_WMS_SD_WARE_SaveMoveIn</c>, <c>…SaveMoveOut</c>, <c>…SaveRelocateOut</c> und
/// <c>…SaveRelocateIn</c> verwarfen unpassende Zeilen still und meldeten Erfolg (B-S03); die Seiten fassten die
/// Ursachen zusammen (B-S02); «Umlagern Eingang» prüfte den Zustand nicht (<c>GetMoveInInfo.sql:69-80</c>).
/// </remarks>
internal abstract class FreeBookingPolicy(IWmsScanLookup lookup, IWmsBookingEngine engine, IWmsItemReader items) : IScanFunctionPolicy
{
    /// <inheritdoc />
    public abstract ScanFunction Function { get; }

    /// <inheritdoc />
    public string Permission => WmsScannerPermissions.ForFunction(Function);

    /// <summary>Buchungsart von Teil 1.</summary>
    protected abstract WmsBookingKind Kind { get; }

    /// <summary>Die Funktion braucht einen gescannten Platz (WR-S25: Einlagern, Umlagern Eingang).</summary>
    protected bool NeedsTarget => ScanFunctionTexts.NeedsTarget(Function);

    /// <inheritdoc />
    public async Task<ScanDecision> EvaluateAsync(ScanDraft draft, ScanClass scan, ScanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(request);
        if (draft.Function != Function || draft.TaskId is not null)
        {
            return ScanDecision.Rejected(ScanRuleNames.FunctionInvalid, $"Die Liste gehört nicht zu «{ScanFunctionTexts.Title(Function)}».");
        }

        return scan.Kind switch
        {
            ScanClassKind.Location => OnLocation(scan),
            ScanClassKind.KnownCode when scan.CodeInfo is { } code => await OnCodeAsync(draft, code, request, cancellationToken).ConfigureAwait(false),
            ScanClassKind.ItemNumber => ScanDecision.Rejected(ScanRuleNames.ItemNumberScanned, "Artikelnummer, bitte Seriennummer scannen."),
            ScanClassKind.Empty => ScanDecision.Rejected(ScanRuleNames.ScanEmpty, "Leerer Scan."),
            _ => ScanDecision.Rejected(ScanRuleNames.CodeUnknown, $"Code {scan.Code} unbekannt."),
        };
    }

    /// <inheritdoc />
    public async Task<Result<ScanCompletionDto>> CompleteAsync(ScanDraft draft, Guid bookingId, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Function != Function || draft.TaskId is not null)
        {
            return Result.Fail<ScanCompletionDto>(WmsErrors.Rule(
                ScanRuleNames.FunctionInvalid, $"Die Liste gehört nicht zu «{ScanFunctionTexts.Title(Function)}»."));
        }

        if (draft.Lines.Count == 0)
        {
            return Result.Fail<ScanCompletionDto>(WmsErrors.Rule(ScannerFunctionRuleNames.DraftEmpty, "Die Liste ist leer."));
        }

        if (NeedsTarget && draft.TargetLocationId is null)
        {
            return Result.Fail<ScanCompletionDto>(WmsErrors.Rule(ScanRuleNames.TargetRequired, "Bitte zuerst einen Lagerplatz scannen."));
        }

        // Teil 1 bucht je Vorgang einen Lagerkunden; eine freie Liste darf Artikel mehrerer Lagerkunden tragen (wie
        // heute). Je Lagerkunde ein Vorgang, in der Reihenfolge der ersten Zeile; gespeichert wird einmal.
        var summaries = await SummariesAsync(draft, cancellationToken).ConfigureAwait(false);
        var numbers = summaries.Values.ToDictionary(item => item.ItemId, item => item.Number);
        var issues = new List<ScanIssueDto>();
        foreach (var line in draft.Lines.Where(line => !summaries.ContainsKey(line.ItemId)).OrderBy(line => line.LineNumber))
        {
            issues.Add(new ScanIssueDto(line.LineNumber, line.Code, string.Empty, WmsRuleNames.ItemNotFound, "Den Kundenartikel gibt es nicht mehr."));
        }

        var groups = draft.Lines
            .Where(line => summaries.ContainsKey(line.ItemId))
            .GroupBy(line => summaries[line.ItemId].ClientId)
            .OrderBy(group => group.Min(line => line.LineNumber))
            .ToList();
        var movements = 0;
        var repeated = false;
        var warnings = new List<ScanIssueDto>();
        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            var input = new WmsBookingInput(
                FreeBookingSupport.BookingIdFor(bookingId, group.Key, index),
                group.Key,
                [.. group.OrderBy(line => line.LineNumber).Select(line => EngineLine(draft, line))],
                WmsBookingEngine.OriginDevice);
            var booked = await engine.BookAsync(Kind, input, null, userId, cancellationToken).ConfigureAwait(false);
            if (booked.IsFailed)
            {
                return booked.ToResult<ScanCompletionDto>();
            }

            var result = booked.Value;
            var errors = result.Issues.Where(issue => !issue.IsWarning).ToList();
            if (!result.Applied || errors.Count > 0)
            {
                issues.AddRange((errors.Count > 0 ? errors : result.Issues).Select(issue => FreeBookingSupport.ToIssue(draft, issue, numbers)));
                continue;
            }

            movements += result.MovementIds.Count;
            repeated |= result.WasRepeated;
            warnings.AddRange(result.Issues.Select(issue => FreeBookingSupport.ToIssue(draft, issue, numbers)));
        }

        // Alles oder nichts: Meldungen → der Befehl verwirft das Ungespeicherte, die Liste bleibt. Gebucht: Warnungen von
        // Teil 1 gehen ans Gerät (Abgleich W6).
        return issues.Count > 0
            ? Result.Ok(new ScanCompletionDto(bookingId, false, false, 0, 0, [.. issues.OrderBy(issue => issue.LineNumber)]))
            : Result.Ok(new ScanCompletionDto(bookingId, true, repeated, movements, 0, [.. warnings.OrderBy(issue => issue.LineNumber)]));
    }

    /// <summary>Ein gescannter Platz (WR-S11, WR-S15, WR-S25).</summary>
    protected virtual ScanDecision OnLocation(ScanClass scan) =>
        ScanDecision.Rejected(ScanRuleNames.LocationNotSerial, "Lagerplatz, keine Seriennummer.");

    /// <summary>
    /// WR-S42, WR-S43 Ausgang: nur Codes an einem Fach. Seriennummern tragen ihr Fach (Kern WR-43); ein Mengenartikel
    /// geht aus genau einem Fach mit Bestand: dem einzigen oder dem am Gerät gewählten (<see cref="ScanSourceChoice"/>),
    /// die Menge höchstens der Bestand dort.
    /// </summary>
    protected virtual bool TakesFromBin => false;

    /// <summary>Platz der Funktionen mit Ziel: genau ein Fach (WR-S15), sonst die Ursache von Teil 1.</summary>
    protected static ScanDecision TargetOf(ScanClass scan)
    {
        ArgumentNullException.ThrowIfNull(scan);
        if (scan.Location is { LocationId: { } locationId } location)
        {
            var code = location.Code.Length > 0 ? location.Code : scan.Code;
            return ScanDecision.TargetSet($"Lagerplatz {code}", new ScanTargetPlan(locationId, code));
        }

        var message = scan.Location?.Message is { Length: > 0 } text ? text : "Lagerplatz unbekannt.";
        return ScanDecision.Rejected(scan.Location?.Rule ?? WmsRuleNames.LocationUnknown, message);
    }


    private async Task<ScanDecision> OnCodeAsync(ScanDraft draft, WmsCodeInfo code, ScanRequest request, CancellationToken cancellationToken)
    {
        // WR-S24: Zustandsregel von Teil 1, Meldung je Ursache.
        var check = await lookup.CheckForPurposeAsync(Kind, code, null, cancellationToken).ConfigureAwait(false);
        if (!check.IsAllowed)
        {
            return ScanDecision.Rejected(check.Rule ?? WmsRuleNames.SerialState, FreeBookingSupport.Refusal(Kind, code, check));
        }

        if (code.IsSerialItem)
        {
            if (draft.HasSerial(code.Code) || draft.Lines.Any(line => line.IsSerial && line.SerialId == code.SerialId))
            {
                return ScanDecision.Duplicate($"{code.Code} bereits erfasst.");
            }

            if (TakesFromBin && code.LocationId is null)
            {
                return ScanDecision.Rejected(WmsRuleNames.SerialLocationRequired, $"{code.Code}: {FreeBookingSupport.NotInStock}");
            }

            var serial = new ScanLinePlan(code.Code, code.SerialId, code.ItemId, true, 1m);
            return check.IsWarning
                ? new ScanDecision(ScanVerdict.Added, check.Rule, check.Message, ScanConfirmation.None, null, serial)
                : ScanDecision.Added(string.Empty, serial);
        }

        // Ausgang: Quelle vor der Mengenabfrage (einziges Fach oder Rückfrage «Aus welchem Fach?», Fachwahl W6b).
        WmsItemLocationDto? bin = null;
        if (TakesFromBin)
        {
            var source = await ScanSourceChoice.ResolveAsync(lookup, code, request.SourceLocationId, cancellationToken).ConfigureAwait(false);
            if (source.Answer is { } answer)
            {
                return answer;
            }

            bin = source.Bin;
        }

        // WR-S21, WR-S22: Mengen-Code → Mengenabfrage mit der bisherigen Menge desselben Codes aus demselben Fach.
        var existing = draft.FindQuantityCode(code.Code, bin?.LocationId);
        if (request.Quantity is not { } wanted)
        {
            return ScanDecision.NeedsQuantity(FreeBookingSupport.ItemText(code), existing?.Quantity ?? 1m);
        }

        if (bin is not null && ScanSourceChoice.CheckQuantity(draft, code, bin, wanted, existing) is { } refusedQuantity)
        {
            return refusedQuantity;
        }

        return ScanDecision.Added(string.Empty, ScanSourceChoice.Line(code, wanted, bin));
    }

    /// <summary>
    /// Zeile für Teil 1: Seriennummer bzw. Artikelcode (bestimmt nur den Artikel, Kern WR-24). Quelle: das am Gerät
    /// gewählte bzw. beim Scan einzige Fach eines Mengenartikels (Fachwahl W6b), sonst ermittelt sie Teil 1 (Fach der
    /// Seriennummer bzw. einziges Fach mit Bestand, WR-43); das Ziel ist der gescannte Platz (WR-S25).
    /// </summary>
    private WmsBookingLineInput EngineLine(ScanDraft draft, ScanDraftLine line) =>
        new(
            line.LineNumber,
            line.IsSerial ? line.Code : null,
            line.ItemId,
            line.IsSerial ? null : line.Code,
            line.Quantity,
            null,
            TakesFromBin && !line.IsSerial ? line.SourceLocationId : null,
            null,
            NeedsTarget ? draft.TargetLocationId : null,
            null);

    private async Task<Dictionary<Guid, WmsItemSummary>> SummariesAsync(ScanDraft draft, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WmsItemSummary>();
        foreach (var chunk in draft.Lines.Select(line => line.ItemId).Distinct().Chunk(WmsBookingLimits.MaxIdsPerQuery))
        {
            foreach (var item in await items.GetManyAsync(chunk, FreeBookingSupport.Language, cancellationToken).ConfigureAwait(false))
            {
                if (!item.IsDeleted)
                {
                    result.TryAdd(item.ItemId, item);
                }
            }
        }

        return result;
    }
}

/// <summary>
/// «Einlagern» (WR-S41; <c>MoveInViewModel.cs:180-243</c>, <c>SP/usp_WMS_SD_WARE_SaveMoveIn.sql</c>): nur Codes, die
/// nicht an Lager sind (Teil 1: aus 0, 3, 7; aus 4 mit Warnung); Platz nach WR-S25. Abschluss →
/// <see cref="WmsBookingKind.Store"/>; Meldung der App «Einlagerung erfolgreich übermittelt».
/// </summary>
internal sealed class StoreInPolicy(IWmsScanLookup lookup, IWmsBookingEngine engine, IWmsItemReader items)
    : FreeBookingPolicy(lookup, engine, items)
{
    /// <inheritdoc />
    public override ScanFunction Function => ScanFunction.StoreIn;

    /// <inheritdoc />
    protected override WmsBookingKind Kind => WmsBookingKind.Store;

    /// <inheritdoc />
    protected override ScanDecision OnLocation(ScanClass scan) => TargetOf(scan);
}

/// <summary>
/// «Entsorgen» (WR-S42; <c>MoveOutViewModel.cs:100-255</c>, <c>SP/usp_WMS_SD_WARE_GetMoveOutInfo.sql:27-44</c>): nur
/// Codes an einem Fach, kein Platz, ohne die feste Wartezeit von 5 Sekunden (W-S07). Abschluss →
/// <see cref="WmsBookingKind.Dispose"/>; «Entsorgung erfolgreich übermittelt».
/// </summary>
internal sealed class DisposePolicy(IWmsScanLookup lookup, IWmsBookingEngine engine, IWmsItemReader items)
    : FreeBookingPolicy(lookup, engine, items)
{
    /// <inheritdoc />
    public override ScanFunction Function => ScanFunction.Dispose;

    /// <inheritdoc />
    protected override WmsBookingKind Kind => WmsBookingKind.Dispose;

    /// <inheritdoc />
    protected override bool TakesFromBin => true;
}

/// <summary>
/// «Umlagern Ausgang» (WR-S43; <c>TransferOutViewModel.cs:115-183</c>, <c>SP/usp_WMS_SD_WARE_SaveRelocateOut.sql:130-157</c>):
/// wie Entsorgen, Ergebnis Zustand 7 und eine offene Umlagerung (Kern WR-46). Abschluss →
/// <see cref="WmsBookingKind.RelocateOut"/>; «Auslagerung erfolgreich übermittelt».
/// </summary>
internal sealed class TransferOutPolicy(IWmsScanLookup lookup, IWmsBookingEngine engine, IWmsItemReader items)
    : FreeBookingPolicy(lookup, engine, items)
{
    /// <inheritdoc />
    public override ScanFunction Function => ScanFunction.TransferOut;

    /// <inheritdoc />
    protected override WmsBookingKind Kind => WmsBookingKind.RelocateOut;

    /// <inheritdoc />
    protected override bool TakesFromBin => true;
}

/// <summary>
/// «Umlagern Eingang» (WR-S43; <c>TransferInViewModel.cs:162-297</c>, <c>SP/usp_WMS_SD_WARE_SaveRelocateIn.sql:130-131</c>):
/// nur Codes in Umlagerung (Zustand 7; heute ohne Prüfung, <c>GetMoveInInfo.sql:69-80</c>), Platz nach WR-S25. Mengen
/// prüft Teil 1 beim Abschluss gegen die offene Menge (Kern WR-46). Abschluss → <see cref="WmsBookingKind.RelocateIn"/>.
/// </summary>
internal sealed class TransferInPolicy(IWmsScanLookup lookup, IWmsBookingEngine engine, IWmsItemReader items)
    : FreeBookingPolicy(lookup, engine, items)
{
    /// <inheritdoc />
    public override ScanFunction Function => ScanFunction.TransferIn;

    /// <inheritdoc />
    protected override WmsBookingKind Kind => WmsBookingKind.RelocateIn;

    /// <inheritdoc />
    protected override ScanDecision OnLocation(ScanClass scan) => TargetOf(scan);
}
