using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Tests.Bookings;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Modules.Warehouse.Tests.Wms.Bookings;
using Helios.Modules.Warehouse.Tests.Wms.Orders;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>
/// Handbuchung auf eine Etappe mit dem echten Lagerauftrag (WA: <see cref="WmsDeviceOrders"/>, <see cref="WmsTaskDirectory"/>),
/// dem echten Buchungsdienst (WB) und dem Buchungsweg von LB über die Speicher-Doppel.
/// </summary>
public sealed class WmsDeskTaskFlowTests
{
    private static readonly Guid Client = WmsBookingFixture.ClientId;
    private static readonly Guid TaskId = BookingFixture.TaskId;

    private readonly WmsBookingFixture _wb = new();
    private readonly WmsOrderTestKit _kit = new();
    private readonly IWmsTaskReleaseHook _hook = Substitute.For<IWmsTaskReleaseHook>();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();
    private readonly IWmsLocationAdmin _admin = Substitute.For<IWmsLocationAdmin>();
    private readonly IWmsLocationCodes _codes = Substitute.For<IWmsLocationCodes>();
    private readonly StorageLocation _bin;
    private readonly Guid _item;

    public WmsDeskTaskFlowTests()
    {
        _wb.Lb.User = StructureUsers.User(
            _wb.Lb.Structure.Names,
            StructureFixture.DepartmentA,
            WarehousePermissions.StockView,
            WarehousePermissions.StockEdit,
            WmsPermissions.DeskBookingsEdit);
        var chain = _wb.Lb.Structure.Chain("Zürich", StructureFixture.DepartmentA);
        _bin = chain.Bin;
        _admin.ListWmsWarehouseIdsAsync(Arg.Any<CancellationToken>()).Returns(new List<Guid> { chain.Warehouse.Id.Value });
        _codes.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(call =>
            (IReadOnlyDictionary<Guid, WmsLocationCodeInfo>)call.Arg<IReadOnlyCollection<Guid>>().ToDictionary(
                id => id,
                id => new WmsLocationCodeInfo(id, StorageLocationKind.Bin, "F1", "F1", "ZH-EG-R1-F1", "Pfad", chain.Warehouse.Id.Value, true, false)));
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);
        _clients.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => DeskFixture.Client(call.Arg<Guid>(), "Museum Muster"));
        _kit.TaskInfoIs(TaskId, new DateOnly(2026, 12, 15), orderNumber: BookingFixture.OrderNumber, taskNumber: 1);
        _kit.OrderGateway.RaiseTaskStatusAsync(default, default, default).ReturnsForAnyArgs(Result.Ok());

        _item = _wb.Item("Vitrine", serials: true);
        var summary = _wb.Items.Items[_item];
        _kit.Items.Items.Add(summary);
    }

    [Fact]
    public async Task Auslagern_auf_Etappe_liefert_aus_schliesst_die_Richtung_gibt_die_Sperre_frei_und_meldet_nach()
    {
        var order = Order((_item, 2m, WmsLineTypes.Issue), (_item, 1m, WmsLineTypes.Receipt));
        var first = _wb.Serial("SN-1", _item, SerialState.InStock, _bin);
        var second = _wb.Serial("SN-2", _item, SerialState.InStock, _bin);
        _wb.Put(_bin, _item, 2m);

        var result = await BookAsync(RemoveForTask("SN-1", "SN-2"));

        result.ShouldApply().Issues.Should().ContainSingle(issue => issue.Rule == WmsDeskRuleNames.TaskClosedDirection);
        first.State.Should().Be(SerialState.Issued);
        second.State.Should().Be(SerialState.Issued);
        _wb.QuantityAt(_bin, _item).Should().Be(0m);
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Completed)
            .And.Subject.Single().DeliveredQuantity.Should().Be(2m);
        order.LinesOf(TaskId, WmsDirection.Receipt).Should().OnlyContain(line => line.ProcessingState != WmsProcessingState.Completed);
        order.GetTask(TaskId).LockedByUserId.Should().BeNull();
        await _hook.Received(1).OnReleasedAsync(TaskId, (int)WmsDirection.Issue, Arg.Any<CancellationToken>());
        await _kit.OrderGateway.ReceivedWithAnyArgs(1).RaiseTaskStatusAsync(default, default, default);
        order.GetTask(TaskId).TaskStatusSync.Should().Be(SyncState.Done);

        // WR-96: Tracking-Grundstufe 30 je Stück, Journal «Ausgang» mit der Kundenartikel-Zeile.
        var line = order.LinesOf(TaskId, WmsDirection.Issue).Single();
        _wb.Tracking.Stages.Should().HaveCount(2).And.OnlyContain(stage =>
            stage.Direction == TrackingDirection.Outbound && stage.TaskId == TaskId && stage.ItemId == _item && stage.Quantity == 1m);
        _wb.Tracking.Stages.Select(stage => stage.SerialNumberId).Should().BeEquivalentTo(new Guid?[] { first.Id.Value, second.Id.Value });
        first.JournalEntries.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Move = SerialMove.Outbound,
            State = SerialState.Issued,
            Quantity = 1m,
            OrderLineId = (Guid?)line.Id.Value,
            Remarks = "Lieferung",
        });
    }

    [Fact]
    public async Task Einlagern_auf_Etappe_setzt_Zustand_2_mit_Tracking_20_und_ohne_Nachmeldung()
    {
        var order = Order((_item, 2m, WmsLineTypes.Receipt), (_item, 1m, WmsLineTypes.Issue));
        var back = _wb.Serial("SN-1", _item, SerialState.Issued);
        var captured = _wb.Serial("SN-2", _item);

        var result = await BookAsync(StoreForTask("SN-1", "SN-2"));

        result.ShouldApply().Issues.Should().ContainSingle(issue => issue.Rule == WmsDeskRuleNames.TaskClosedDirection);
        back.State.Should().Be(SerialState.InStockReturned);
        back.LocationId.Should().Be(_bin.Id);
        captured.State.Should().Be(SerialState.InStockReturned);
        _wb.QuantityAt(_bin, _item).Should().Be(2m);
        order.LinesOf(TaskId, WmsDirection.Receipt).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Completed)
            .And.Subject.Single().DeliveredQuantity.Should().Be(2m);
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState != WmsProcessingState.Completed);
        order.GetTask(TaskId).LockedByUserId.Should().BeNull();
        _wb.Tracking.Stages.Should().HaveCount(2).And.OnlyContain(stage => stage.Direction == TrackingDirection.Inbound && stage.TaskId == TaskId);
        back.JournalEntries.Should().ContainSingle().Which.Move.Should().Be(SerialMove.Inbound);
        await _hook.Received(1).OnReleasedAsync(TaskId, (int)WmsDirection.Receipt, Arg.Any<CancellationToken>());
        await _kit.OrderGateway.DidNotReceiveWithAnyArgs().RaiseTaskStatusAsync(default, default, default);
    }

    [Fact]
    public async Task Ueberbucht_wird_abgelehnt_ohne_Bestand_und_Seriennummern_zu_aendern()
    {
        Order((_item, 1m, WmsLineTypes.Issue));
        var first = _wb.Serial("SN-1", _item, SerialState.InStock, _bin);
        var second = _wb.Serial("SN-2", _item, SerialState.InStock, _bin);
        _wb.Put(_bin, _item, 2m);

        var result = await BookAsync(RemoveForTask("SN-1", "SN-2"));

        result.ShouldRefuse(WmsRuleNames.LineOverbooked);
        first.State.Should().Be(SerialState.InStock);
        second.State.Should().Be(SerialState.InStock);
        _wb.QuantityAt(_bin, _item).Should().Be(2m);
        _wb.Stock.Movements.Should().BeEmpty();
        _wb.Lb.Session.Discards.Should().BeGreaterThanOrEqualTo(1);
        await _hook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);
    }

    [Fact]
    public async Task Artikel_nicht_auf_dem_Auftrag_wird_abgelehnt()
    {
        var sockel = _wb.Item("Sockel", serials: true);
        _kit.Items.Items.Add(_wb.Items.Items[sockel]);
        Order((sockel, 1m, WmsLineTypes.Issue));
        var serial = _wb.Serial("SN-1", _item, SerialState.InStock, _bin);
        _wb.Put(_bin, _item, 1m);

        var result = await BookAsync(RemoveForTask("SN-1"));

        result.ShouldRefuse(WmsRuleNames.LineNotOnTask);
        serial.State.Should().Be(SerialState.InStock);
        _wb.Stock.Movements.Should().BeEmpty();
    }

    /// <summary>
    /// Nachprüfung W5 (Meldung WR-93): Zwei Zeilen desselben Kundenartikels, eine Seriennummer: die zweite Zeile erhält
    /// keine Zuteilung und zählt als «ohne Lieferung» (vorher 0).
    /// </summary>
    [Fact]
    public async Task Zweite_Zeile_desselben_Kundenartikels_ohne_Zuteilung_zaehlt_als_ohne_Lieferung()
    {
        var order = Order((_item, 1m, WmsLineTypes.Issue), (_item, 1m, WmsLineTypes.Issue));
        _wb.Serial("SN-1", _item, SerialState.InStock, _bin);
        _wb.Put(_bin, _item, 1m);

        var result = await BookAsync(RemoveForTask("SN-1"));

        result.ShouldApply().Issues.Should().ContainSingle(issue => issue.Rule == WmsDeskRuleNames.TaskClosedDirection)
            .Which.Message.Should().Be("Die Auslagerung der Etappe 150-00123-M1 ist abgeschlossen; 1 Zeilen ohne Lieferung.");
        order.LinesOf(TaskId, WmsDirection.Issue).Select(line => line.DeliveredQuantity).Should().Equal(1m, 0m);
    }

    /// <summary>Nachprüfung W5: Sperre eines anderen Benutzers in der anderen Richtung → <c>wms.task.locked</c>, nichts geändert.</summary>
    [Fact]
    public async Task Von_einem_anderen_Benutzer_in_der_anderen_Richtung_gesperrt_bucht_nichts()
    {
        var order = Order((_item, 1m, WmsLineTypes.Issue), (_item, 1m, WmsLineTypes.Receipt));
        order.Lock(TaskId, WmsOrderTestKit.OtherUserId, WmsDirection.Receipt, DateTimeOffset.UnixEpoch, isAdministrator: false);
        var serial = _wb.Serial("SN-1", _item, SerialState.InStock, _bin);
        _wb.Put(_bin, _item, 1m);

        var result = await BookAsync(RemoveForTask("SN-1"));

        result.IsSuccess.Should().BeTrue();
        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Rule = WmsRuleNames.TaskLocked,
            Message = "Die Etappe 150-00123-M1 ist in Bearbeitung von Beispiel Bea.",
        });
        order.GetTask(TaskId).LockedByUserId.Should().Be(WmsOrderTestKit.OtherUserId);
        order.GetTask(TaskId).LockedDirection.Should().Be(WmsDirection.Receipt);
        order.LinesOf(TaskId, WmsDirection.Receipt).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.InProgress);
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
        serial.State.Should().Be(SerialState.InStock);
        _wb.Stock.Movements.Should().BeEmpty();
    }

    /// <summary>
    /// Nachprüfung W5: Eigene Sperre in der anderen Richtung → Hinweis statt stiller Verlegung: Die Zeilen der Einlagerung
    /// bleiben auf 21, ihre Scanliste wird nicht verworfen.
    /// </summary>
    [Fact]
    public async Task Eigene_Sperre_in_der_anderen_Richtung_wird_nicht_verlegt()
    {
        var booker = _wb.Lb.User.Id!.Value.Value;
        var order = Order((_item, 1m, WmsLineTypes.Issue), (_item, 1m, WmsLineTypes.Receipt));
        order.Lock(TaskId, booker, WmsDirection.Receipt, DateTimeOffset.UnixEpoch, isAdministrator: false);
        _wb.Serial("SN-1", _item, SerialState.InStock, _bin);
        _wb.Put(_bin, _item, 1m);

        var result = await BookAsync(RemoveForTask("SN-1"));

        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsDeskRuleNames.TaskLockedOtherDirection);
        order.GetTask(TaskId).LockedByUserId.Should().Be(booker);
        order.GetTask(TaskId).LockedDirection.Should().Be(WmsDirection.Receipt);
        order.LinesOf(TaskId, WmsDirection.Receipt).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.InProgress);
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
        await _hook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);
        _wb.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Von_einem_anderen_Benutzer_gesperrte_Etappe_bucht_nichts()
    {
        var order = Order((_item, 1m, WmsLineTypes.Issue));
        order.Lock(TaskId, WmsOrderTestKit.OtherUserId, WmsDirection.Issue, DateTimeOffset.UnixEpoch, isAdministrator: false);
        var serial = _wb.Serial("SN-1", _item, SerialState.InStock, _bin);
        _wb.Put(_bin, _item, 1m);

        var result = await BookAsync(RemoveForTask("SN-1"));

        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().ContainSingle().Which.Message.Should().Be("Die Etappe 150-00123-M1 ist in Bearbeitung von Beispiel Bea.");
        serial.State.Should().Be(SerialState.InStock);
        order.GetTask(TaskId).LockedByUserId.Should().Be(WmsOrderTestKit.OtherUserId);
        _wb.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Abgelehnte_Buchung_auf_Etappe_verwirft_ohne_Haken_und_ohne_Nachmeldung()
    {
        var order = Order((_item, 1m, WmsLineTypes.Issue));
        var serial = _wb.Serial("SN-1", _item, SerialState.Issued);

        var result = await BookAsync(RemoveForTask("SN-1"));

        result.ShouldRefuse(WmsRuleNames.SerialState);
        serial.State.Should().Be(SerialState.Issued);
        order.LinesOf(TaskId, WmsDirection.Issue).Should().OnlyContain(line => line.DeliveredQuantity == 0m && line.ProcessingState != WmsProcessingState.Completed);
        _wb.Lb.Session.Discards.Should().BeGreaterThanOrEqualTo(1);
        await _hook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);
        await _kit.OrderGateway.DidNotReceiveWithAnyArgs().RaiseTaskStatusAsync(default, default, default);
    }

    private WmsOrder Order(params (Guid ItemId, decimal Quantity, int LineType)[] lines)
    {
        // Dasselbe Objekt für den Lagerauftrag (WA) und den Buchungsdienst (WB).
        var order = _wb.Order(lines);
        _kit.Orders.Orders.Add(order);
        return order;
    }

    private BookWmsDesk RemoveForTask(params string[] numbers) =>
        new(Guid.NewGuid(), Client, BookingMode.Remove, TaskId, false,
            [new WmsDeskLineInput(1, _item, numbers.Length, numbers, _bin.Id.Value, null, "Lieferung")]);

    private BookWmsDesk StoreForTask(params string[] numbers) =>
        new(Guid.NewGuid(), Client, BookingMode.Store, TaskId, false,
            [new WmsDeskLineInput(1, _item, numbers.Length, numbers, null, _bin.Id.Value, "Rücknahme")]);

    private Task<Result<WmsBookingResult>> BookAsync(BookWmsDesk request)
    {
        var engine = _wb.Engine();
        var deviceOrders = new WmsDeviceOrders(
            _kit.Reader,
            _kit.Orders,
            _kit.Directory,
            _kit.OrderGateway,
            _kit.UserSettings,
            engine,
            _kit.Tracking,
            _hook,
            _kit.Names,
            WmsSettings.Default,
            _kit.Clock,
            NullLogger<WmsDeviceOrders>.Instance);
        var locations = new WmsDeskLocations(_wb.Lb.Structure.Store, _wb.Lb.Structure.Names, _wb.Lb.User, _admin, _codes);
        var handler = new BookWmsDeskHandler(
            engine,
            deviceOrders,
            _kit.Directory,
            _hook,
            _clients,
            _wb.Items,
            locations,
            _wb.Orders,
            _wb.Bookings,
            _wb.Lb.Session,
            _wb.Lb.User,
            NullLogger<BookWmsDeskHandler>.Instance);
        return handler.Handle(request, CancellationToken.None);
    }
}
