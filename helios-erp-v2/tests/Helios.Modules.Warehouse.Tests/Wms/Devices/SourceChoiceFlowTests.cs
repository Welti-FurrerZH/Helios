using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Application.Wms.Devices.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Wms.Bookings;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Orders;
using NSubstitute;
using Xunit;
using FreeKit = Helios.Modules.Warehouse.Tests.Wms.Devices.Functions.ScannerFunctionTestKit;
using OrderKit = Helios.Modules.Warehouse.Tests.Wms.Devices.Orders.ScannerOrderTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices;

/// <summary>
/// Fachwahl am Gerät (W6b) durch die Befehle der Listen (S1: <see cref="SubmitScan"/>, <see cref="CompleteScanDraft"/>):
/// Rückfrage, derselbe Scan mit dem gewählten Fach, eigene Zeile je Fach, Abschluss aus genau diesem Fach über Teil 1
/// (auch mit dem echten Buchungsdienst). Erfundene Werte.
/// </summary>
public sealed class SourceChoiceFlowTests
{
    private static readonly Guid SecondBinId = Guid.Parse("5fc10000-0000-4000-8000-0000000000b2");
    private const string SecondBin = "L1-1-B-02";
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static WmsItemLocationDto At(Guid id, string code, decimal quantity) => new(id, code, quantity, DateTimeOffset.UnixEpoch);

    // ---- Auftrag Auslagern -----------------------------------------------------------------------

    [Fact]
    public async Task Order_issue_question_then_same_scan_with_the_bin_then_completion_books_from_that_bin()
    {
        var kit = new OrderKit();
        kit.AddOrder((OrderKit.QuantityItemId, 5m, WmsLineTypes.Issue));
        kit.Lookup.GetItemLocationsAsync(OrderKit.QuantityItemId, Arg.Any<CancellationToken>())
            .Returns([At(OrderKit.BinId, OrderKit.BinCode, 2m), At(SecondBinId, SecondBin, 6m)]);
        var classifier = new TestClassifier { Classify = (input, _) => OrderKit.Known(OrderKit.QuantityCode(input.Text.Trim())) };
        var draftId = await AcceptAsync(kit);
        var sent = new List<WmsBookingInput>();
        var bookingId = Guid.NewGuid();
        kit.Orders.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call =>
        {
            sent.Add(call.ArgAt<WmsBookingInput>(1));
            return Result.Ok(OrderKit.Applied(bookingId));
        });
        var scanId = Guid.NewGuid();

        var asked = await ScanAsync(kit, classifier, draftId, scanId, null, null);
        var quantity = await ScanAsync(kit, classifier, draftId, scanId, SecondBinId, null);
        var added = await ScanAsync(kit, classifier, draftId, scanId, SecondBinId, 4m);
        var line = kit.Drafts.Drafts.Single().Lines.Single();
        var completed = await new CompleteScanDraftHandler(
                kit.Drafts, [kit.Issue, kit.Receipt], kit.Orders.Engine, Substitute.For<IWmsBookingRepository>(), kit.Orders.Directory, kit.Session, OrderKit.User())
            .Handle(new CompleteScanDraft(draftId, bookingId), CancellationToken.None);

        asked.Value.Verdict.Should().Be(ScanVerdict.ConfirmationRequired);
        asked.Value.Rule.Should().Be(ScanSourceChoice.Rule);
        asked.Value.Sources.Select(source => (source.LocationId, source.Code, source.Quantity))
            .Should().Equal((OrderKit.BinId, OrderKit.BinCode, 2m), (SecondBinId, SecondBin, 6m));
        quantity.Value.Verdict.Should().Be(ScanVerdict.QuantityRequired);
        quantity.Value.Sources.Should().BeEmpty();
        added.Value.Verdict.Should().Be(ScanVerdict.Added);
        line.SourceLocationId.Should().Be(SecondBinId);
        line.SourceCode.Should().Be(SecondBin);
        completed.Value.Booked.Should().BeTrue();
        sent.Should().ContainSingle().Which.Lines.Should().ContainSingle()
            .Which.Should().Match<WmsBookingLineInput>(input => input.SourceLocationId == SecondBinId && input.ItemCode == "Q-1" && input.Quantity == 4m);
    }

    [Fact]
    public async Task Same_code_from_two_bins_gives_two_lines_and_a_rescan_replaces_only_the_line_of_its_bin_WR_S21()
    {
        var kit = new OrderKit();
        kit.AddOrder((OrderKit.QuantityItemId, 10m, WmsLineTypes.Issue));
        kit.Lookup.GetItemLocationsAsync(OrderKit.QuantityItemId, Arg.Any<CancellationToken>())
            .Returns([At(OrderKit.BinId, OrderKit.BinCode, 5m), At(SecondBinId, SecondBin, 5m)]);
        var classifier = new TestClassifier { Classify = (input, _) => OrderKit.Known(OrderKit.QuantityCode(input.Text.Trim())) };
        var draftId = await AcceptAsync(kit);

        await ScanAsync(kit, classifier, draftId, Guid.NewGuid(), OrderKit.BinId, 2m);
        await ScanAsync(kit, classifier, draftId, Guid.NewGuid(), SecondBinId, 3m);
        var replaced = await ScanAsync(kit, classifier, draftId, Guid.NewGuid(), OrderKit.BinId, 4m);

        replaced.Value.Verdict.Should().Be(ScanVerdict.Added);
        kit.Drafts.Drafts.Single().Lines.Select(line => (line.Code, line.SourceLocationId, line.Quantity))
            .Should().Equal(("Q-1", OrderKit.BinId, 4m), ("Q-1", SecondBinId, 3m));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Bin_without_code_and_a_path_over_100_characters_is_accepted_with_and_without_question(bool twoBins)
    {
        // Nachprüfung FW: Der Platzcode der Quelle ist für ein Fach ohne vollständige Kette sein Pfad; länger als 100
        // Zeichen scheiterte der Scan mit 422, auch beim einzigen Fach ohne Rückfrage (vor FW ohne Quelle angenommen).
        var kit = new OrderKit();
        kit.AddOrder((OrderKit.QuantityItemId, 5m, WmsLineTypes.Issue));
        var path = string.Join(" / ", new string('L', 120), new string('R', 60), "Fach 7");
        IReadOnlyList<WmsItemLocationDto> bins = twoBins
            ? [At(OrderKit.BinId, path, 3m), At(SecondBinId, SecondBin, 6m)]
            : [At(OrderKit.BinId, path, 3m)];
        kit.Lookup.GetItemLocationsAsync(OrderKit.QuantityItemId, Arg.Any<CancellationToken>()).Returns(bins);
        var classifier = new TestClassifier { Classify = (input, _) => OrderKit.Known(OrderKit.QuantityCode(input.Text.Trim())) };
        var draftId = await AcceptAsync(kit);
        var scanId = Guid.NewGuid();

        var first = await ScanAsync(kit, classifier, draftId, scanId, null, 2m);
        var added = twoBins ? await ScanAsync(kit, classifier, draftId, scanId, OrderKit.BinId, 2m) : first;
        var line = kit.Drafts.Drafts.Single().Lines.Single();

        first.IsSuccess.Should().BeTrue(string.Join("; ", first.Errors.Select(error => error.Message)));
        if (twoBins)
        {
            first.Value.Rule.Should().Be(ScanSourceChoice.Rule);
            first.Value.Sources.Select(source => source.Code).Should().Equal(path, SecondBin);
        }

        added.IsSuccess.Should().BeTrue(string.Join("; ", added.Errors.Select(error => error.Message)));
        added.Value.Verdict.Should().Be(ScanVerdict.Added);
        line.SourceLocationId.Should().Be(OrderKit.BinId);
        line.SourceCode.Should().HaveLength(100).And.EndWith(" / Fach 7");
    }

    // ---- Entsorgen mit dem echten Buchungsdienst von Teil 1 -------------------------------------------

    [Fact]
    public async Task Dispose_completion_books_from_exactly_the_chosen_bin_with_the_real_engine()
    {
        var fixture = new WmsBookingFixture();
        var zurich = fixture.Bin("Zürich");
        var basel = fixture.Bin("Basel");
        var item = fixture.Item("Kabel");
        var code = fixture.ItemCode("KABEL-01", item);
        fixture.Put(zurich, item, 5m);
        fixture.Put(basel, item, 7m);
        var (drafts, draft) = Stored(ScanFunction.Dispose);
        draft.AddLine(Guid.NewGuid(), "KABEL-01", code.Id.Value, item, false, 4m, false, false, Now, 2000, basel.Id.Value, "Basel");

        var completed = await CompleteWithEngine(fixture, drafts, draft);

        completed.Value.Booked.Should().BeTrue(string.Join("; ", completed.Value.Issues.Select(issue => issue.Message)));
        fixture.QuantityAt(basel, item).Should().Be(3m);
        fixture.QuantityAt(zurich, item).Should().Be(5m, "aus dem anderen Fach geht nichts");
        drafts.Removed.Should().ContainSingle();
    }

    [Fact]
    public async Task Dispose_completion_refuses_when_the_chosen_bin_no_longer_holds_enough()
    {
        var fixture = new WmsBookingFixture();
        var zurich = fixture.Bin("Zürich");
        var basel = fixture.Bin("Basel");
        var item = fixture.Item("Kabel");
        var code = fixture.ItemCode("KABEL-01", item);
        fixture.Put(zurich, item, 5m);
        fixture.Put(basel, item, 2m);
        var (drafts, draft) = Stored(ScanFunction.Dispose);
        draft.AddLine(Guid.NewGuid(), "KABEL-01", code.Id.Value, item, false, 4m, false, false, Now, 2000, basel.Id.Value, "Basel");

        var completed = await CompleteWithEngine(fixture, drafts, draft);

        completed.Value.Booked.Should().BeFalse();
        completed.Value.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsRuleNames.StockInsufficient);
        fixture.Lb.Session.Discards.Should().Be(1);
        drafts.Drafts.Should().ContainSingle("die Liste bleibt (WR-S27)");
    }

    [Fact]
    public async Task Dispose_line_without_source_still_needs_a_single_bin_in_part_1()
    {
        // Gegenprobe: Ohne die Fachwahl (Zeile ohne Quelle) lehnt Teil 1 zwei Fächer mit Bestand ab (Kern WR-43).
        var fixture = new WmsBookingFixture();
        var item = fixture.Item("Kabel");
        var code = fixture.ItemCode("KABEL-01", item);
        fixture.Put(fixture.Bin("Zürich"), item, 5m);
        fixture.Put(fixture.Bin("Basel"), item, 7m);
        var (drafts, draft) = Stored(ScanFunction.Dispose);
        draft.AddLine(Guid.NewGuid(), "KABEL-01", code.Id.Value, item, false, 4m, false, false, Now, 2000);

        var completed = await CompleteWithEngine(fixture, drafts, draft);

        completed.Value.Booked.Should().BeFalse();
        completed.Value.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsRuleNames.SourceRequired);
    }

    [Fact]
    public async Task Transfer_out_completion_passes_the_source_of_each_quantity_line()
    {
        var kit = new FreeKit();
        var draft = FreeKit.Draft(ScanFunction.TransferOut);
        draft.AddLine(Guid.NewGuid(), "Q-1", Guid.NewGuid(), FreeKit.QuantityItemId, false, 2m, false, false, Now, 2000, FreeKit.BinId, "L1-1-A-01");
        draft.AddLine(Guid.NewGuid(), "Q-1", Guid.NewGuid(), FreeKit.QuantityItemId, false, 1m, false, false, Now, 2000, FreeKit.OtherBinId, "L1-1-A-02");
        FreeKit.Scanned(draft, "S-1", FreeKit.SerialItemId);

        var completed = await kit.TransferOut.CompleteAsync(draft, Guid.NewGuid(), FreeKit.UserId, CancellationToken.None);

        completed.Value.Booked.Should().BeTrue();
        await kit.Engine.Received(1).BookAsync(
            WmsBookingKind.RelocateOut,
            Arg.Is<WmsBookingInput>(input => input.Lines.Count == 3
                && input.Lines[0].SourceLocationId == FreeKit.BinId
                && input.Lines[1].SourceLocationId == FreeKit.OtherBinId
                && input.Lines[2].SourceLocationId == null),
            null,
            FreeKit.UserId,
            Arg.Any<CancellationToken>());
    }

    // ---- Hilfen --------------------------------------------------------------------------------

    private static async Task<Guid> AcceptAsync(OrderKit kit)
    {
        var accepted = await new AcceptScannerOrderHandler(
                kit.Orders.DeviceOrders, kit.Orders.Directory, kit.Drafts, kit.Views, kit.Session, kit.Orders.Clock, OrderKit.User())
            .Handle(new AcceptScannerOrder(OrderKit.TaskId, WmsDirection.Issue), CancellationToken.None);
        accepted.IsSuccess.Should().BeTrue(string.Join("; ", accepted.Errors.Select(error => error.Message)));
        return accepted.Value.Id;
    }

    private static Task<Result<ScanResultDto>> ScanAsync(OrderKit kit, TestClassifier classifier, Guid draftId, Guid scanId, Guid? source, decimal? quantity) =>
        new SubmitScanHandler(kit.Drafts, classifier, [kit.Issue, kit.Receipt], kit.Views, kit.Orders.Directory, new WmsScannerSettings(), kit.Orders.Clock, OrderKit.User())
            .Handle(new SubmitScan(draftId, scanId, "Q-1", null, quantity, ScanConfirmation.None, source), CancellationToken.None);

    private static (MemoryScanDrafts Drafts, ScanDraft Draft) Stored(ScanFunction function)
    {
        var drafts = new MemoryScanDrafts();
        var draft = ScanDraft.OpenFree(ScanDraftId.New(), FreeKit.UserId, function);
        drafts.Add(draft);
        return (drafts, draft);
    }

    private static Task<Result<ScanCompletionDto>> CompleteWithEngine(WmsBookingFixture fixture, MemoryScanDrafts drafts, ScanDraft draft)
    {
        var engine = fixture.Engine();
        var policy = new DisposePolicy(Substitute.For<IWmsScanLookup>(), engine, fixture.Items);
        return new CompleteScanDraftHandler(drafts, [policy], engine, fixture.Bookings, Substitute.For<IWmsTaskDirectory>(), fixture.Lb.Session, FreeKit.User())
            .Handle(new CompleteScanDraft(draft.Id.Value, Guid.NewGuid()), CancellationToken.None);
    }
}
