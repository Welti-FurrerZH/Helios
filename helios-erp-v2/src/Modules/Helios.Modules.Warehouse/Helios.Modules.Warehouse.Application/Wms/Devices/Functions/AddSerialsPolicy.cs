using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Functions;

/// <summary>
/// «Hinzufügen» (WR-S12 bis WR-S15, WR-S40; <c>AddViewModel.cs:212-244</c>, <c>:285-349</c>;
/// <c>SP/usp_WMS_SD_WARE_SaveItemSerialNumber.sql:50-76</c>). Ein Scan ist eine Artikelnummer (Regeln des Lagerkunden,
/// wählt den Artikel und leert bei einem Wechsel die Liste), ein Lagerplatz (abgewiesen), eine schon erfasste Nummer
/// (abgewiesen «bereits erfasst», über alle Lagerkunden) oder eine neue Seriennummer (unverändert aufgenommen, WR-S14).
/// Der Abschluss erfasst über Teil 1 (<see cref="WmsBookingKind.Register"/>, Zustand 0) alles oder nichts: Anders als
/// Teil 1 am Arbeitsplatz (zeilenweise, WR-47) verwirft der Scanner die ganze Liste, sobald Teil 1 eine Zeile meldet.
/// </summary>
/// <remarks>
/// Berichtigt: Das Original nahm jeden Code in die Liste und meldete doppelte erst beim Speichern; ein Lagerplatz wurde
/// als Seriennummer angelegt (B-S04); die Umformung traf auch Seriennummern (B-S05). Hier wird jeder Scan sofort geprüft.
/// </remarks>
internal sealed class AddSerialsPolicy(IWmsBookingEngine engine) : IScanFunctionPolicy
{
    /// <summary>«Artikelnummer ist nicht dem ausgewählten Lagerkunden zugeordnet.» (WR-S12, <c>AddViewModel.cs:339</c>).</summary>
    public const string ItemNumberNotAtClientText = "Artikelnummer ist nicht dem ausgewählten Lagerkunden zugeordnet. Überprüfen Sie den Lagerkunden.";

    /// <inheritdoc />
    public ScanFunction Function => ScanFunction.AddSerials;

    /// <inheritdoc />
    public string Permission => WmsScannerPermissions.ForFunction(ScanFunction.AddSerials);

    /// <inheritdoc />
    public Task<ScanDecision> EvaluateAsync(ScanDraft draft, ScanClass scan, ScanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(request);
        if (draft.Function != ScanFunction.AddSerials)
        {
            return Task.FromResult(ScanDecision.Rejected(ScanRuleNames.FunctionInvalid, "Die Liste gehört nicht zu «Hinzufügen»."));
        }

        var decision = scan.Kind switch
        {
            ScanClassKind.Location => ScanDecision.Rejected(ScanRuleNames.LocationNotSerial, "Lagerplatz, keine Seriennummer."),
            ScanClassKind.ItemNumber => OnItemNumber(draft, scan),
            ScanClassKind.KnownCode when scan.CodeInfo is { } code => AlreadyRegistered(code),
            ScanClassKind.UnknownCode => OnNewSerial(draft, scan),
            ScanClassKind.Empty => ScanDecision.Rejected(ScanRuleNames.ScanEmpty, "Leerer Scan."),
            _ => ScanDecision.Rejected(ScanRuleNames.CodeUnknown, $"Code {scan.Code} unbekannt."),
        };
        return Task.FromResult(decision);
    }

    /// <inheritdoc />
    public async Task<Result<ScanCompletionDto>> CompleteAsync(ScanDraft draft, Guid bookingId, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Function != ScanFunction.AddSerials)
        {
            return Result.Fail<ScanCompletionDto>(WmsErrors.Rule(ScanRuleNames.FunctionInvalid, "Die Liste gehört nicht zu «Hinzufügen»."));
        }

        if (draft.ClientId is not { } clientId || draft.ItemId is not { } itemId)
        {
            return Result.Fail<ScanCompletionDto>(WmsErrors.Rule(ScanRuleNames.ItemRequired, "Bitte zuerst Lagerkunde und Artikel wählen."));
        }

        if (draft.Lines.Count == 0)
        {
            return Result.Fail<ScanCompletionDto>(WmsErrors.Rule(ScannerFunctionRuleNames.DraftEmpty, "Die Liste ist leer."));
        }

        var lines = draft.Lines
            .OrderBy(line => line.LineNumber)
            .Select(line => new WmsBookingLineInput(line.LineNumber, line.Code, itemId, null, 1m, null, null, null, null, null))
            .ToList();
        var booked = await engine
            .BookAsync(WmsBookingKind.Register, new WmsBookingInput(bookingId, clientId, lines, WmsBookingEngine.OriginDevice), null, userId, cancellationToken)
            .ConfigureAwait(false);
        if (booked.IsFailed)
        {
            return booked.ToResult<ScanCompletionDto>();
        }

        // WR-S27: alles oder nichts. Teil 1 erfasst zeilenweise (WR-47): Ist eine Zeile gültig, gilt der Vorgang als
        // gebucht, und die Fehler der übrigen Zeilen kommen als Warnungen (WmsBookingEngine, «warnings»). Am Gerät ist
        // jede Meldung eine Ablehnung (z. B. eine Nummer, die inzwischen anderswo erfasst wurde, auch für einen anderen
        // Artikel oder Lagerkunden): Die Liste bleibt mit «bereits erfasst» je Zeile, der Befehl verwirft das Ungespeicherte.
        var result = booked.Value;
        if (!result.Applied || result.Issues.Count > 0)
        {
            var issues = result.Issues
                .OrderBy(issue => issue.LineNumber)
                .Select(issue => FreeBookingSupport.ToIssue(draft, issue, null))
                .Select(issue => issue.Rule == WmsRuleNames.SerialExists ? issue with { Message = $"«{issue.Code}» bereits erfasst." } : issue)
                .ToList();
            return Result.Ok(new ScanCompletionDto(bookingId, false, false, 0, 0, issues));
        }

        return Result.Ok(new ScanCompletionDto(result.BookingId, true, result.WasRepeated, result.MovementIds.Count, result.SerialCount, []));
    }

    /// <summary>
    /// WR-S12: Artikelnummer des gewählten Lagerkunden. Mehrere Treffer (übernommene Doppel, WR-11): der erste Artikel
    /// mit Seriennummern nach Bezeichnung wie <c>GetClientGroupItem.sql:58-65</c>.
    /// </summary>
    private static ScanDecision OnItemNumber(ScanDraft draft, ScanClass scan)
    {
        if (draft.ClientId is not { } clientId)
        {
            return ScanDecision.Rejected(ScanRuleNames.ItemRequired, "Bitte zuerst Lagerkunde, Gruppe und Artikel wählen.");
        }

        if (scan.Items.Count == 0)
        {
            return ScanDecision.Rejected(ScanRuleNames.ItemNumberNotAtClient, ItemNumberNotAtClientText);
        }

        var item = scan.Items
            .Where(option => option.IsSerialItem)
            .OrderBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(option => option.Id)
            .FirstOrDefault();
        if (item is null)
        {
            return ScanDecision.Rejected(
                ScannerFunctionRuleNames.ItemNotSelectable,
                $"Der Artikel {scan.ItemNumber ?? scan.Items[0].Number} führt keine Seriennummern.");
        }

        draft.SelectItem(clientId, item.Id);
        return ScanDecision.ItemSelected(ScannerFunctionSupport.ItemLabel(item.Number, item.Name));
    }

    /// <summary>WR-S40: Teil 1 kennt die Nummer schon (nicht gelöscht, über alle Lagerkunden).</summary>
    private static ScanDecision AlreadyRegistered(WmsCodeInfo code) =>
        ScanDecision.Rejected(
            WmsRuleNames.SerialExists,
            code.IsSerialItem ? $"Seriennummer {code.Code} bereits erfasst." : $"«{code.Code}» ist ein Artikelcode und schon erfasst.");

    /// <summary>WR-S14: Ein Code ohne Regel ist unverändert eine neue Seriennummer des gewählten Artikels.</summary>
    private static ScanDecision OnNewSerial(ScanDraft draft, ScanClass scan)
    {
        if (draft.ItemId is not { } itemId)
        {
            return ScanDecision.Rejected(ScanRuleNames.ItemRequired, "Bitte zuerst Lagerkunde und Artikel wählen.");
        }

        var (number, rule) = SerialNumberText.Normalize(scan.Code);
        if (number is null)
        {
            var name = rule ?? WmsRuleNames.SerialNumberRequired;
            return ScanDecision.Rejected(name, SerialNumberText.Message(name));
        }

        return ScanDecision.Added(string.Empty, new ScanLinePlan(number, null, itemId, true, 1m));
    }
}
