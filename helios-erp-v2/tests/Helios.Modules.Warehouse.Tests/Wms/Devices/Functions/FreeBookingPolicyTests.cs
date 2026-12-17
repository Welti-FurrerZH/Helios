using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Wms.Devices.Functions.ScannerFunctionTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Functions;

/// <summary>
/// «Einlagern», «Entsorgen», «Umlagern Ausgang» und «Umlagern Eingang» am Scanner (Entwurf «Scanner-App» WR-S24,
/// WR-S25, WR-S27, WR-S41 bis WR-S43) mit der Zustandsregel von Teil 1.
/// </summary>
public sealed class FreeBookingPolicyTests
{
    private readonly ScannerFunctionTestKit kit = new();

    private IScanFunctionPolicy Policy(ScanFunction function) => kit.Policies.Single(policy => policy.Function == function);

    [Fact]
    public async Task Store_in_rejects_a_code_in_stock_and_names_its_bin_B_S02()
    {
        var decision = await kit.StoreIn.EvaluateAsync(Draft(ScanFunction.StoreIn), Known(Serial("S-1")), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Rejected);
        decision.Rule.Should().Be(WmsRuleNames.SerialState);
        decision.Message.Should().Be("S-1: Artikel bereits an Lager (Fach L1-1-A-01).");
    }

    [Theory]
    [InlineData(ScanFunction.StoreIn)]
    [InlineData(ScanFunction.Dispose)]
    [InlineData(ScanFunction.TransferOut)]
    [InlineData(ScanFunction.TransferIn)]
    public async Task Unknown_code_is_reported_as_unknown_not_as_in_stock_B_S02(ScanFunction function)
    {
        var decision = await Policy(function).EvaluateAsync(Draft(function), Unknown("X-9"), Request(), CancellationToken.None);

        decision.Rule.Should().Be(ScanRuleNames.CodeUnknown);
        decision.Message.Should().Be("Code X-9 unbekannt.");
    }

    [Theory]
    [InlineData(SerialState.Captured)]
    [InlineData(SerialState.Issued)]
    [InlineData(SerialState.InTransit)]
    public async Task Store_in_takes_codes_not_in_stock_WR_S41(SerialState state)
    {
        var code = Serial("S-2", state, withBin: false);

        var decision = await kit.StoreIn.EvaluateAsync(Draft(ScanFunction.StoreIn), Known(code), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Added);
        decision.Line.Should().BeEquivalentTo(new ScanLinePlan("S-2", code.SerialId, SerialItemId, true, 1m));
    }

    [Fact]
    public async Task Store_in_of_a_disposed_code_is_added_with_warning()
    {
        var decision = await kit.StoreIn.EvaluateAsync(
            Draft(ScanFunction.StoreIn), Known(Serial("S-3", SerialState.Disposed, withBin: false)), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Added);
        decision.Rule.Should().Be(WmsRuleNames.SerialWasDisposed);
        decision.Line.Should().NotBeNull();
    }

    [Fact]
    public async Task Transfer_in_accepts_only_codes_in_transit_WR_S43()
    {
        var draft = Draft(ScanFunction.TransferIn);

        var inStock = await kit.TransferIn.EvaluateAsync(draft, Known(Serial("S-4")), Request(), CancellationToken.None);
        var inTransit = await kit.TransferIn.EvaluateAsync(draft, Known(Serial("S-5", SerialState.InTransit, withBin: false)), Request(), CancellationToken.None);

        inStock.Verdict.Should().Be(ScanVerdict.Rejected);
        inStock.Message.Should().Be("S-4: Dieser Artikel ist nicht in Umlagerung.");
        inTransit.Verdict.Should().Be(ScanVerdict.Added);
    }

    [Theory]
    [InlineData(ScanFunction.Dispose, SerialState.Issued, "S-6: Dieser Artikel ist bereits ausgelagert.")]
    [InlineData(ScanFunction.Dispose, SerialState.Disposed, "S-6: Dieser Artikel ist entsorgt.")]
    [InlineData(ScanFunction.Dispose, SerialState.InTransit, "S-6: Dieser Artikel ist in Umlagerung.")]
    [InlineData(ScanFunction.TransferOut, SerialState.Issued, "S-6: Dieser Artikel ist bereits ausgelagert.")]
    [InlineData(ScanFunction.TransferOut, SerialState.InTransit, "S-6: Dieser Artikel ist bereits in Umlagerung.")]
    [InlineData(ScanFunction.TransferOut, SerialState.Captured, "S-6: Dieser Artikel ist nicht an Lager.")]
    public async Task Each_cause_has_its_own_message_WR_S24(ScanFunction function, SerialState state, string message)
    {
        var decision = await Policy(function).EvaluateAsync(Draft(function), Known(Serial("S-6", state, withBin: false)), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Rejected);
        decision.Message.Should().Be(message);
    }

    [Fact]
    public async Task Dispose_takes_only_codes_at_a_bin_WR_S42()
    {
        var draft = Draft(ScanFunction.Dispose);

        var captured = await kit.Dispose.EvaluateAsync(draft, Known(Serial("S-7", SerialState.Captured, withBin: false)), Request(), CancellationToken.None);
        var atBin = await kit.Dispose.EvaluateAsync(draft, Known(Serial("S-8")), Request(), CancellationToken.None);

        captured.Verdict.Should().Be(ScanVerdict.Rejected, "Teil 1 erlaubt 0 → 4, die Seite verlangt ein Fach");
        captured.Rule.Should().Be(WmsRuleNames.SerialLocationRequired);
        atBin.Verdict.Should().Be(ScanVerdict.Added);
    }

    [Theory]
    [InlineData(ScanFunction.StoreIn)]
    [InlineData(ScanFunction.TransferIn)]
    public async Task Location_sets_the_target_or_names_the_cause_WR_S15_WR_S25(ScanFunction function)
    {
        var draft = Draft(function);

        var known = await Policy(function).EvaluateAsync(draft, Location("L1-1-A-01", BinId), Request(), CancellationToken.None);
        var invalid = await Policy(function).EvaluateAsync(draft, Location("L1-1", null), Request(), CancellationToken.None);

        known.Verdict.Should().Be(ScanVerdict.TargetSet);
        known.Target.Should().Be(new ScanTargetPlan(BinId, "L1-1-A-01"));
        invalid.Verdict.Should().Be(ScanVerdict.Rejected);
        invalid.Rule.Should().Be(WmsRuleNames.LocationCodeInvalid);
    }

    [Theory]
    [InlineData(ScanFunction.Dispose)]
    [InlineData(ScanFunction.TransferOut)]
    public async Task Location_is_rejected_where_no_target_is_needed(ScanFunction function)
    {
        var decision = await Policy(function).EvaluateAsync(Draft(function), Location("L1-1-A-01", BinId), Request(), CancellationToken.None);

        decision.Rule.Should().Be(ScanRuleNames.LocationNotSerial);
    }

    [Fact]
    public async Task Item_number_on_a_booking_page_asks_for_the_serial_number_WR_S13()
    {
        var decision = await kit.StoreIn.EvaluateAsync(Draft(ScanFunction.StoreIn), ItemNumber("A-100"), Request(), CancellationToken.None);

        decision.Rule.Should().Be(ScanRuleNames.ItemNumberScanned);
    }

    [Fact]
    public async Task Quantity_code_asks_for_the_quantity_with_the_previous_one_as_proposal_WR_S21()
    {
        var draft = Draft(ScanFunction.StoreIn);
        var code = QuantityCode("Q-1");

        var first = await kit.StoreIn.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);
        Scanned(draft, "Q-1", QuantityItemId, isSerial: false, quantity: 12m);
        var again = await kit.StoreIn.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);
        var added = await kit.StoreIn.EvaluateAsync(draft, Known(code), Request(15m), CancellationToken.None);

        first.Verdict.Should().Be(ScanVerdict.QuantityRequired);
        first.SuggestedQuantity.Should().Be(1m);
        again.SuggestedQuantity.Should().Be(12m);
        added.Line.Should().BeEquivalentTo(new ScanLinePlan("Q-1", code.SerialId, QuantityItemId, false, 15m));
    }

    [Fact]
    public async Task Dispose_of_a_quantity_item_needs_a_bin_with_stock_and_enough_stock()
    {
        var draft = Draft(ScanFunction.Dispose);
        var code = QuantityCode("Q-2");

        var none = await kit.Dispose.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);
        kit.Lookup.GetItemLocationsAsync(QuantityItemId, Arg.Any<CancellationToken>())
            .Returns([StockAt(BinId, "L1-1-A-01", 5m), StockAt(OtherBinId, "L1-1-A-02", 3m)]);
        var two = await kit.Dispose.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);
        kit.Lookup.GetItemLocationsAsync(QuantityItemId, Arg.Any<CancellationToken>()).Returns([StockAt(BinId, "L1-1-A-01", 5m)]);
        var asked = await kit.Dispose.EvaluateAsync(draft, Known(code), Request(), CancellationToken.None);
        var tooMany = await kit.Dispose.EvaluateAsync(draft, Known(code), Request(6m), CancellationToken.None);
        var fits = await kit.Dispose.EvaluateAsync(draft, Known(code), Request(5m), CancellationToken.None);

        none.Rule.Should().Be(WmsRuleNames.SourceRequired);
        none.Message.Should().Be("A-200 Schrauben: liegt in keinem Fach mit Bestand; Bestand ausserhalb der Fächer nur über die Handbuchung.");
        two.Verdict.Should().Be(ScanVerdict.ConfirmationRequired, "mehrere Fächer: Rückfrage «Aus welchem Fach?» (Fachwahl W6b)");
        two.Rule.Should().Be(ScanSourceChoice.Rule);
        two.Sources!.Select(source => source.Code).Should().Equal("L1-1-A-01", "L1-1-A-02");
        asked.Verdict.Should().Be(ScanVerdict.QuantityRequired);
        tooMany.Rule.Should().Be(WmsRuleNames.StockInsufficient);
        fits.Verdict.Should().Be(ScanVerdict.Added);
    }

    [Fact]
    public async Task Serial_scanned_twice_under_another_spelling_is_a_duplicate()
    {
        var draft = Draft(ScanFunction.Dispose);
        var code = Serial("S-9");
        draft.AddLine(Guid.NewGuid(), "S-9", code.SerialId, SerialItemId, true, 1m, false, false, DateTimeOffset.UnixEpoch, 2000);

        var decision = await kit.Dispose.EvaluateAsync(draft, Known(code with { Code = "s-9" }), Request(), CancellationToken.None);

        decision.Verdict.Should().Be(ScanVerdict.Duplicate);
    }

    [Theory]
    [InlineData(ScanFunction.StoreIn)]
    [InlineData(ScanFunction.TransferIn)]
    public async Task Completion_without_target_fails_WR_S25(ScanFunction function)
    {
        var draft = Draft(function);
        Scanned(draft, "S-1", SerialItemId);

        var completed = await Policy(function).CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        completed.IsFailed.Should().BeTrue();
        await kit.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
    }

    [Theory]
    [InlineData(ScanFunction.StoreIn, WmsBookingKind.Store, true)]
    [InlineData(ScanFunction.Dispose, WmsBookingKind.Dispose, false)]
    [InlineData(ScanFunction.TransferOut, WmsBookingKind.RelocateOut, false)]
    [InlineData(ScanFunction.TransferIn, WmsBookingKind.RelocateIn, true)]
    public async Task Completion_books_over_part_1_from_the_device(ScanFunction function, WmsBookingKind kind, bool withTarget)
    {
        var draft = Draft(function);
        if (withTarget)
        {
            draft.SetTarget(BinId, "L1-1-A-01");
        }

        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "Q-1", QuantityItemId, isSerial: false, quantity: 4m);
        var bookingId = Guid.NewGuid();
        Guid? target = withTarget ? BinId : null;

        var completed = await Policy(function).CompleteAsync(draft, bookingId, UserId, CancellationToken.None);

        completed.Value.Booked.Should().BeTrue();
        completed.Value.MovementCount.Should().Be(2);
        await kit.Engine.Received(1).BookAsync(
            kind,
            Arg.Is<WmsBookingInput>(input => input.BookingId == bookingId
                && input.ClientId == ClientId
                && input.Origin == WmsBookingEngine.OriginDevice
                && input.Lines[0].SerialNumber == "S-1" && input.Lines[0].ItemCode == null
                && input.Lines[1].SerialNumber == null && input.Lines[1].ItemCode == "Q-1" && input.Lines[1].Quantity == 4m
                && input.Lines.All(line => line.SourceLocationId == null && line.TargetLocationId == target)),
            null,
            UserId,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Warnings_of_a_successful_booking_reach_the_device_Abgleich_W6()
    {
        // Abgleich W6: S1 löscht die Liste auch mit Warnungen von Teil 1; vorher gingen sie verloren.
        var draft = Draft(ScanFunction.Dispose);
        Scanned(draft, "S-1", SerialItemId);
        const string warning = "Die Seriennummer S-1 hat kein Fach; der Bestand bleibt unverändert.";
        kit.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call =>
            Result.Ok(Applied(call.ArgAt<WmsBookingInput>(1)) with { Issues = [new WmsBookingIssue(1, WmsRuleNames.SerialState, warning, true)] }));

        var completed = await kit.Dispose.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        completed.Value.Booked.Should().BeTrue();
        completed.Value.Issues.Should().ContainSingle()
            .Which.Should().Match<ScanIssueDto>(issue => issue.Code == "S-1" && issue.ItemNumber == "A-100" && issue.Message == warning);
    }

    [Fact]
    public async Task Completion_books_one_operation_per_client_first_under_the_device_id()
    {
        var draft = Draft(ScanFunction.Dispose);
        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "B-1", ForeignItemId);
        Scanned(draft, "S-2", SerialItemId);
        var bookingId = Guid.NewGuid();
        var inputs = new List<WmsBookingInput>();
        kit.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call =>
        {
            inputs.Add(call.ArgAt<WmsBookingInput>(1));
            return Result.Ok(Applied(call.ArgAt<WmsBookingInput>(1)));
        });

        var completed = await kit.Dispose.CompleteAsync(draft, bookingId, UserId, CancellationToken.None);
        var again = FreeBookingSupport.BookingIdFor(bookingId, OtherClientId, 1);

        completed.Value.Booked.Should().BeTrue();
        completed.Value.MovementCount.Should().Be(3);
        inputs.Should().HaveCount(2);
        inputs[0].BookingId.Should().Be(bookingId);
        inputs[0].ClientId.Should().Be(ClientId);
        inputs[0].Lines.Select(line => line.SerialNumber).Should().Equal("S-1", "S-2");
        inputs[1].ClientId.Should().Be(OtherClientId);
        inputs[1].BookingId.Should().NotBe(bookingId).And.Be(again, "derselbe Abschluss ergibt dieselben Schlüssel");
    }

    [Fact]
    public async Task Refused_completion_returns_every_line_with_rule_and_item_number_WR_S27()
    {
        var draft = Draft(ScanFunction.Dispose);
        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "S-2", SerialItemId);
        kit.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call => Result.Ok(new WmsBookingResult(
            call.ArgAt<WmsBookingInput>(1).BookingId,
            false,
            false,
            0,
            0m,
            [new WmsBookingIssue(2, WmsRuleNames.SerialState, "Zeile 2 (S-2): Die Seriennummer ist im Zustand «bei Kunde».", false)],
            [])));

        var completed = await kit.Dispose.CompleteAsync(draft, Guid.NewGuid(), UserId, CancellationToken.None);

        completed.Value.Booked.Should().BeFalse();
        completed.Value.Issues.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new ScanIssueDto(2, "S-2", "A-100", WmsRuleNames.SerialState, "Zeile 2 (S-2): Die Seriennummer ist im Zustand «bei Kunde»."));
    }

    [Fact]
    public async Task Completion_of_an_empty_list_fails()
    {
        var completed = await kit.Dispose.CompleteAsync(Draft(ScanFunction.Dispose), Guid.NewGuid(), UserId, CancellationToken.None);

        completed.IsFailed.Should().BeTrue();
        completed.Errors[0].Message.Should().Be("Die Liste ist leer.");
    }

    [Fact]
    public void Policies_carry_the_right_of_their_function_WR_S06()
    {
        kit.Policies.ToDictionary(policy => policy.Function, policy => policy.Permission).Should().Equal(new Dictionary<ScanFunction, string>
        {
            [ScanFunction.AddSerials] = WmsScannerPermissions.Edit,
            [ScanFunction.StoreIn] = WmsScannerPermissions.Edit,
            [ScanFunction.Dispose] = WmsScannerPermissions.Delete,
            [ScanFunction.TransferOut] = WmsScannerPermissions.Edit,
            [ScanFunction.TransferIn] = WmsScannerPermissions.Edit,
        });
    }
}
