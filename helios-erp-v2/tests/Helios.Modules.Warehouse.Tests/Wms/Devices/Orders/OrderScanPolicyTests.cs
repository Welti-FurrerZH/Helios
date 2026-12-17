using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Orders;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Devices.Orders.ScannerOrderTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Orders;

/// <summary>Scans der Aufträge am Scanner (Entwurf «Scanner-App» WR-S32 bis WR-S37, 5.4, 5.5).</summary>
public sealed class OrderScanPolicyTests
{
    [Fact]
    public async Task Issue_serial_within_target_is_added_without_question()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        var code = Serial("S-1");

        var decision = await kit.Issue.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Added);
        decision.Line.Should().BeEquivalentTo(new ScanLinePlan("S-1", code.SerialId, SerialItemId, true, 1m, false, false));
        await kit.Lookup.Received(1).CheckForPurposeAsync(WmsBookingKind.IssueForOrder, code, TaskId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Issue_serial_over_target_asks_once_WR_S33()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "S-2", SerialItemId);

        var asked = await kit.Issue.EvaluateAsync(draft, Known(Serial("S-3")), Request(), CancellationToken.None);
        var confirmed = await kit.Issue.EvaluateAsync(draft, Known(Serial("S-3")), Request(confirm: ScanConfirmation.Overbooking), CancellationToken.None);
        Scanned(draft, "S-3", SerialItemId, overbookingConfirmed: true);
        var fourth = await kit.Issue.EvaluateAsync(draft, Known(Serial("S-4")), Request(), CancellationToken.None);

        asked.Verdict.Should().Be(ScanVerdict.ConfirmationRequired);
        asked.Confirmation.Should().Be(ScanConfirmation.Overbooking);
        asked.Message.Should().Be("Möchten Sie den aktuellen Artikel wirklich überbuchen?");
        confirmed.Verdict.Should().Be(ScanVerdict.Added);
        confirmed.Line!.OverbookingConfirmed.Should().BeTrue();
        fourth.Verdict.Should().Be(ScanVerdict.Added, "Serienartikel fragen nur beim ersten Scan über Soll");
        fourth.Line!.OverbookingConfirmed.Should().BeFalse();
    }

    [Fact]
    public async Task Issue_quantity_item_asks_quantity_then_on_every_increase_over_target_WR_S33()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((QuantityItemId, 5m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        var code = QuantityCode("Q-1");

        var first = await kit.Issue.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);
        var tooMany = await kit.Issue.EvaluateAsync(draft, Known(code), Request(6m), CancellationToken.None);
        var confirmed = await kit.Issue.EvaluateAsync(draft, Known(code), Request(6m, ScanConfirmation.Overbooking), CancellationToken.None);
        Scanned(draft, "Q-1", QuantityItemId, isSerial: false, quantity: 6m, overbookingConfirmed: true);
        var again = await kit.Issue.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);
        var higher = await kit.Issue.EvaluateAsync(draft, Known(code), Request(7m), CancellationToken.None);
        var lower = await kit.Issue.EvaluateAsync(draft, Known(code), Request(4m), CancellationToken.None);

        first.Verdict.Should().Be(ScanVerdict.QuantityRequired);
        first.SuggestedQuantity.Should().Be(1m);
        tooMany.Verdict.Should().Be(ScanVerdict.ConfirmationRequired);
        tooMany.Confirmation.Should().Be(ScanConfirmation.Overbooking);
        tooMany.SuggestedQuantity.Should().Be(6m);
        confirmed.Line.Should().BeEquivalentTo(
            new ScanLinePlan("Q-1", code.SerialId, QuantityItemId, false, 6m, false, true, BinId, BinCode),
            "die Zeile trägt das einzige Fach als Quelle (Fachwahl W6b)");
        again.SuggestedQuantity.Should().Be(6m, "die bisherige Menge ist der Vorschlag (WR-S21)");
        higher.Confirmation.Should().Be(ScanConfirmation.Overbooking, "Mengenartikel fragen bei jeder Erhöhung über Soll");
        lower.Verdict.Should().Be(ScanVerdict.Added);
    }

    [Fact]
    public async Task Quantity_outside_1_to_9999_is_rejected_WR_S22()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((QuantityItemId, 5m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);

        var decision = await kit.Issue.EvaluateAsync(draft, Known(QuantityCode("Q-1")), Request(10_000m), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Rejected);
        decision.Rule.Should().Be(ScanRuleNames.QuantityInvalid);
    }

    [Theory]
    [InlineData(WmsDirection.Issue)]
    [InlineData(WmsDirection.Receipt)]
    public async Task Foreign_item_asks_once_also_on_receipt_WR_S34_B_S11(WmsDirection direction)
    {
        var kit = new ScannerOrderTestKit();
        var lineType = direction == WmsDirection.Issue ? WmsLineTypes.Issue : WmsLineTypes.Receipt;
        Lock(kit.AddOrder((SerialItemId, 1m, lineType)), direction);
        var draft = kit.Draft(direction);
        var policy = direction == WmsDirection.Issue ? (IScanFunctionPolicy)kit.Issue : kit.Receipt;

        var asked = await policy.EvaluateAsync(draft, Known(Serial("F-1", ForeignItemId)), Request(), CancellationToken.None);
        var confirmed = await policy.EvaluateAsync(draft, Known(Serial("F-1", ForeignItemId)), Request(confirm: ScanConfirmation.ForeignItem), CancellationToken.None);
        Scanned(draft, "F-1", ForeignItemId, isForeign: true);
        var second = await policy.EvaluateAsync(draft, Known(Serial("F-2", ForeignItemId)), Request(), CancellationToken.None);

        asked.Confirmation.Should().Be(ScanConfirmation.ForeignItem);
        asked.Message.Should().Be("Dieser Artikel ist nicht auf der Bestellung enthalten, möchten Sie ihn dennoch hinzufügen?");
        confirmed.Verdict.Should().Be(ScanVerdict.Added);
        confirmed.Line!.IsForeign.Should().BeTrue();
        second.Verdict.Should().Be(ScanVerdict.Added);
        second.Line!.IsForeign.Should().BeTrue();
    }

    [Theory]
    [InlineData(WmsDirection.Issue, WmsBookingKind.IssueForOrder)]
    [InlineData(WmsDirection.Receipt, WmsBookingKind.ReceiveForOrder)]
    public async Task Code_of_another_storage_client_is_rejected_also_on_receipt_WR_S35(WmsDirection direction, WmsBookingKind kind)
    {
        var kit = new ScannerOrderTestKit();
        var lineType = direction == WmsDirection.Issue ? WmsLineTypes.Issue : WmsLineTypes.Receipt;
        Lock(kit.AddOrder((SerialItemId, 1m, lineType)), direction);
        var draft = kit.Draft(direction);
        var code = Serial("X-1");
        kit.Lookup.CheckForPurposeAsync(kind, code, TaskId, Arg.Any<CancellationToken>())
            .Returns(new WmsCodeCheck(false, WmsRuleNames.SerialWrongClient, "«X-1» gehört zu einem anderen Lagerkunden als der Auftrag.", false));
        var policy = direction == WmsDirection.Issue ? (IScanFunctionPolicy)kit.Issue : kit.Receipt;

        var decision = await policy.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Rejected);
        decision.Rule.Should().Be(WmsRuleNames.SerialWrongClient);
        decision.Message.Should().Contain("anderen Lagerkunden");
    }

    [Fact]
    public async Task Scan_needs_the_own_acceptance_WR_S36_B_S12()
    {
        var kit = new ScannerOrderTestKit();
        var order = kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue));
        var draft = kit.Draft(WmsDirection.Issue);

        var free = await kit.Issue.EvaluateAsync(draft, Known(Serial("S-1")), Request(), CancellationToken.None);
        Lock(order, WmsDirection.Issue, OtherUserId);
        var foreign = await kit.Issue.EvaluateAsync(draft, Known(Serial("S-1")), Request(), CancellationToken.None);

        free.Verdict.Should().Be(ScanVerdict.Rejected);
        free.Rule.Should().Be(WmsRuleNames.TaskNotLocked);
        foreign.Rule.Should().Be(WmsRuleNames.TaskLocked);
        foreign.Message.Should().Be("Dieser Auftrag ist in Bearbeitung von Beispiel Bea.");
        await kit.Lookup.DidNotReceiveWithAnyArgs().CheckForPurposeAsync(default, default!, default, default);
    }

    [Fact]
    public async Task Duplicate_serial_is_reported_without_error_WR_S21()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);

        var decision = await kit.Issue.EvaluateAsync(draft, Known(Serial("S-1")), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Duplicate);
        decision.Message.Should().Be("Seriennummer S-1 bereits erfasst.");
    }

    [Fact]
    public async Task Issue_refuses_locations_item_numbers_and_unknown_codes_WR_S13()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        var location = new ScanClass(ScanClassKind.Location, "L1-1-A-01", ScanSymbology.Code128, new WmsBinRefDto("L1-1-A-01", BinId, "L1 / 1 / A / 01", null, string.Empty), null, null, []);
        var itemNumber = new ScanClass(ScanClassKind.ItemNumber, "ima_12345_87001", ScanSymbology.QrCode, null, null, "12345-87", []);
        var unknown = new ScanClass(ScanClassKind.UnknownCode, "N-1", ScanSymbology.QrCode, null, null, null, []);

        var onLocation = await kit.Issue.EvaluateAsync(draft, location, Request(), CancellationToken.None);
        var onItemNumber = await kit.Issue.EvaluateAsync(draft, itemNumber, Request(), CancellationToken.None);
        var onUnknown = await kit.Issue.EvaluateAsync(draft, unknown, Request(), CancellationToken.None);

        onLocation.Rule.Should().Be(ScanRuleNames.LocationNotSerial);
        onItemNumber.Message.Should().Be("Artikelnummer, bitte Seriennummer scannen.");
        onUnknown.Rule.Should().Be(ScanRuleNames.CodeUnknown);
        onUnknown.Message.Should().Be("Code N-1 unbekannt.");
    }

    [Fact]
    public async Task Receipt_location_sets_the_target_and_unknown_location_is_rejected_WR_S15()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);
        var known = new ScanClass(ScanClassKind.Location, "L1-1-A-01", ScanSymbology.Code128, new WmsBinRefDto("L1-1-A-01", BinId, "L1 / 1 / A / 01", null, string.Empty), null, null, []);
        var unknown = new ScanClass(ScanClassKind.Location, "L9-9-Z-99", ScanSymbology.Code128, new WmsBinRefDto("L9-9-Z-99", null, string.Empty, "wms.location.unknown", string.Empty), null, null, []);
        var notABin = new ScanClass(ScanClassKind.Location, "L1-1-A", ScanSymbology.Code128, new WmsBinRefDto("L1-1-A", null, "L1 / 1 / A", "wms.location.not_a_bin", "«L1-1-A» ist kein Fach."), null, null, []);

        var set = await kit.Receipt.EvaluateAsync(draft, known, Request(), CancellationToken.None);
        var refused = await kit.Receipt.EvaluateAsync(draft, unknown, Request(), CancellationToken.None);
        var noBin = await kit.Receipt.EvaluateAsync(draft, notABin, Request(), CancellationToken.None);

        set.Verdict.Should().Be(ScanVerdict.TargetSet);
        set.Target.Should().Be(new ScanTargetPlan(BinId, "L1-1-A-01"));
        refused.Verdict.Should().Be(ScanVerdict.Rejected);
        refused.Rule.Should().Be(WmsRuleNames.LocationUnknown);
        refused.Message.Should().Be("Lagerplatz unbekannt.", "ohne Meldung von Teil 1 gilt der Text der App");
        noBin.Verdict.Should().Be(ScanVerdict.Rejected);
        noBin.Rule.Should().Be("wms.location.not_a_bin");
        noBin.Message.Should().Be("«L1-1-A» ist kein Fach.", "die Ursache von Teil 1 geht wie bei den freien Buchungen an das Gerät");
    }

    [Fact]
    public async Task Issue_quantity_item_in_several_bins_asks_for_the_bin_before_the_quantity_W6b()
    {
        // Fachwahl W6b: früher abgewiesen («am Gerät nur aus genau einem Fach»), jetzt die Rückfrage mit den Fächern.
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((QuantityItemId, 5m, WmsLineTypes.Issue)), WmsDirection.Issue);
        kit.StockAt(QuantityItemId, (BinCode, 3m), ("L1-1-A-02", 4m));
        var draft = kit.Draft(WmsDirection.Issue);

        var decision = await kit.Issue.EvaluateAsync(draft, Known(QuantityCode("Q-1")), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.ConfirmationRequired, "eine Rückfrage, kein Fehler");
        decision.Confirmation.Should().Be(ScanConfirmation.None);
        decision.Rule.Should().Be(ScanSourceChoice.Rule);
        decision.Message.Should().Be("A-200 Sockel: Aus welchem Fach?");
        decision.Sources!.Select(source => (source.Code, source.Quantity)).Should().Equal((BinCode, 3m), ("L1-1-A-02", 4m));
        decision.Line.Should().BeNull();
    }

    [Fact]
    public async Task Issue_quantity_item_without_stock_in_a_bin_is_refused_at_the_scan_WR_S24()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((QuantityItemId, 5m, WmsLineTypes.Issue)), WmsDirection.Issue);
        kit.StockAt(QuantityItemId, (BinCode, 0m));
        var draft = kit.Draft(WmsDirection.Issue);

        var decision = await kit.Issue.EvaluateAsync(draft, Known(QuantityCode("Q-1")), Request(2m), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Rejected);
        decision.Rule.Should().Be(WmsRuleNames.SourceRequired);
        decision.Message.Should().Be("A-200 Sockel: liegt in keinem Fach mit Bestand; Bestand ausserhalb der Fächer nur über die Handbuchung.");
    }

    [Fact]
    public async Task Issue_quantity_over_the_stock_of_the_only_bin_is_refused_also_together_with_other_lines_WR_S24()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((QuantityItemId, 20m, WmsLineTypes.Issue)), WmsDirection.Issue);
        kit.StockAt(QuantityItemId, (BinCode, 5m));
        var draft = kit.Draft(WmsDirection.Issue);

        var tooMany = await kit.Issue.EvaluateAsync(draft, Known(QuantityCode("Q-1")), Request(6m), CancellationToken.None);
        var all = await kit.Issue.EvaluateAsync(draft, Known(QuantityCode("Q-1")), Request(5m), CancellationToken.None);
        Scanned(draft, "Q-2", QuantityItemId, isSerial: false, quantity: 3m);
        var withOthers = await kit.Issue.EvaluateAsync(draft, Known(QuantityCode("Q-1")), Request(3m), CancellationToken.None);
        Scanned(draft, "Q-1", QuantityItemId, isSerial: false, quantity: 2m);
        var replaced = await kit.Issue.EvaluateAsync(draft, Known(QuantityCode("Q-1")), Request(2m), CancellationToken.None);

        tooMany.Verdict.Should().Be(ScanVerdict.Rejected);
        tooMany.Rule.Should().Be(WmsRuleNames.StockInsufficient);
        tooMany.Message.Should().Be("Im Fach L1-1-A-01 liegen nur 5 von A-200.");
        all.Verdict.Should().Be(ScanVerdict.Added);
        withOthers.Rule.Should().Be(WmsRuleNames.StockInsufficient);
        withOthers.Message.Should().Be("Im Fach L1-1-A-01 liegen nur 5 von A-200; in der Liste stehen schon 3.");
        replaced.Verdict.Should().Be(ScanVerdict.Added, "die neue Menge ersetzt die bisherige desselben Codes (WR-S21)");
    }

    [Fact]
    public async Task Issue_serials_and_receipt_quantity_codes_do_not_read_the_bins()
    {
        var issueKit = new ScannerOrderTestKit();
        Lock(issueKit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var receiptKit = new ScannerOrderTestKit();
        Lock(receiptKit.AddOrder((QuantityItemId, 5m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        receiptKit.StockAt(QuantityItemId);

        var serial = await issueKit.Issue.EvaluateAsync(issueKit.Draft(WmsDirection.Issue), Known(Serial("S-1")), Request(), CancellationToken.None);
        var receipt = await receiptKit.Receipt.EvaluateAsync(receiptKit.Draft(WmsDirection.Receipt), Known(QuantityCode("Q-1")), Request(5m), CancellationToken.None);

        serial.Verdict.Should().Be(ScanVerdict.Added, "die Seriennummer trägt ihr Fach (Kern WR-43)");
        receipt.Verdict.Should().Be(ScanVerdict.Added, "beim Einlagern bestimmt der gescannte Platz das Ziel");
        await issueKit.Lookup.DidNotReceiveWithAnyArgs().GetItemLocationsAsync(default, default);
        await receiptKit.Lookup.DidNotReceiveWithAnyArgs().GetItemLocationsAsync(default, default);
    }

    [Fact]
    public async Task Receipt_without_inbound_tracking_still_knows_the_positions_of_the_task_WR_S34()
    {
        var kit = new ScannerOrderTestKit();
        kit.Orders.Tracking.HasInboundTrackingAsync(TaskId, Arg.Any<CancellationToken>()).Returns(false);
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Receipt), (QuantityItemId, 4m, WmsLineTypes.Issue)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);

        var onTask = await kit.Receipt.EvaluateAsync(draft, Known(Serial("S-1")), Request(), CancellationToken.None);
        var issueOnly = await kit.Receipt.EvaluateAsync(draft, Known(QuantityCode("Q-1")), Request(1m), CancellationToken.None);

        onTask.Verdict.Should().Be(ScanVerdict.Added, "die Position steht auf der Etappe, auch wenn die Soll-Anzeige ohne Tracking leer ist");
        onTask.Line!.IsForeign.Should().BeFalse();
        issueOnly.Verdict.Should().Be(ScanVerdict.ConfirmationRequired, "eine Position nur zum Auslagern ist beim Einlagern fremd");
        issueOnly.Confirmation.Should().Be(ScanConfirmation.ForeignItem);
    }

    [Fact]
    public async Task Receipt_has_no_overbooking_question_like_the_original()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);
        Scanned(draft, "S-1", SerialItemId);

        var decision = await kit.Receipt.EvaluateAsync(draft, Known(Serial("S-2", state: SerialState.Issued)), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Added);
        await kit.Lookup.Received(1).CheckForPurposeAsync(WmsBookingKind.ReceiveForOrder, Arg.Any<WmsCodeInfo>(), TaskId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Receipt_quantity_code_already_committed_is_refused_WR_S37()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((QuantityItemId, 5m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);
        Scanned(draft, "Q-1", QuantityItemId, isSerial: false, quantity: 3m);
        draft.SetTarget(BinId, "L1-1-A-01");
        draft.CommitBatch();

        var decision = await kit.Receipt.EvaluateAsync(draft, Known(QuantityCode("Q-1")), Request(2m), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Rejected);
        decision.Rule.Should().Be(ScannerOrderRuleNames.CodeCommitted);
    }

    [Fact]
    public async Task Warning_of_part_1_is_passed_with_the_added_line()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);
        var code = Serial("S-9", state: SerialState.Disposed);
        kit.Lookup.CheckForPurposeAsync(WmsBookingKind.ReceiveForOrder, code, TaskId, Arg.Any<CancellationToken>())
            .Returns(new WmsCodeCheck(true, WmsRuleNames.SerialWasDisposed, "Die Seriennummer S-9 war entsorgt.", true));

        var decision = await kit.Receipt.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Added);
        decision.Rule.Should().Be(WmsRuleNames.SerialWasDisposed);
        decision.Line.Should().NotBeNull();
    }

    [Fact]
    public void Policies_name_function_and_permission_WR_S06()
    {
        var kit = new ScannerOrderTestKit();

        kit.Issue.Function.Should().Be(ScanFunction.OrderIssue);
        kit.Receipt.Function.Should().Be(ScanFunction.OrderReceipt);
        kit.Issue.Permission.Should().Be(WmsScannerPermissions.Edit);
        kit.Receipt.Permission.Should().Be(WmsScannerPermissions.Edit);
    }
}
