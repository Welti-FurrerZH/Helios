using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Bookings;

/// <summary>Eine Zeile des Aufrufers mit allem, was die Prüfung über sie weiss (Schritt 3 des Ablaufs).</summary>
internal sealed class PlannedLine(WmsBookingLineInput input)
{
    public WmsBookingLineInput Input { get; } = input;

    /// <summary>Ohne Fehler.</summary>
    public bool IsValid { get; set; } = true;

    /// <summary>Vorhandene Seriennummer (Art 1); bei <see cref="RegisterNew"/> die neu erfasste.</summary>
    public SerialNumber? Serial { get; set; }

    /// <summary>Artikelcode (Art 2) einer Mengenzeile (Journal mit Menge, F-WK-09).</summary>
    public SerialNumber? ItemCode { get; set; }

    /// <summary>Seriennummer ohne Leerzeichen (WR-20).</summary>
    public string? Number { get; set; }

    /// <summary>Unbekannte Nummer, die im selben Vorgang erfasst wird (WR-47).</summary>
    public bool RegisterNew { get; set; }

    /// <summary>Zeile mit Seriennummer (Menge 1).</summary>
    public bool IsSerial { get; set; }

    public Guid ItemId { get; set; }

    public WmsItemSummary? Item { get; set; }

    public decimal Quantity { get; set; }

    public SerialState? NextState { get; set; }

    public StorageLocationId? Source { get; set; }

    public StorageLocationId? Target { get; set; }

    /// <summary>Die Zeile ändert Bestand (eine Zeile an den Buchungsweg).</summary>
    public bool TouchesStock { get; set; }

    /// <summary>Text der Bewegung und <c>Remarks</c> des Journals (WR-45).</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Offene Umlagerung der Seriennummer, die der Eingang schliesst (WR-46, F-WK-30).</summary>
    public WmsRelocation? Relocation { get; set; }

    /// <summary>Kundenartikel-Zeile (Buchung auf Auftrag).</summary>
    public Guid? OrderLineId { get; set; }
}

/// <summary>Stand einer Buchung zwischen Lesen, Prüfen und Ändern.</summary>
internal sealed class BookingRun(WmsBookingKind kind, WmsBookingInput input, WmsOrderBookingContext? order, Guid? userId, DateTimeOffset now)
{
    public WmsBookingKind Kind { get; } = kind;

    public WmsBookingInput Input { get; } = input;

    public WmsOrderBookingContext? OrderContext { get; } = order;

    public Guid? UserId { get; } = userId;

    public DateTimeOffset Now { get; } = now;

    public Dictionary<string, SerialNumber> Serials { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, SerialNumber> ItemCodes { get; } = new(StringComparer.Ordinal);

    /// <summary>Artikelcode je Kundenartikel der Mengenzeilen ohne Code (Journal mit Menge, F-WK-09).</summary>
    public Dictionary<Guid, SerialNumber> ItemCodesByItem { get; } = [];

    /// <summary>Nummern, die im WMS schon belegt sind (gelesen bzw. in diesem Vorgang angelegt); für neue Artikelcodes.</summary>
    public HashSet<string> TakenNumbers { get; } = new(StringComparer.Ordinal);

    public Dictionary<Guid, WmsItemSummary> Items { get; } = [];

    public Dictionary<string, WmsBinRef> LocationCodes { get; } = new(StringComparer.Ordinal);

    public LocationTree? Tree { get; set; }

    public Dictionary<(StorageLocationId Location, Guid Item), decimal> Balances { get; } = [];

    public Dictionary<Guid, IReadOnlyList<StockBalance>> ItemBalances { get; } = [];

    public Dictionary<Guid, List<WmsRelocation>> OpenRelocations { get; } = [];

    public WmsOrder? Order { get; set; }

    public List<PlannedLine> Lines { get; } = [];

    public List<WmsBookingIssue> Issues { get; } = [];

    /// <summary>Gelieferte Menge je vorhandener Kundenartikel-Zeile (WR-53).</summary>
    public Dictionary<Guid, decimal> Deliveries { get; } = [];

    /// <summary>Neue Zeile je Fremdartikel mit der gebuchten Menge (WR-53, <c>AllowAdditionalItems</c>).</summary>
    public Dictionary<Guid, decimal> AdditionalLines { get; } = [];

    /// <summary>
    /// Buchbar: ohne Fehler; beim Erfassen (zeilenweise, WR-47) genügt eine gültige Zeile, die Fehler der übrigen
    /// werden zu Warnungen.
    /// </summary>
    public bool CanApply =>
        Kind == WmsBookingKind.Register
            ? Lines.Any(line => line.IsValid)
            : Issues.TrueForAll(issue => issue.IsWarning);

    public void Error(PlannedLine line, string rule, string message)
    {
        line.IsValid = false;
        Issues.Add(new WmsBookingIssue(line.Input.LineNumber, rule, WmsBookingTexts.Prefix(line.Input.LineNumber, line.Number) + message, false));
    }

    public void Warn(PlannedLine line, string rule, string message) =>
        Issues.Add(new WmsBookingIssue(line.Input.LineNumber, rule, WmsBookingTexts.Prefix(line.Input.LineNumber, line.Number) + message, true));

    /// <summary>Die Stücke an den Buchungsweg (nur gültige Zeilen, die Bestand ändern).</summary>
    public IReadOnlyList<WmsStockPiece> StockPieces() =>
        Lines
            .Where(line => line.IsValid && line.TouchesStock)
            .Select(line => new WmsStockPiece(line.Input.LineNumber, line.ItemId, line.Quantity, line.Source?.Value, line.Target?.Value, line.Text))
            .ToList();

    /// <summary>Pfad eines Orts für Meldungen.</summary>
    public string PathOf(StorageLocationId id) => Tree?.Find(id) is not null ? Tree.PathOf(id) : id.Value.ToString();
}

/// <summary>Regeln je Zeile und über alle Zeilen (WR-41 bis WR-46, WR-53, WR-54); ändert nichts.</summary>
internal static class WmsBookingPlanner
{
    public static void Plan(BookingRun run)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var defaultText = WmsBookingTexts.For(run.Kind, run.OrderContext?.OrderNumber ?? 0, run.OrderContext?.TaskNumber ?? 0);
        foreach (var input in run.Input.Lines)
        {
            var line = new PlannedLine(input)
            {
                Text = WmsValues.Clean(input.Description) is { Length: > 0 } description ? description : defaultText,
            };
            run.Lines.Add(line);
            if (!ResolveItem(run, line, seen))
            {
                continue;
            }

            CheckState(run, line);
            if (WmsBookingTexts.NeedsSource(run.Kind))
            {
                ResolveSource(run, line);
            }

            if (WmsBookingTexts.NeedsTarget(run.Kind))
            {
                ResolveTarget(run, line);
            }

            if (run.Kind is WmsBookingKind.Store or WmsBookingKind.RelocateIn
                && line.Serial is { State: SerialState.InTransit } transit)
            {
                line.Relocation = run.OpenRelocations.GetValueOrDefault(transit.ItemId, [])
                    .Find(relocation => relocation.SerialNumberId == transit.Id);
            }

            if (run.Kind == WmsBookingKind.IssueForOrder
                && line.Item is { HasAssetNumber: true }
                && WmsValues.Clean(input.AssetNumber).Length == 0)
            {
                run.Warn(line, WmsRuleNames.SerialAssetMissing, "Der Kundenartikel führt eine Asset-Nr.; sie fehlt (WR-27).");
            }
        }

        CheckSourceStock(run);
        CheckOpenRelocations(run);
        AllocateOrder(run);
    }

    /// <summary>Auftragsart einer neuen Zeile für Fremdartikel.</summary>
    public static int LineTypeOf(WmsDirection direction) => direction == WmsDirection.Issue ? WmsLineTypes.Issue : WmsLineTypes.Receipt;

    /// <summary>Meldungen des Buchungswegs je verdichteter Zeile auf die Zeilen des Aufrufers.</summary>
    public static IReadOnlyList<WmsBookingIssue> FromStockIssues(
        BookingRun run,
        IReadOnlyList<BookingIssue> issues,
        IReadOnlyList<WmsCondensedLine> condensed)
    {
        ArgumentNullException.ThrowIfNull(run);
        return issues
            .Select(issue =>
            {
                var lines = issue.LineNumber >= 1 && issue.LineNumber <= condensed.Count ? condensed[issue.LineNumber - 1].InputLines : [];
                var first = lines.Count > 0 ? lines[0] : 0;
                var suffix = lines.Count > 1 ? $" (Zeilen {string.Join(", ", lines)})" : string.Empty;
                return new WmsBookingIssue(first, issue.Rule, issue.Message + suffix, false);
            })
            .ToList();
    }

    // ---- je Zeile ------------------------------------------------------------------------------

    /// <summary>Seriennummer, Artikelcode bzw. Kundenartikel und Lagerkunde (WR-42, WR-24).</summary>
    private static bool ResolveItem(BookingRun run, PlannedLine line, HashSet<string> seen)
    {
        var input = line.Input;
        var givenItem = input.ItemId is { } id && id != Guid.Empty ? id : (Guid?)null;
        if (!string.IsNullOrWhiteSpace(input.SerialNumber))
        {
            var (number, rule) = SerialNumberText.Normalize(input.SerialNumber);
            if (number is null)
            {
                run.Error(line, rule ?? WmsRuleNames.SerialNumberRequired, SerialNumberText.Message(rule ?? WmsRuleNames.SerialNumberRequired));
                return false;
            }

            line.Number = number;
            if (run.Serials.TryGetValue(number, out var serial))
            {
                if (run.Kind == WmsBookingKind.Register)
                {
                    run.Error(line, WmsRuleNames.SerialExists, "Die Seriennummer ist schon erfasst.");
                    return false;
                }

                line.Serial = serial;
                line.IsSerial = true;
                line.ItemId = serial.ItemId;
                line.Quantity = 1m;
                if (givenItem is { } item && item != serial.ItemId)
                {
                    run.Error(line, WmsRuleNames.SerialWrongItem, "Die Seriennummer gehört zu einem anderen Kundenartikel.");
                    return false;
                }

                if (serial.ClientId is { } client && client.Value != run.Input.ClientId)
                {
                    run.Error(line, WmsRuleNames.SerialWrongClient, "Die Seriennummer gehört einem anderen Lagerkunden.");
                    return false;
                }
            }
            else if (run.Kind != WmsBookingKind.Register && run.ItemCodes.TryGetValue(number, out var code))
            {
                // Ein Artikelcode im Feld der Seriennummer: Mengenartikel (WR-24).
                line.Number = null;
                line.ItemCode = code;
                line.ItemId = code.ItemId;
                line.Quantity = input.Quantity;
                if (givenItem is { } item && item != code.ItemId)
                {
                    run.Error(line, WmsRuleNames.SerialWrongItem, "Der Artikelcode gehört zu einem anderen Kundenartikel.");
                    return false;
                }
            }
            else if (run.Kind == WmsBookingKind.Register || (run.Kind == WmsBookingKind.Store && run.Input.RegisterMissingSerials))
            {
                if (givenItem is not { } item)
                {
                    run.Error(line, WmsRuleNames.SerialItemRequired, "Eine neue Seriennummer braucht den Kundenartikel.");
                    return false;
                }

                line.RegisterNew = true;
                line.IsSerial = true;
                line.ItemId = item;
                line.Quantity = 1m;
            }
            else
            {
                run.Error(line, WmsRuleNames.SerialUnknown, "Die Seriennummer ist nicht erfasst.");
                return false;
            }

            if (line.IsSerial && !seen.Add(number))
            {
                run.Error(line, WmsBookingRuleNames.SerialDuplicate, "Die Seriennummer steht mehrfach in der Buchung.");
                return false;
            }
        }
        else if (WmsValues.Clean(input.ItemCode) is { Length: > 0 } itemCode)
        {
            if (!run.ItemCodes.TryGetValue(itemCode, out var code))
            {
                run.Error(line, WmsBookingRuleNames.ItemCodeUnknown, $"Der Artikelcode «{itemCode}» ist nicht bekannt.");
                return false;
            }

            line.ItemCode = code;
            line.ItemId = code.ItemId;
            line.Quantity = input.Quantity;
            if (givenItem is { } item && item != code.ItemId)
            {
                run.Error(line, WmsRuleNames.SerialWrongItem, "Der Artikelcode gehört zu einem anderen Kundenartikel.");
                return false;
            }
        }
        else if (givenItem is { } item)
        {
            line.ItemId = item;
            line.ItemCode = run.ItemCodesByItem.GetValueOrDefault(item);
            line.Quantity = input.Quantity;
        }
        else
        {
            run.Error(line, WmsBookingRuleNames.LineEmpty, "Die Zeile braucht eine Seriennummer, einen Artikelcode oder einen Kundenartikel.");
            return false;
        }

        if (!run.Items.TryGetValue(line.ItemId, out var summary))
        {
            run.Error(line, WmsRuleNames.ItemNotFound, "Der Kundenartikel ist nicht bekannt.");
            return false;
        }

        line.Item = summary;
        if (summary.ClientId != run.Input.ClientId)
        {
            run.Error(line, WmsRuleNames.SerialWrongClient, $"Der Kundenartikel {summary.Number} gehört einem anderen Lagerkunden.");
            return false;
        }

        if (line.RegisterNew && !summary.HasSerialNumbers)
        {
            run.Error(line, WmsRuleNames.SerialItemRequired, $"Der Kundenartikel {summary.Number} führt keine Seriennummern.");
            return false;
        }

        if (line.IsSerial)
        {
            return true;
        }

        if (run.Kind == WmsBookingKind.Register)
        {
            run.Error(line, WmsBookingRuleNames.SerialRequired, "Erfasst werden nur Seriennummern.");
            return false;
        }

        if (summary.HasSerialNumbers)
        {
            // WR-23: Bestand eines Artikels mit Seriennummern ändert sich nur mit seinen Seriennummern.
            run.Error(line, WmsBookingRuleNames.SerialRequired, $"Der Kundenartikel {summary.Number} führt Seriennummern; bitte die Seriennummern buchen.");
            return false;
        }

        if (!WarehouseValues.IsPositiveQuantity(line.Quantity))
        {
            run.Error(line, WmsRuleNames.QuantityInvalid, "Die Menge muss grösser als 0 sein und darf höchstens zwei Nachkommastellen haben.");
            return false;
        }

        return true;
    }

    /// <summary>WR-21: Zustand danach; unzulässig → Fehler mit Zustand, aus «entsorgt» → Warnung.</summary>
    private static void CheckState(BookingRun run, PlannedLine line)
    {
        if (!line.IsSerial)
        {
            return;
        }

        if (run.Kind == WmsBookingKind.Register)
        {
            line.NextState = SerialState.Captured;
            return;
        }

        var current = line.Serial?.State ?? SerialState.Captured;
        var (next, rule, warn) = SerialStateRules.Next(current, run.Kind);
        if (next is null)
        {
            run.Error(
                line,
                rule ?? WmsRuleNames.SerialState,
                $"Die Seriennummer ist im Zustand «{SerialStateRules.Text(current, WmsBookingLimits.Language)}» und lässt «{WmsBookingTexts.For(run.Kind)}» nicht zu.");
            return;
        }

        line.NextState = next;
        if (warn)
        {
            run.Warn(line, rule ?? WmsRuleNames.SerialWasDisposed, "Die Seriennummer war entsorgt.");
        }
    }

    /// <summary>WR-43: Quelle der Seriennummer ist ihr Fach; Mengenartikel mit Quelle oder dem einzigen Fach mit Bestand.</summary>
    private static void ResolveSource(BookingRun run, PlannedLine line)
    {
        if (!line.IsValid)
        {
            return;
        }

        var given = ResolveBin(run, line, line.Input.SourceLocationId, line.Input.SourceLocationCode, "Quelle");
        if (!line.IsValid)
        {
            return;
        }

        if (line.IsSerial)
        {
            var serial = line.Serial;
            if (serial is { IsInStock: true, LocationId: { } bin })
            {
                if (given is { } place && place != bin)
                {
                    run.Error(line, WmsRuleNames.SerialNotAtSource, $"Die Seriennummer liegt in «{run.PathOf(bin)}», nicht in «{run.PathOf(place)}».");
                    return;
                }

                line.Source = bin;
                line.TouchesStock = true;
                return;
            }

            if (serial is { IsInStock: true })
            {
                // Altdaten: an Lager ohne Fach. Umlagern (auch der Ausgang, der das Herkunftsfach festhält) braucht
                // das Fach; Entsorgen und Auslagern ändern nur die Seriennummer.
                if (run.Kind is WmsBookingKind.Relocate or WmsBookingKind.RelocateOut)
                {
                    run.Error(line, WmsRuleNames.SerialLocationRequired, "Die Seriennummer hat kein Fach; bitte zuerst einlagern.");
                }
                else
                {
                    run.Warn(line, WmsRuleNames.SerialLocationRequired, "Die Seriennummer hat kein Fach; der Bestand bleibt unverändert.");
                }

                return;
            }

            if (given is { } other)
            {
                run.Error(line, WmsRuleNames.SerialNotAtSource, $"Die Seriennummer liegt nicht in «{run.PathOf(other)}».");
            }

            return;
        }

        if (given is { } source)
        {
            line.Source = source;
            line.TouchesStock = true;
            return;
        }

        var bins = run.ItemBalances.GetValueOrDefault(line.ItemId, [])
            .Where(balance => balance.Quantity > 0m && IsBin(run, balance.LocationId))
            .Select(balance => balance.LocationId)
            .Distinct()
            .ToList();
        if (bins.Count == 1)
        {
            line.Source = bins[0];
            line.TouchesStock = true;
            return;
        }

        run.Error(
            line,
            WmsRuleNames.SourceRequired,
            bins.Count == 0
                ? "Der Kundenartikel hat keinen Bestand in einem Fach."
                : "Der Kundenartikel liegt in mehreren Fächern; bitte das Quellfach angeben.");
    }

    /// <summary>WR-44: Ziel über Platzcode oder Id; Fach (Art 4), eingelagert, nicht gelöscht, in einem Lagerhaus.</summary>
    private static void ResolveTarget(BookingRun run, PlannedLine line)
    {
        if (!line.IsValid)
        {
            return;
        }

        var target = ResolveBin(run, line, line.Input.TargetLocationId, line.Input.TargetLocationCode, "Ziel");
        if (!line.IsValid)
        {
            return;
        }

        if (target is null)
        {
            run.Error(line, WmsRuleNames.TargetRequired, "Bitte das Zielfach angeben.");
            return;
        }

        if (run.Kind == WmsBookingKind.Relocate && line.Source == target)
        {
            run.Error(line, WmsBookingRuleNames.SameLocation, "Quelle und Ziel sind dasselbe Fach.");
            return;
        }

        line.Target = target;
        line.TouchesStock = run.Kind != WmsBookingKind.Relocate || line.Source is not null;
    }

    private static StorageLocationId? ResolveBin(BookingRun run, PlannedLine line, Guid? id, string? code, string role)
    {
        StorageLocationId? location = null;
        var text = WmsValues.Clean(code);
        if (id is { } given && given != Guid.Empty)
        {
            location = StorageLocationId.From(given);
        }
        else if (text.Length > 0)
        {
            if (!run.LocationCodes.TryGetValue(text, out var bin) || bin.LocationId is not { } resolved)
            {
                var rule = run.LocationCodes.TryGetValue(text, out var found) && found.Rule is { Length: > 0 } named ? named : WmsRuleNames.LocationUnknown;
                run.Error(
                    line,
                    rule,
                    rule == WmsRuleNames.LocationAmbiguous
                        ? $"{role}: Der Platzcode «{text}» passt auf mehrere Fächer."
                        : $"{role}: Den Platzcode «{text}» gibt es nicht.");
                return null;
            }

            location = resolved;
        }

        if (location is not { } place)
        {
            return null;
        }

        var node = run.Tree?.Find(place);
        if (node is null)
        {
            run.Error(line, WmsRuleNames.LocationUnknown, $"{role}: Den Ort gibt es nicht.");
            return null;
        }

        if (!IsBin(run, place))
        {
            run.Error(line, WmsRuleNames.LocationNotBin, $"{role}: «{run.PathOf(place)}» ist kein eingelagertes Fach eines Lagerhauses.");
            return null;
        }

        return place;
    }

    private static bool IsBin(BookingRun run, StorageLocationId id) =>
        run.Tree?.Find(id) is { Kind: StorageLocationKind.Bin, IsCheckedIn: true } && run.Tree.IsInWarehouse(id);

    // ---- über alle Zeilen ------------------------------------------------------------------------

    /// <summary>
    /// WR-43, WR-95: Menge je Artikel und Quellfach höchstens der Bestand. Bei Seriennummern zeigt ein zu kleiner
    /// Bestand, dass Bestand und Seriennummern abweichen (F-WK-07: keine stille Angleichung).
    /// </summary>
    private static void CheckSourceStock(BookingRun run)
    {
        foreach (var group in run.Lines
            .Where(line => line.IsValid && line.TouchesStock && line.Source is not null)
            .GroupBy(line => (Source: line.Source!.Value, line.ItemId)))
        {
            var needed = group.Sum(line => line.Quantity);
            var available = run.Balances.GetValueOrDefault((group.Key.Source, group.Key.ItemId));
            if (needed <= available)
            {
                continue;
            }

            var first = group.First();
            var serials = first.IsSerial ? " Bestand und Seriennummern weichen ab." : string.Empty;
            run.Error(
                first,
                WmsRuleNames.StockInsufficient,
                $"Im Fach «{run.PathOf(group.Key.Source)}» liegen nur {WmsBookingTexts.Quantity(available)} von {first.Item?.Number}; {WmsBookingTexts.Quantity(needed)} lassen sich nicht auslagern.{serials}");
        }
    }

    /// <summary>WR-46: Eingang von Mengen höchstens bis zur offenen Menge des Artikels.</summary>
    private static void CheckOpenRelocations(BookingRun run)
    {
        if (run.Kind != WmsBookingKind.RelocateIn)
        {
            return;
        }

        foreach (var group in run.Lines.Where(line => line.IsValid && !line.IsSerial).GroupBy(line => line.ItemId))
        {
            var open = run.OpenRelocations.GetValueOrDefault(group.Key, [])
                .Where(relocation => relocation.SerialNumberId is null)
                .Sum(relocation => relocation.OpenQuantity);
            var needed = group.Sum(line => line.Quantity);
            if (needed > open)
            {
                var first = group.First();
                run.Error(
                    first,
                    WmsRuleNames.RelocationExceedsOpen,
                    $"Von {first.Item?.Number} sind nur {WmsBookingTexts.Quantity(open)} unterwegs; {WmsBookingTexts.Quantity(needed)} lassen sich nicht einlagern.");
            }
        }
    }

    /// <summary>
    /// WR-53, WR-54: je Kundenartikel die Menge auf die offenen Zeilen der Richtung in Reihenfolge, der Rest auf die
    /// letzte nur mit <c>AllowOverbooking</c>; ein Artikel ohne Zeile nur mit <c>AllowAdditionalItems</c> (F-WK-16).
    /// Die Stücke erhalten die Zeile, auf die sie fallen.
    /// </summary>
    private static void AllocateOrder(BookingRun run)
    {
        if (run.OrderContext is not { } order || run.Order is not { } wmsOrder || !run.CanApplyLines())
        {
            return;
        }

        var lines = wmsOrder.LinesOf(order.TaskId, order.Direction)
            .Where(line => line.ProcessingState != WmsProcessingState.Completed)
            .ToList();
        foreach (var group in run.Lines.Where(line => line.IsValid).GroupBy(line => line.ItemId))
        {
            var quantity = group.Sum(line => line.Quantity);
            var candidates = lines.Where(line => line.ItemId.Value == group.Key).ToList();
            if (candidates.Count == 0)
            {
                if (order.AllowAdditionalItems)
                {
                    run.AdditionalLines[group.Key] = quantity;
                }
                else
                {
                    run.Error(group.First(), WmsRuleNames.LineNotOnTask, $"Der Kundenartikel {group.First().Item?.Number} steht nicht auf der Etappe.");
                }

                continue;
            }

            var open = candidates.Select(line => new LineOpen(line.Id.Value, line.Quantity, line.DeliveredQuantity)).ToList();
            var allocation = LineAllocation.Distribute(quantity, open, order.AllowOverbooking);
            if (allocation.Rule is { } rule)
            {
                run.Error(
                    group.First(),
                    rule,
                    $"Von {group.First().Item?.Number} sind auf der Etappe nur {WmsBookingTexts.Quantity(candidates.Sum(line => line.OpenQuantity))} offen; {WmsBookingTexts.Quantity(quantity)} sind zu viel.");
                continue;
            }

            var shares = allocation.Shares.Where(share => share.Quantity > 0m).ToList();
            foreach (var share in shares)
            {
                run.Deliveries[share.LineId] = run.Deliveries.GetValueOrDefault(share.LineId) + share.Quantity;
            }

            Assign(group, shares);
        }
    }

    /// <summary>Stücke der Reihe nach auf die Anteile; der letzte nimmt den Rest.</summary>
    private static void Assign(IEnumerable<PlannedLine> lines, IReadOnlyList<LineShare> shares)
    {
        if (shares.Count == 0)
        {
            return;
        }

        var index = 0;
        var rest = shares[0].Quantity;
        foreach (var line in lines)
        {
            while (rest <= 0m && index < shares.Count - 1)
            {
                index++;
                rest = shares[index].Quantity;
            }

            line.OrderLineId = shares[index].LineId;
            rest -= line.Quantity;
        }
    }

    private static bool CanApplyLines(this BookingRun run) => run.Issues.TrueForAll(issue => issue.IsWarning);
}
