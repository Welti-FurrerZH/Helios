using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Wms.Orders;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Devices.Orders.ScannerOrderTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Orders;

/// <summary>Abschluss der Auftragslisten über Teil 1 (WR-S27, WR-S33, WR-S34, WR-S37; Kern WR-53, WR-54, WR-61).</summary>
public sealed class OrderScanCompletionTests
{
    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    [Fact]
    public async Task Issue_books_through_the_order_with_device_origin_and_notifies_last()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue), (QuantityItemId, 5m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "Q-1", QuantityItemId, isSerial: false, quantity: 4m);
        var bookingId = Guid.NewGuid();
        WmsBookingInput? sent = null;
        kit.Orders.Engine.BookAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(call =>
            {
                sent = call.ArgAt<WmsBookingInput>(1);
                return Result.Ok(Applied(bookingId));
            });

        var result = await kit.Issue.CompleteAsync(draft, bookingId, UserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Booked.Should().BeTrue();
        result.Value.MovementCount.Should().Be(2);
        result.Value.Issues.Should().BeEmpty();
        sent!.Origin.Should().Be(WmsBookingEngine.OriginDevice);
        sent.ClientId.Should().Be(WmsOrderTestKit.ClientId);
        sent.Lines.Should().HaveCount(2);
        sent.Lines[0].Should().Match<WmsBookingLineInput>(line => line.SerialNumber == "S-1" && line.ItemCode == null && line.SourceLocationId == null);
        sent.Lines[1].Should().Match<WmsBookingLineInput>(line => line.SerialNumber == null && line.ItemCode == "Q-1" && line.Quantity == 4m);
        await kit.Orders.Engine.Received(1).BookAsync(
            WmsBookingKind.IssueForOrder,
            Arg.Any<WmsBookingInput>(),
            Arg.Is<WmsOrderBookingContext>(context => !context.AllowOverbooking && !context.AllowAdditionalItems),
            UserId,
            Arg.Any<CancellationToken>());
        await kit.Orders.OrderGateway.Received(1).RaiseTaskStatusAsync(TaskId, Arg.Any<int>(), Arg.Any<CancellationToken>());
        kit.Session.DidNotReceive().DiscardUnsavedChanges();
    }

    [Fact]
    public async Task Confirmed_overbooking_and_foreign_items_are_allowed_at_completion()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "S-2", SerialItemId, overbookingConfirmed: true);
        Scanned(draft, "F-1", ForeignItemId, isForeign: true);
        kit.Orders.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call => Result.Ok(Applied(call.ArgAt<WmsBookingInput>(1).BookingId)));

        var result = await kit.Issue.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        result.Value.Booked.Should().BeTrue();
        await kit.Orders.Engine.Received(1).BookAsync(
            WmsBookingKind.IssueForOrder,
            Arg.Any<WmsBookingInput>(),
            Arg.Is<WmsOrderBookingContext>(context => context.AllowOverbooking && context.AllowAdditionalItems),
            UserId,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Warnings_of_a_successful_booking_reach_the_device_Abgleich_W6()
    {
        // Abgleich W6 (Nachprüfung 3): S1 löscht die Liste auch mit Warnungen; vorher lieferte S3 bei Erfolg leere Meldungen.
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);
        var bookingId = Guid.NewGuid();
        const string warning = "Die Seriennummer S-1 hat kein Fach; der Bestand bleibt unverändert.";
        kit.Orders.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(
            Result.Ok(Applied(bookingId) with { Issues = [new WmsBookingIssue(1, WmsRuleNames.SerialState, warning, true)] }));

        var result = await kit.Issue.CompleteAsync(draft, bookingId, UserId, CancellationToken.None);

        result.Value.Booked.Should().BeTrue();
        result.Value.Issues.Should().ContainSingle().Which.Should().Be(new ScanIssueDto(1, "S-1", "A-100", WmsRuleNames.SerialState, warning));
        kit.Session.DidNotReceive().DiscardUnsavedChanges();
    }

    [Fact]
    public async Task Refusal_of_part_1_discards_keeps_the_list_and_names_the_line_WR_S27()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 2m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "S-2", SerialItemId);
        var bookingId = Guid.NewGuid();
        kit.Orders.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(Result.Ok(new WmsBookingResult(
            bookingId, false, false, 0, 0m, [new WmsBookingIssue(2, WmsRuleNames.SerialState, "Die Seriennummer S-2 ist im Zustand «ausgelagert».", false)], [])));

        var result = await kit.Issue.CompleteAsync(draft, bookingId, UserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Booked.Should().BeFalse();
        result.Value.Issues.Should().ContainSingle().Which.Should().Be(new ScanIssueDto(2, "S-2", "A-100", WmsRuleNames.SerialState, "Die Seriennummer S-2 ist im Zustand «ausgelagert»."));
        kit.Session.Received(1).DiscardUnsavedChanges();
        await kit.Orders.OrderGateway.DidNotReceiveWithAnyArgs().RaiseTaskStatusAsync(default, default, default);
    }

    [Fact]
    public async Task Completion_without_the_own_lock_is_refused_and_discards_WR_S36()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue)), WmsDirection.Issue, OtherUserId);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);

        var result = await kit.Issue.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.TaskNotLocked);
        result.Errors[0].Message.Should().Be("Dieser Auftrag ist nicht angenommen. Bitte zuerst annehmen.");
        kit.Session.Received(1).DiscardUnsavedChanges();
        await kit.Orders.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task Unconfirmed_overbooking_after_a_change_of_the_order_is_refused_per_item()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "S-2", SerialItemId);
        Scanned(draft, "F-1", ForeignItemId);

        var result = await kit.Issue.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        result.Value.Booked.Should().BeFalse();
        result.Value.Issues.Select(issue => issue.Rule).Should().Equal(WmsRuleNames.LineOverbooked, WmsRuleNames.LineNotOnTask);
        result.Value.Issues[0].LineNumber.Should().Be(1);
        result.Value.Issues[1].Code.Should().Be("F-1");
        await kit.Orders.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task Empty_list_is_not_completed()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue)), WmsDirection.Issue);

        var result = await kit.Issue.CompleteAsync(kit.Draft(WmsDirection.Issue), Guid.NewGuid(), UserId, CancellationToken.None);

        RuleOf(result).Should().Be(ScannerOrderRuleNames.DraftEmpty);
    }

    [Fact]
    public async Task Receipt_with_open_lines_without_target_is_refused_WR_S37_B_S13()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 3m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);
        Scanned(draft, "S-1", SerialItemId);
        draft.SetTarget(BinId, "L1-1-A-01");
        draft.CommitBatch();
        Scanned(draft, "S-2", SerialItemId);
        Scanned(draft, "S-3", SerialItemId);

        var result = await kit.Receipt.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        RuleOf(result).Should().Be(ScanRuleNames.TargetRequired);
        result.Errors[0].Message.Should().Be("2 Zeilen ohne Lagerplatz – bitte Platz scannen und zwischenspeichern oder löschen");
        await kit.Orders.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task Receipt_without_any_batch_is_refused_WR_S37()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);
        Scanned(draft, "S-1", SerialItemId);

        var result = await kit.Receipt.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        result.Errors[0].Message.Should().Be("1 Zeile ohne Lagerplatz – bitte Platz scannen und zwischenspeichern oder löschen");
    }

    [Fact]
    public async Task Receipt_books_each_line_to_its_batch_target_without_notification()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Receipt)), WmsDirection.Receipt);
        var draft = kit.Draft(WmsDirection.Receipt);
        Scanned(draft, "S-1", SerialItemId);
        draft.SetTarget(BinId, "L1-1-A-01");
        draft.CommitBatch();
        var secondBin = Guid.NewGuid();
        Scanned(draft, "S-2", SerialItemId);
        draft.SetTarget(secondBin, "L1-1-A-02");
        draft.CommitBatch();
        WmsBookingInput? sent = null;
        kit.Orders.Engine.BookAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(call =>
            {
                sent = call.ArgAt<WmsBookingInput>(1);
                return Result.Ok(Applied(sent.BookingId));
            });

        var result = await kit.Receipt.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        result.Value.Booked.Should().BeTrue();
        sent!.Lines.Select(line => line.TargetLocationId).Should().Equal(BinId, secondBin);
        await kit.Orders.Engine.Received(1).BookAsync(
            WmsBookingKind.ReceiveForOrder,
            Arg.Any<WmsBookingInput>(),
            Arg.Is<WmsOrderBookingContext>(context => context.AllowOverbooking && !context.AllowAdditionalItems),
            UserId,
            Arg.Any<CancellationToken>());
        await kit.Orders.OrderGateway.DidNotReceiveWithAnyArgs().RaiseTaskStatusAsync(default, default, default);
    }

    [Fact]
    public async Task Failed_notification_does_not_undo_the_booking_WR_61()
    {
        var kit = new ScannerOrderTestKit();
        Lock(kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue)), WmsDirection.Issue);
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-1", SerialItemId);
        kit.Orders.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call => Result.Ok(Applied(call.ArgAt<WmsBookingInput>(1).BookingId)));
        kit.Orders.OrderGateway.RaiseTaskStatusAsync(default, default, default).ReturnsForAnyArgs<Task<Result>>(_ => throw new InvalidOperationException("Auftrag nicht erreichbar"));

        var result = await kit.Issue.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        result.Value.Booked.Should().BeTrue();
        kit.Session.DidNotReceive().DiscardUnsavedChanges();
    }
}
