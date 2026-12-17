using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Orders;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Wms.Orders;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Orders;

/// <summary>Scanlisten im Speicher (verfolgt wie der Kontext: dieselben Objekte).</summary>
internal sealed class MemoryOrderScanDrafts : IScanDraftRepository
{
    public List<ScanDraft> Drafts { get; } = [];

    public List<ScanDraft> Removed { get; } = [];

    public Task<ScanDraft?> GetAsync(ScanDraftId id, CancellationToken ct = default) =>
        Task.FromResult(Drafts.Find(draft => draft.Id == id));

    public Task<ScanDraft?> FindOpenAsync(Guid userId, ScanFunction function, CancellationToken ct = default) =>
        Task.FromResult(Drafts.Find(draft => draft.UserId == userId && draft.Function == function && draft.TaskId is null));

    public Task<ScanDraft?> FindForTaskAsync(Guid taskId, ScanFunction function, CancellationToken ct = default) =>
        Task.FromResult(Drafts.Find(draft => draft.TaskId == taskId && draft.Function == function));

    public Task<(IReadOnlyList<ScanDraft> Items, int Total)> SearchOpenAsync(
        ScanFunction? function,
        Guid? userId,
        int skip,
        int take,
        CancellationToken ct = default)
    {
        var found = Drafts.Where(draft => (function is null || draft.Function == function) && (userId is null || draft.UserId == userId)).ToList();
        return Task.FromResult<(IReadOnlyList<ScanDraft>, int)>((found.Skip(skip).Take(take).ToList(), found.Count));
    }

    public void Add(ScanDraft draft) => Drafts.Add(draft);

    public void Remove(ScanDraft draft)
    {
        Drafts.Remove(draft);
        Removed.Add(draft);
    }
}

/// <summary>Aufbau der Tests der Aufträge am Scanner über die echten Verträge von Teil 1 im Speicher (erfundene Werte).</summary>
internal sealed class ScannerOrderTestKit
{
    public static readonly Guid TaskId = WmsOrderTestKit.TaskId;
    public static readonly Guid UserId = WmsOrderTestKit.UserId;
    public static readonly Guid OtherUserId = WmsOrderTestKit.OtherUserId;
    public static readonly Guid SerialItemId = WmsOrderTestKit.ItemId;
    public static readonly Guid QuantityItemId = WmsOrderTestKit.SecondItemId;
    public static readonly Guid ForeignItemId = Guid.Parse("7a1f0000-0000-4000-8000-000000000044");
    public static readonly Guid BinId = Guid.Parse("7a1f0000-0000-4000-8000-000000000081");
    public const string BinCode = "L1-1-A-01";

    public ScannerOrderTestKit()
    {
        Orders.TaskInfoIs(TaskId, new DateOnly(2026, 12, 16));
        Orders.Items.Items.Add(new WmsItemSummary(ForeignItemId, WmsOrderTestKit.ClientId, "A-300", "Rahmen", true));
        Orders.OrderGateway.RaiseTaskStatusAsync(default, default, default).ReturnsForAnyArgs(Result.Ok());
        Orders.Tracking.HasInboundTrackingAsync(TaskId, Arg.Any<CancellationToken>()).Returns(true);
        Lookup.CheckForPurposeAsync(default, default!, default, default).ReturnsForAnyArgs(new WmsCodeCheck(true, null, string.Empty, false));
        StockAt(QuantityItemId, (BinCode, 100m));
        Views.BuildAsync(default!, default, default).ReturnsForAnyArgs(call => Dto(call.Arg<ScanDraft>()));
        Hook = new ScanDraftReleaseHook(Drafts);
        Orders.ReleaseHook.OnReleasedAsync(default, default, default)
            .ReturnsForAnyArgs(call => Hook.OnReleasedAsync(call.ArgAt<Guid>(0), call.ArgAt<int>(1), call.ArgAt<CancellationToken>(2)));
        Issue = new OrderIssuePolicy(Orders.DeviceOrders, Orders.Directory, Lookup, Session, NullLogger<OrderIssuePolicy>.Instance);
        Receipt = new OrderReceiptPolicy(Orders.DeviceOrders, Orders.Directory, Lookup, Session, NullLogger<OrderReceiptPolicy>.Instance);
    }

    public WmsOrderTestKit Orders { get; } = new();

    public MemoryOrderScanDrafts Drafts { get; } = new();

    public IWmsScanLookup Lookup { get; } = Substitute.For<IWmsScanLookup>();

    public IScanDraftViews Views { get; } = Substitute.For<IScanDraftViews>();

    public IStockBookingSession Session { get; } = Substitute.For<IStockBookingSession>();

    public ScanDraftReleaseHook Hook { get; }

    public OrderIssuePolicy Issue { get; }

    public OrderReceiptPolicy Receipt { get; }

    /// <summary>Ein Lagerauftrag mit Zeilen (Artikel, Menge, Auftragsart).</summary>
    public WmsOrder AddOrder(params (Guid ItemId, decimal Quantity, int LineType)[] lines) => Orders.AddOrder(lines);

    /// <summary>Bestand des Kundenartikels je Fach (Fachhinweise von Teil 1; das erste Fach ist <see cref="BinId"/>).</summary>
    public void StockAt(Guid itemId, params (string Code, decimal Quantity)[] bins)
    {
        IReadOnlyList<WmsItemLocationDto> locations =
            [.. bins.Select((bin, index) => new WmsItemLocationDto(index == 0 ? BinId : Guid.NewGuid(), bin.Code, bin.Quantity, DateTimeOffset.UnixEpoch))];
        Lookup.GetItemLocationsAsync(itemId, Arg.Any<CancellationToken>()).Returns(locations);
    }

    /// <summary>Sperre der Etappe in der Richtung.</summary>
    public static void Lock(WmsOrder order, WmsDirection direction, Guid? userId = null) =>
        order.Lock(TaskId, userId ?? UserId, direction, DateTimeOffset.UnixEpoch, false);

    /// <summary>Eine Liste der Etappe (nicht im Speicher abgelegt, wenn <paramref name="store"/> falsch).</summary>
    public ScanDraft Draft(WmsDirection direction, Guid? userId = null, bool store = true)
    {
        var draft = ScanDraft.OpenForTask(
            ScanDraftId.New(),
            userId ?? UserId,
            direction == WmsDirection.Issue ? ScanFunction.OrderIssue : ScanFunction.OrderReceipt,
            WmsOrderTestKit.OrderId,
            TaskId);
        if (store)
        {
            Drafts.Add(draft);
        }

        return draft;
    }

    /// <summary>Eine Zeile wie nach einem Scan.</summary>
    public static ScanDraftLine Scanned(
        ScanDraft draft,
        string code,
        Guid itemId,
        bool isSerial = true,
        decimal quantity = 1m,
        bool isForeign = false,
        bool overbookingConfirmed = false) =>
        draft.AddLine(Guid.NewGuid(), code, Guid.NewGuid(), itemId, isSerial, quantity, isForeign, overbookingConfirmed, DateTimeOffset.UnixEpoch, 2000);

    /// <summary>Seriennummer an Lager des Lagerkunden.</summary>
    public static WmsCodeInfo Serial(string code, Guid? itemId = null, SerialState state = SerialState.InStock) =>
        new(Guid.NewGuid(), code, itemId ?? SerialItemId, "A-100", "Vitrine", WmsOrderTestKit.ClientId, true, state, BinId, "L1-1-A-01", null);

    /// <summary>Artikelcode eines Mengenartikels.</summary>
    public static WmsCodeInfo QuantityCode(string code, Guid? itemId = null) =>
        new(Guid.NewGuid(), code, itemId ?? QuantityItemId, "A-200", "Sockel", WmsOrderTestKit.ClientId, false, SerialState.InStock, null, string.Empty, null);

    /// <summary>Ein erkannter Code.</summary>
    public static ScanClass Known(WmsCodeInfo code) =>
        new(ScanClassKind.KnownCode, code.Code, ScanSymbology.QrCode, null, code, null, []);

    /// <summary>Ein Scan ohne Menge und Rückfrage.</summary>
    public static ScanRequest Request(decimal? quantity = null, ScanConfirmation confirm = ScanConfirmation.None) =>
        new(Guid.NewGuid(), "x", null, quantity, confirm);

    /// <summary>Angemeldeter Benutzer mit Rechten.</summary>
    public static WmsOrderTestUser User(Guid? id = null, params string[] permissions) =>
        new(id ?? UserId, permissions.Length == 0 ? [WmsScannerPermissions.View, WmsScannerPermissions.Edit] : permissions);

    /// <summary>Gelungene Buchung.</summary>
    public static WmsBookingResult Applied(Guid bookingId) => new(bookingId, true, false, 2, 2m, [], [Guid.NewGuid(), Guid.NewGuid()]);

    private static ScanDraftDto Dto(ScanDraft draft) =>
        new(
            draft.Id.Value,
            draft.Function,
            draft.TaskId,
            "Titel",
            null,
            string.Empty,
            null,
            string.Empty,
            draft.TargetCode,
            [.. draft.Lines.GroupBy(line => line.ItemId).Select(group => new ScanDraftItemDto(
                group.Key,
                string.Empty,
                string.Empty,
                group.First().IsSerial,
                null,
                group.Sum(line => line.Quantity),
                OrderLineState.Open,
                [],
                string.Empty,
                string.Empty,
                string.Empty,
                [.. group.Select(line => new ScanDraftLineDto(line.Id, line.Code, line.Quantity, line.TargetCode, line.IsCommitted))]))],
            ScanDraftViews.CanComplete(draft),
            draft.UncommittedCount,
            DateTimeOffset.UnixEpoch,
            draft.Version);
}
