using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Wms.Devices.Functions.ScannerFunctionTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Functions;

/// <summary>«Hinzufügen» am Scanner (Entwurf «Scanner-App» WR-S12 bis WR-S15, WR-S40, 5.6).</summary>
public sealed class AddSerialsPolicyTests
{
    private readonly ScannerFunctionTestKit kit = new();

    private static ScanDraft WithItem(Guid? itemId = null)
    {
        var draft = Draft(ScanFunction.AddSerials);
        draft.SelectItem(ClientId, itemId ?? SerialItemId);
        return draft;
    }

    [Fact]
    public async Task Item_number_selects_the_serial_item_and_a_change_clears_the_list_WR_S40()
    {
        var draft = WithItem();
        Scanned(draft, "SN-1", SerialItemId);
        var scan = ItemNumber(
            "A-110",
            new WmsItemOption(QuantityItemId, Guid.Empty, "A-110", "Ältere Kopie ohne Seriennummern", false),
            new WmsItemOption(OtherSerialItemId, Guid.Empty, "A-110", "Sockel", true));

        var decision = await kit.AddSerials.EvaluateAsync(draft, scan, Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.ItemSelected);
        decision.Message.Should().Be("A-110 Sockel");
        draft.ItemId.Should().Be(OtherSerialItemId);
        draft.ClientId.Should().Be(ClientId);
        draft.Lines.Should().BeEmpty("ein Wechsel des Artikels leert die Liste (WR-S40)");
    }

    [Fact]
    public async Task Item_number_not_at_the_client_is_rejected_WR_S12()
    {
        var decision = await kit.AddSerials.EvaluateAsync(WithItem(), ItemNumber("Z-999"), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Rejected);
        decision.Rule.Should().Be(ScanRuleNames.ItemNumberNotAtClient);
        decision.Message.Should().StartWith("Artikelnummer ist nicht dem ausgewählten Lagerkunden zugeordnet.");
    }

    [Fact]
    public async Task Item_number_without_chosen_client_asks_for_the_choice()
    {
        var decision = await kit.AddSerials.EvaluateAsync(Draft(ScanFunction.AddSerials), ItemNumber("A-110"), Request(), CancellationToken.None);

        decision.Rule.Should().Be(ScanRuleNames.ItemRequired);
    }

    [Fact]
    public async Task Item_number_of_an_item_without_serial_numbers_is_rejected_corrected()
    {
        var draft = WithItem();
        var scan = ItemNumber("A-200", new WmsItemOption(QuantityItemId, Guid.Empty, "A-200", "Schrauben", false));

        var decision = await kit.AddSerials.EvaluateAsync(draft, scan, Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Rejected);
        decision.Rule.Should().Be(ScannerFunctionRuleNames.ItemNotSelectable);
        draft.ItemId.Should().Be(SerialItemId, "die Wahl bleibt");
    }

    [Fact]
    public async Task Known_number_is_rejected_as_already_registered_at_the_scan_WR_S40()
    {
        var known = Serial("SN-7", SerialState.Issued, ForeignItemId) with { ClientId = OtherClientId };

        var decision = await kit.AddSerials.EvaluateAsync(WithItem(), Known(known), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Rejected);
        decision.Rule.Should().Be(WmsRuleNames.SerialExists);
        decision.Message.Should().Be("Seriennummer SN-7 bereits erfasst.", "über alle Lagerkunden");
    }

    [Fact]
    public async Task Unknown_code_is_taken_unchanged_as_new_serial_WR_S14()
    {
        var decision = await kit.AddSerials.EvaluateAsync(WithItem(), Unknown("XY_0815_87AB"), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Added);
        decision.Line.Should().BeEquivalentTo(new ScanLinePlan("XY_0815_87AB", null, SerialItemId, true, 1m));
    }

    [Fact]
    public async Task Location_is_not_taken_as_serial_WR_S15()
    {
        var decision = await kit.AddSerials.EvaluateAsync(WithItem(), Location("L1-1-A-01", BinId), Request(), CancellationToken.None);

        decision.Rule.Should().Be(ScanRuleNames.LocationNotSerial);
        decision.Message.Should().Be("Lagerplatz, keine Seriennummer.");
    }

    [Fact]
    public async Task Unknown_code_before_choosing_an_item_is_rejected()
    {
        var decision = await kit.AddSerials.EvaluateAsync(Draft(ScanFunction.AddSerials), Unknown("SN-1"), Request(), CancellationToken.None);

        decision.Rule.Should().Be(ScanRuleNames.ItemRequired);
    }

    [Fact]
    public async Task Completion_registers_all_lines_over_part_1_with_the_device_booking_id()
    {
        var draft = WithItem();
        Scanned(draft, "SN-1", SerialItemId);
        Scanned(draft, "SN-2", SerialItemId);
        var bookingId = Guid.NewGuid();

        var completed = await kit.AddSerials.CompleteAsync(draft, bookingId, UserId, CancellationToken.None);

        completed.IsSuccess.Should().BeTrue();
        completed.Value.Booked.Should().BeTrue();
        completed.Value.Created.Should().Be(2);
        await kit.Engine.Received(1).BookAsync(
            WmsBookingKind.Register,
            Arg.Is<WmsBookingInput>(input => input.BookingId == bookingId
                && input.ClientId == ClientId
                && input.Origin == WmsBookingEngine.OriginDevice
                && input.Lines.Count == 2
                && input.Lines.All(line => line.ItemId == SerialItemId && line.ItemCode == null)
                && input.Lines[0].SerialNumber == "SN-1"),
            null,
            UserId,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Completion_with_a_number_registered_meanwhile_books_nothing_and_names_the_line_WR_S27()
    {
        var draft = WithItem();
        Scanned(draft, "SN-1", SerialItemId);
        Scanned(draft, "SN-2", SerialItemId);
        Scanned(draft, "SN-3", SerialItemId);

        // Wie der gebaute Teil 1 (WR-47): eine gültige Zeile genügt, der Vorgang gilt als gebucht, die Fehler der übrigen
        // Zeilen kommen als Warnungen.
        kit.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call => Result.Ok(new WmsBookingResult(
            call.ArgAt<WmsBookingInput>(1).BookingId,
            true,
            false,
            2,
            2m,
            [new WmsBookingIssue(2, WmsRuleNames.SerialExists, "Zeile 2 (SN-2): Die Seriennummer ist schon erfasst.", true)],
            [])));

        var completed = await kit.AddSerials.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        completed.Value.Booked.Should().BeFalse("alles oder nichts; der Befehl verwirft das Ungespeicherte");
        completed.Value.Created.Should().Be(0);
        completed.Value.Issues.Should().ContainSingle();
        completed.Value.Issues[0].LineNumber.Should().Be(2);
        completed.Value.Issues[0].Code.Should().Be("SN-2");
        completed.Value.Issues[0].Message.Should().Be("«SN-2» bereits erfasst.");
    }

    [Fact]
    public async Task Completion_refused_by_part_1_keeps_its_message_for_other_rules()
    {
        var draft = WithItem();
        Scanned(draft, "SN-1", SerialItemId);
        kit.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call => Result.Ok(new WmsBookingResult(
            call.ArgAt<WmsBookingInput>(1).BookingId,
            false,
            false,
            0,
            0m,
            [new WmsBookingIssue(1, WmsRuleNames.SerialWrongItem, "Zeile 1 (SN-1): Der Kundenartikel führt keine Seriennummern.", false)],
            [])));

        var completed = await kit.AddSerials.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        completed.Value.Booked.Should().BeFalse();
        completed.Value.Issues.Should().ContainSingle()
            .Which.Message.Should().Be("Zeile 1 (SN-1): Der Kundenartikel führt keine Seriennummern.");
    }

    [Fact]
    public async Task Completion_without_item_or_lines_fails()
    {
        var withoutItem = await kit.AddSerials.CompleteAsync(Draft(ScanFunction.AddSerials), Guid.NewGuid(), UserId, CancellationToken.None);
        var empty = await kit.AddSerials.CompleteAsync(WithItem(), Guid.NewGuid(), UserId, CancellationToken.None);

        withoutItem.IsFailed.Should().BeTrue();
        empty.IsFailed.Should().BeTrue();
        await kit.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
    }
}
