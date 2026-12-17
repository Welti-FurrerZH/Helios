using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Orders;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Devices.Orders.ScannerOrderTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Orders;

/// <summary>
/// Aufträge am Scanner über die Befehle der Listen (S1: <see cref="SubmitScan"/>, <see cref="CompleteScanDraft"/>) mit
/// den echten Regeln von S3 und Teil 1 im Speicher (Annehmen, Scannen, Zwischenspeichern, Abschliessen).
/// </summary>
public sealed class ScannerOrderFlowTests
{
    private readonly ScannerOrderTestKit kit = new();
    private readonly IScanClassifier classifier = Substitute.For<IScanClassifier>();
    private readonly Dictionary<string, ScanClass> scans = new(StringComparer.Ordinal);

    public ScannerOrderFlowTests()
    {
        classifier.ClassifyAsync(default!, default!, default).ReturnsForAnyArgs(call =>
        {
            var text = call.Arg<ScanInput>().Text;
            return scans.TryGetValue(text, out var scan)
                ? scan
                : new ScanClass(ScanClassKind.UnknownCode, text, ScanSymbology.QrCode, null, null, null, []);
        });
    }

    private IScanFunctionPolicy[] Policies => [kit.Issue, kit.Receipt];

    [Fact]
    public async Task Issue_is_accepted_scanned_and_booked_through_the_list_commands()
    {
        kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue), (QuantityItemId, 5m, WmsLineTypes.Issue));
        Recognise(Serial("S-1"));
        Recognise(QuantityCode("Q-1"));
        var draftId = await AcceptAsync(WmsDirection.Issue);
        var bookingId = Guid.NewGuid();
        var sent = CaptureBooking(bookingId);

        var serial = await ScanAsync(draftId, "S-1");
        var asked = await ScanAsync(draftId, "Q-1");
        var counted = await ScanAsync(draftId, "Q-1", 4m);
        var completed = await CompleteAsync(draftId, bookingId);

        serial.Value.Verdict.Should().Be(ScanVerdict.Added);
        asked.Value.Verdict.Should().Be(ScanVerdict.QuantityRequired);
        counted.Value.Verdict.Should().Be(ScanVerdict.Added);
        completed.Value.Should().Match<ScanCompletionDto>(result => result.Booked && !result.AlreadyBooked && result.Issues.Count == 0);
        sent.Should().ContainSingle().Which.Lines.Select(line => line.SerialNumber ?? line.ItemCode).Should().Equal("S-1", "Q-1");
        kit.Drafts.Drafts.Should().BeEmpty("der Abschluss löscht die Liste");
        await kit.Orders.OrderGateway.Received(1).RaiseTaskStatusAsync(TaskId, Arg.Any<int>(), Arg.Any<CancellationToken>());
        kit.Session.DidNotReceive().DiscardUnsavedChanges();
    }

    [Fact]
    public async Task Issue_quantity_code_in_several_bins_asks_for_the_bin_and_the_list_stays_empty_W6b()
    {
        kit.AddOrder((QuantityItemId, 5m, WmsLineTypes.Issue));
        kit.StockAt(QuantityItemId, (BinCode, 2m), ("L1-1-A-02", 3m));
        Recognise(QuantityCode("Q-1"));
        var draftId = await AcceptAsync(WmsDirection.Issue);

        var asked = await ScanAsync(draftId, "Q-1", 2m);

        asked.Value.Verdict.Should().Be(ScanVerdict.ConfirmationRequired);
        asked.Value.Rule.Should().Be(ScanSourceChoice.Rule);
        asked.Value.Sources.Select(source => source.Code).Should().Equal(BinCode, "L1-1-A-02");
        kit.Drafts.Drafts.Should().ContainSingle().Which.Lines.Should().BeEmpty();
    }

    [Fact]
    public async Task Receipt_without_inbound_tracking_is_scanned_committed_and_booked_to_the_bin_WR_S34_WR_S37()
    {
        kit.Orders.Tracking.HasInboundTrackingAsync(TaskId, Arg.Any<CancellationToken>()).Returns(false);
        kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Receipt));
        scans[BinCode] = new ScanClass(
            ScanClassKind.Location, BinCode, ScanSymbology.Code128, new WmsBinRefDto(BinCode, BinId, "L1 / 1 / A / 01", null, string.Empty), null, null, []);
        Recognise(Serial("S-1", state: SerialState.Issued));
        var draftId = await AcceptAsync(WmsDirection.Receipt);
        var draft = kit.Drafts.Drafts.Single();
        var bookingId = Guid.NewGuid();
        var sent = CaptureBooking(bookingId);

        var target = await ScanAsync(draftId, BinCode);
        var serial = await ScanAsync(draftId, "S-1");
        var foreign = draft.Lines.Single().IsForeign;
        var batch = await new CommitReceiptBatchHandler(kit.Orders.DeviceOrders, kit.Drafts, kit.Views, kit.Orders.Clock, User())
            .Handle(new CommitReceiptBatch(draftId), CancellationToken.None);
        var completed = await CompleteAsync(draftId, bookingId);

        target.Value.Verdict.Should().Be(ScanVerdict.TargetSet);
        serial.Value.Verdict.Should().Be(ScanVerdict.Added, "die Position steht auf der Etappe, auch ohne Tracking der Einlagerung");
        foreign.Should().BeFalse();
        batch.IsSuccess.Should().BeTrue();
        completed.Value.Booked.Should().BeTrue();
        completed.Value.Issues.Should().BeEmpty("ohne Tracking fehlt nur die Soll-Anzeige, nicht die Position");
        sent.Should().ContainSingle().Which.Lines.Should().ContainSingle().Which.TargetLocationId.Should().Be(BinId);
        await kit.Orders.Engine.Received(1).BookAsync(
            WmsBookingKind.ReceiveForOrder,
            Arg.Any<WmsBookingInput>(),
            Arg.Is<WmsOrderBookingContext>(context => !context.AllowAdditionalItems),
            UserId,
            Arg.Any<CancellationToken>());
        kit.Drafts.Drafts.Should().BeEmpty();
    }

    [Fact]
    public async Task Scan_and_completion_without_acceptance_show_one_text_WR_S36()
    {
        kit.AddOrder((SerialItemId, 1m, WmsLineTypes.Issue));
        Recognise(Serial("S-1"));
        var draft = kit.Draft(WmsDirection.Issue);
        Scanned(draft, "S-0", SerialItemId);

        var scanned = await ScanAsync(draft.Id.Value, "S-1");
        var completed = await CompleteAsync(draft.Id.Value, Guid.NewGuid());
        var policy = await kit.Issue.EvaluateAsync(draft, Known(Serial("S-1")), Request(), CancellationToken.None);

        scanned.IsFailed.Should().BeTrue();
        scanned.Errors[0].Message.Should().Be(ScannerOrderSupport.NotMine);
        completed.Errors[0].Message.Should().Be(ScannerOrderSupport.NotMine);
        policy.Message.Should().Be(ScannerOrderSupport.NotMine);
        draft.Lines.Should().ContainSingle();
        await kit.Orders.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
    }

    private void Recognise(WmsCodeInfo code) => scans[code.Code] = Known(code);

    private List<WmsBookingInput> CaptureBooking(Guid bookingId)
    {
        var sent = new List<WmsBookingInput>();
        kit.Orders.Engine.BookAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(call =>
            {
                sent.Add(call.ArgAt<WmsBookingInput>(1));
                return Result.Ok(Applied(bookingId));
            });
        return sent;
    }

    private async Task<Guid> AcceptAsync(WmsDirection direction)
    {
        var accepted = await new AcceptScannerOrderHandler(
                kit.Orders.DeviceOrders, kit.Orders.Directory, kit.Drafts, kit.Views, kit.Session, kit.Orders.Clock, User())
            .Handle(new AcceptScannerOrder(TaskId, direction), CancellationToken.None);
        accepted.IsSuccess.Should().BeTrue();
        return accepted.Value.Id;
    }

    private Task<Result<ScanResultDto>> ScanAsync(Guid draftId, string text, decimal? quantity = null) =>
        new SubmitScanHandler(kit.Drafts, classifier, Policies, kit.Views, kit.Orders.Directory, new WmsScannerSettings(), kit.Orders.Clock, User())
            .Handle(new SubmitScan(draftId, Guid.NewGuid(), text, null, quantity, ScanConfirmation.None), CancellationToken.None);

    private Task<Result<ScanCompletionDto>> CompleteAsync(Guid draftId, Guid bookingId) =>
        new CompleteScanDraftHandler(
                kit.Drafts, Policies, kit.Orders.Engine, Substitute.For<IWmsBookingRepository>(), kit.Orders.Directory, kit.Session, User())
            .Handle(new CompleteScanDraft(draftId, bookingId), CancellationToken.None);
}
