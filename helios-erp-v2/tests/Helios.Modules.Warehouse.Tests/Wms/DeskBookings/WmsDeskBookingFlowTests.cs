using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Modules.Warehouse.Tests.Wms.Bookings;
using Helios.Modules.Warehouse.Tests.Wms.Serials;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>
/// Handbuchung mit dem echten Buchungsdienst (WB) und dem echten Buchungsweg von LB (<c>StockBookingService</c>) über
/// die Speicher-Doppel der Lagerbuchungen: Bestand, Zustand der Seriennummern, Bewegungen und «alles oder nichts».
/// </summary>
public sealed class WmsDeskBookingFlowTests
{
    private readonly WmsBookingFixture _fixture = new();
    private readonly IWmsLocationAdmin _admin = Substitute.For<IWmsLocationAdmin>();
    private readonly IWmsLocationCodes _codes = Substitute.For<IWmsLocationCodes>();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();
    private readonly List<Guid> _wmsWarehouses = [];
    private readonly StorageLocation _binA;
    private readonly StorageLocation _binB;

    public WmsDeskBookingFlowTests()
    {
        _fixture.Lb.User = StructureUsers.User(
            _fixture.Lb.Structure.Names,
            StructureFixture.DepartmentA,
            WarehousePermissions.StockView,
            WarehousePermissions.StockEdit,
            WmsPermissions.DeskBookingsEdit);
        _binA = WmsBin("Zürich");
        _binB = WmsBin("Winterthur");
        _admin.ListWmsWarehouseIdsAsync(Arg.Any<CancellationToken>()).Returns(_ => (IReadOnlyList<Guid>)_wmsWarehouses.ToList());
        _codes.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(call =>
            (IReadOnlyDictionary<Guid, WmsLocationCodeInfo>)call.Arg<IReadOnlyCollection<Guid>>().ToDictionary(
                id => id,
                id => new WmsLocationCodeInfo(id, StorageLocationKind.Bin, "F1", "F1", string.Empty, "Pfad", null, false, false)));
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);
        _clients.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => DeskFixture.Client(call.Arg<Guid>(), "Museum Muster"));
    }

    [Fact]
    public async Task Einlagern_von_drei_neuen_Seriennummern_mit_Schalter()
    {
        var item = _fixture.Item("Vitrine", serials: true);

        var result = await BookAsync(BookingMode.Store, true, Line(1, item, ["SN-1", "SN-2", "SN-3"], null, _binA, "Eingang Ausstellung"));

        result.ShouldApply().SerialCount.Should().Be(3);
        _fixture.QuantityAt(_binA, item).Should().Be(3m);
        var serials = _fixture.Serials.All.Where(serial => serial.ItemId == item).ToList();
        serials.Should().HaveCount(3).And.OnlyContain(serial => serial.State == SerialState.InStock && serial.LocationId == _binA.Id);
        var movement = _fixture.Stock.Movements.Should().ContainSingle().Subject;
        movement.Kind.Should().Be(StockMovementKind.Inbound);
        movement.Origin.Should().Be(StockMovementOrigin.Mask);
        movement.Text.Should().Be("Eingang Ausstellung");
        movement.Quantity.Should().Be(3m);
        _fixture.Lb.Session.Discards.Should().Be(0);

        // WR-47, WR-96: neu erfasst und eingelagert im selben Vorgang – Journal «erfasst», dann «Eingang».
        serials.Should().OnlyContain(serial => serial.JournalEntries.Select(entry => entry.Move).SequenceEqual(new[] { SerialMove.Captured, SerialMove.Inbound }));
    }

    [Fact]
    public async Task Einlagern_von_drei_erfassten_Seriennummern_schreibt_je_eine_Journalzeile_Eingang()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        var serials = new[] { "SN-1", "SN-2", "SN-3" }.Select(number => _fixture.Serial(number, item)).ToList();

        var result = await BookAsync(BookingMode.Store, false, Line(1, item, ["SN-1", "SN-2", "SN-3"], null, _binA, "Eingang Ausstellung"));

        var booked = result.ShouldApply();
        serials.SelectMany(serial => serial.JournalEntries).Should().HaveCount(3).And.OnlyContain(entry =>
            entry.Move == SerialMove.Inbound
            && entry.State == SerialState.InStock
            && entry.Quantity == 1m
            && entry.LocationId == _binA.Id
            && entry.BookingId == booked.BookingId
            && entry.Remarks == "Eingang Ausstellung"
            && entry.OrderLineId == null);
        _fixture.Bookings.All.Should().ContainSingle().Which.Origin.Should().Be(WmsBookingEngine.OriginMask);
    }

    [Fact]
    public async Task Mengenartikel_schreibt_die_Journalzeile_am_Artikelcode_mit_der_Menge()
    {
        var item = _fixture.Item("Kartons");
        var code = _fixture.ItemCode("K-CODE", item);

        (await BookAsync(BookingMode.Store, false, Line(1, item, [], null, _binA, "Eingang", 12m))).ShouldApply();

        code.JournalEntries.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Move = SerialMove.Inbound,
            Quantity = 12m,
            LocationId = (StorageLocationId?)_binA.Id,
        });
        _fixture.QuantityAt(_binA, item).Should().Be(12m);
    }

    [Fact]
    public async Task Seriennummer_eines_anderen_Lagerkunden_wird_abgelehnt()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        var foreign = _fixture.Serial("SN-1", item, SerialState.InStock, _binA, WmsBookingFixture.OtherClientId);
        _fixture.Put(_binA, item, 1m);

        var result = await BookAsync(BookingMode.Remove, false, Line(1, item, ["SN-1"], _binA, null, "x"));

        result.ShouldRefuse(WmsRuleNames.SerialWrongClient);
        foreign.State.Should().Be(SerialState.InStock);
        _fixture.QuantityAt(_binA, item).Should().Be(1m);
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Einlagern_aus_unterwegs_schliesst_die_offene_Umlagerung()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        var moving = _fixture.Serial("SN-1", item, SerialState.InTransit);
        var relocation = WmsRelocation.Start(
            WmsRelocationId.New(),
            Guid.NewGuid(),
            item,
            moving.Id,
            1m,
            _binB.Id,
            new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero),
            WmsBookingFixture.UserId);
        _fixture.Relocations.All.Add(relocation);

        var result = await BookAsync(BookingMode.Store, false, Line(1, item, ["SN-1"], null, _binA, "Eingang Umlagerung"));

        result.ShouldApply();
        moving.State.Should().Be(SerialState.InStock);
        moving.LocationId.Should().Be(_binA.Id);
        relocation.State.Should().Be(WmsRelocationState.Closed);
        relocation.InBookingId.Should().Be(result.Value.BookingId);
        _fixture.QuantityAt(_binA, item).Should().Be(1m);
    }

    [Fact]
    public async Task Unbekannte_Nummer_ohne_Schalter_wird_abgelehnt_und_nichts_geaendert()
    {
        var item = _fixture.Item("Vitrine", serials: true);

        var result = await BookAsync(BookingMode.Store, false, Line(1, item, ["SN-NEU"], null, _binA, "Eingang"));

        result.ShouldRefuse(WmsRuleNames.SerialUnknown);
        _fixture.Stock.Balances.Should().BeEmpty();
        _fixture.Serials.All.Should().BeEmpty();
        _fixture.Lb.Session.Discards.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Auslagern_von_zwei_Seriennummern_entsorgt_sie_und_senkt_den_Bestand()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        var first = _fixture.Serial("SN-1", item, SerialState.InStock, _binA);
        var second = _fixture.Serial("SN-2", item, SerialState.InStock, _binA);
        _fixture.Serial("SN-3", item, SerialState.InStock, _binA);
        _fixture.Put(_binA, item, 3m);

        var result = await BookAsync(BookingMode.Remove, false, Line(1, item, ["SN-1", "SN-2"], _binA, null, "Entsorgt"));

        result.ShouldApply();
        _fixture.QuantityAt(_binA, item).Should().Be(1m);
        first.State.Should().Be(SerialState.Disposed);
        first.LocationId.Should().BeNull();
        second.State.Should().Be(SerialState.Disposed);
        _fixture.Stock.Movements.Should().ContainSingle().Which.Kind.Should().Be(StockMovementKind.Outbound);
    }

    [Fact]
    public async Task Umlagern_von_zwei_Seriennummern_in_einer_Bewegung_mit_beiden_Faechern()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        var first = _fixture.Serial("SN-1", item, SerialState.InStock, _binA);
        var second = _fixture.Serial("SN-2", item, SerialState.InStockReturned, _binA);
        _fixture.Put(_binA, item, 2m);

        var result = await BookAsync(BookingMode.Move, false, Line(1, item, ["SN-1", "SN-2"], _binA, _binB, "Umzug"));

        result.ShouldApply();
        _fixture.QuantityAt(_binA, item).Should().Be(0m);
        _fixture.QuantityAt(_binB, item).Should().Be(2m);
        first.LocationId.Should().Be(_binB.Id);
        second.LocationId.Should().Be(_binB.Id);
        first.State.Should().Be(SerialState.InStock);
        _fixture.Relocations.All.Should().NotContain(relocation => relocation.State == WmsRelocationState.Open);
        var movement = _fixture.Stock.Movements.Should().ContainSingle().Subject;
        movement.Kind.Should().Be(StockMovementKind.Transfer);
        movement.FromLocationId.Should().Be(_binA.Id);
        movement.ToLocationId.Should().Be(_binB.Id);
    }

    [Fact]
    public async Task Seriennummer_in_anderem_Fach_wird_nicht_ausgelagert()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        var serial = _fixture.Serial("SN-1", item, SerialState.InStock, _binB);
        _fixture.Put(_binB, item, 1m);

        var result = await BookAsync(BookingMode.Remove, false, Line(1, item, ["SN-1"], _binA, null, "x"));

        result.ShouldRefuse(WmsRuleNames.SerialNotAtSource);
        serial.State.Should().Be(SerialState.InStock);
        _fixture.QuantityAt(_binB, item).Should().Be(1m);
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Seriennummer_eines_anderen_Artikels_oder_im_Zustand_ausgelagert_wird_abgelehnt()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        var other = _fixture.Item("Sockel", serials: true);
        _fixture.Serial("SN-1", other, SerialState.InStock, _binA);
        _fixture.Serial("SN-2", item, SerialState.Issued);
        _fixture.Put(_binA, other, 1m);

        (await BookAsync(BookingMode.Remove, false, Line(1, item, ["SN-1"], _binA, null, "x"))).ShouldRefuse(WmsRuleNames.SerialWrongItem);
        (await BookAsync(BookingMode.Remove, false, Line(1, item, ["SN-2"], _binA, null, "x"))).ShouldRefuse(WmsRuleNames.SerialState);
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Mengenartikel_bucht_die_Menge_ein_und_aus()
    {
        var item = _fixture.Item("Kartons");

        (await BookAsync(BookingMode.Store, false, Line(1, item, [], null, _binA, "Eingang", 12m))).ShouldApply();
        (await BookAsync(BookingMode.Remove, false, Line(1, item, [], _binA, null, "Ausgang", 5m))).ShouldApply();

        _fixture.QuantityAt(_binA, item).Should().Be(7m);
    }

    [Fact]
    public async Task Mehr_als_der_Bestand_wird_abgelehnt_und_nichts_geaendert()
    {
        var item = _fixture.Item("Kartons");
        _fixture.Put(_binA, item, 2m);

        var result = await BookAsync(BookingMode.Remove, false, Line(1, item, [], _binA, null, "Ausgang", 5m));

        result.IsSuccess.Should().BeTrue();
        result.Value.Applied.Should().BeFalse();
        _fixture.QuantityAt(_binA, item).Should().Be(2m);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Lb.Session.Discards.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Eine_fehlerhafte_von_fuenf_Zeilen_aendert_nichts()
    {
        // Fünf Kundenartikel (je Artikel und Fach nur eine Zeile); die Nummer der fünften Zeile liegt schon an Lager.
        var items = Enumerable.Range(1, 5).Select(number => _fixture.Item($"Vitrine {number}", serials: true)).ToList();
        for (var index = 0; index < 4; index++)
        {
            _fixture.Serial($"SN-{index + 1}", items[index]);
        }

        _fixture.Serial("SN-5", items[4], SerialState.InStock, _binB);
        _fixture.Put(_binB, items[4], 1m);

        var result = await BookAsync(
            BookingMode.Store,
            false,
            Line(1, items[0], ["SN-1"], null, _binA, "a"),
            Line(2, items[1], ["SN-2"], null, _binA, "b"),
            Line(3, items[2], ["SN-3"], null, _binA, "c"),
            Line(4, items[3], ["SN-4"], null, _binB, "d"),
            Line(5, items[4], ["SN-5"], null, _binA, "e"));

        result.ShouldRefuse(WmsRuleNames.SerialState).Where(issue => !issue.IsWarning).Should().OnlyContain(issue => issue.LineNumber == 5);
        items.Take(4).Should().OnlyContain(item => _fixture.QuantityAt(_binA, item) == 0m && _fixture.QuantityAt(_binB, item) == 0m);
        _fixture.QuantityAt(_binB, items[4]).Should().Be(1m);
        _fixture.Serials.All.Where(serial => serial.Number != "SN-5").Should().OnlyContain(serial => serial.State == SerialState.Captured);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Lb.Session.Discards.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Fach_ausserhalb_eines_WMS_Lagerhauses_oder_ein_Container_wird_vor_dem_Dienst_abgelehnt()
    {
        var item = _fixture.Item("Kartons");
        var plain = _fixture.Lb.Structure.Chain("Bern", StructureFixture.DepartmentA).Bin;
        var container = _fixture.Lb.Structure.Child(null, StorageLocationKind.Container, "C-1", "C-1");

        var result = await BookAsync(
            BookingMode.Store,
            false,
            Line(1, item, [], null, plain, "a", 1m),
            Line(2, item, [], null, container, "b", 1m));

        result.Value.Issues.Select(issue => (issue.LineNumber, issue.Rule))
            .Should().Equal((1, WmsDeskRuleNames.LocationNotWms), (2, WmsDeskRuleNames.LocationNotWms));
        _fixture.Stock.Balances.Should().BeEmpty();
    }

    [Fact]
    public async Task Fach_ausserhalb_des_Sichtbereichs_wird_abgelehnt()
    {
        var item = _fixture.Item("Kartons");
        var basel = _fixture.Lb.Structure.Chain("Basel", StructureFixture.DepartmentB);
        _wmsWarehouses.Add(basel.Warehouse.Id.Value);

        var result = await BookAsync(BookingMode.Store, false, Line(1, item, [], null, basel.Bin, "a", 1m));

        result.Value.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsDeskRuleNames.LocationOutOfScope);
        _fixture.Stock.Balances.Should().BeEmpty();
    }

    // ---- WR-23, WR-95: Bestand = Zahl der Seriennummern an Lager ------------------------------------

    [Fact]
    public async Task Nach_Einlagern_Umlagern_und_Auslagern_gibt_es_keine_Abweichung()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        var disposed = _fixture.Serial("ALT-1", item, SerialState.Disposed);

        (await BookAsync(BookingMode.Store, true, Line(1, item, ["SN-1", "SN-2", "SN-3"], null, _binA, "a"))).ShouldApply();
        (await DeviationsAsync()).Should().BeEmpty();
        (await BookAsync(BookingMode.Move, false, Line(1, item, ["SN-1", "SN-2"], _binA, _binB, "b"))).ShouldApply();
        (await DeviationsAsync()).Should().BeEmpty();
        (await BookAsync(BookingMode.Remove, false, Line(1, item, ["SN-2"], _binB, null, "c"))).ShouldApply();
        (await DeviationsAsync()).Should().BeEmpty();
        var again = (await BookAsync(BookingMode.Store, false, Line(1, item, ["ALT-1"], null, _binB, "d"))).ShouldApply();

        again.Issues.Should().ContainSingle(issue => issue.Rule == WmsRuleNames.SerialWasDisposed && issue.IsWarning);
        disposed.State.Should().Be(SerialState.InStock);
        (await DeviationsAsync()).Should().BeEmpty();
        _fixture.QuantityAt(_binA, item).Should().Be(1m);
        _fixture.QuantityAt(_binB, item).Should().Be(2m);
    }

    [Fact]
    public async Task Eine_vorher_bestehende_Abweichung_bleibt_in_gleicher_Hoehe()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        _fixture.Put(_binA, item, 5m);
        _fixture.Serial("SN-1", item, SerialState.InStock, _binA);
        _fixture.Serial("SN-2", item, SerialState.InStock, _binA);
        var before = (await DeviationsAsync()).Should().ContainSingle().Subject.Difference;

        (await BookAsync(BookingMode.Store, true, Line(1, item, ["SN-3"], null, _binA, "a"))).ShouldApply();
        (await BookAsync(BookingMode.Remove, false, Line(1, item, ["SN-1"], _binA, null, "b"))).ShouldApply();

        (await DeviationsAsync()).Should().ContainSingle().Which.Difference.Should().Be(before).And.Be(-3m);
    }

    /// <summary>
    /// WR-97, C-097: Nach der Handbuchung gleicht <c>AlignSerialStock</c> eine übernommene Abweichung an den Bestand an:
    /// die fehlenden Seriennummern entstehen neu im Fach, die Liste ist danach leer, der Bestand bleibt, und keine
    /// bestehende Seriennummer (Zustand, Fach, Journal) ist geändert.
    /// </summary>
    [Fact]
    public async Task AlignSerialStock_danach_leert_die_Liste_und_laesst_den_Bestand()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        _fixture.Put(_binA, item, 5m);
        _fixture.Serial("SN-1", item, SerialState.InStock, _binA);
        _fixture.Serial("SN-2", item, SerialState.InStock, _binA);
        (await BookAsync(BookingMode.Store, true, Line(1, item, ["SN-3"], null, _binA, "a"))).ShouldApply();
        (await BookAsync(BookingMode.Move, false, Line(1, item, ["SN-1"], _binA, _binB, "b"))).ShouldApply();
        (await DeviationsAsync()).Should().ContainSingle().Which.Difference.Should().Be(-3m);
        var serialsBefore = SerialSnapshot();
        var movementsBefore = _fixture.Stock.Movements.Count;
        _clients.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(call =>
            (IReadOnlyList<WmsClientInfo>)call.Arg<IReadOnlyCollection<Guid>>().Select(id => DeskFixture.Client(id, "Museum Muster")).ToList());
        var reader = new FakeSerialAlignReader(
            () => _fixture.Items.Items.Values.Select(entry => new SerialItemFact(entry.ItemId, entry.ClientId, entry.Number, entry.Name, entry.HasSerialNumbers)),
            () => _fixture.Stock.Balances.Select(balance => new StockFact(balance.ItemId, balance.LocationId.Value, balance.Quantity)),
            () => _fixture.Serials.All);
        var preview = await new PreviewSerialStockAlignmentHandler(new DeskDeviationReader(_fixture), _codes, reader, Administrator())
            .Handle(new PreviewSerialStockAlignment(null), CancellationToken.None);

        var aligned = await new AlignSerialStockHandler(reader, _codes, _fixture.Serials, new FakeWmsCounter(), _clients, _fixture.Bookings, new FakeAlignGuard(), Administrator(), _fixture.Lb.Clock)
            .Handle(new AlignSerialStock(null, Guid.NewGuid(), preview.Value.ToSelection()), CancellationToken.None);

        aligned.IsSuccess.Should().BeTrue();
        aligned.Value.Created.Should().HaveCount(3).And.OnlyContain(serial => serial.LocationId == _binA.Id.Value);
        (await DeviationsAsync()).Should().BeEmpty();
        SerialSnapshot().Where(entry => entry.Number.StartsWith("SN-", StringComparison.Ordinal)).Should().Equal(serialsBefore);
        _fixture.QuantityAt(_binA, item).Should().Be(5m);
        _fixture.QuantityAt(_binB, item).Should().Be(1m);
        _fixture.Stock.Movements.Should().HaveCount(movementsBefore, "die Angleichung bucht keinen Bestand");
    }

    /// <summary>
    /// VW-5: Eine Inventurkorrektur auf einen Kundenartikel mit Seriennummern verbucht nichts (vorgeschalteter Schritt);
    /// Bestand und Abweichungsliste sind danach dieselben.
    /// </summary>
    [Fact]
    public async Task Inventurkorrektur_auf_Kundenartikel_mit_Seriennummern_laesst_Bestand_und_Abweichungen_gleich()
    {
        var item = _fixture.Item("Vitrine", serials: true);
        _fixture.Put(_binA, item, 3m);
        _fixture.Serial("SN-1", item, SerialState.InStock, _binA);
        (await BookAsync(BookingMode.Store, true, Line(1, item, ["SN-2"], null, _binA, "a"))).ShouldApply();
        var before = await DeviationsAsync();
        before.Should().ContainSingle().Which.Difference.Should().Be(-2m);
        _fixture.QuantityAt(_binA, item).Should().Be(4m);
        var run = InventoryRun.Create(InventoryRunId.New(), 1, "Jahresinventur", new DateOnly(2026, 12, 15), null, null);
        run.AddCount(_binA.Id, item, 2m, string.Empty, null, InventoryCountOrigin.Hand, DateTimeOffset.UnixEpoch);
        run.Compress();
        var runs = Substitute.For<IInventoryRunRepository>();
        runs.GetAsync(run.Id, Arg.Any<CancellationToken>()).Returns(run);
        var inventoryUser = StructureUsers.User(null, null, WarehousePermissions.StockView, WarehousePermissions.InventoryEdit);
        var guard = new BookInventoryWmsItemGuard(_fixture.Items, runs, Substitute.For<IWarehouseNames>(), inventoryUser);

        // Liesse der Schritt die Korrektur durch, buchte der Buchungsweg den Bestand auf 2.
        var result = await guard.Handle(
            new BookInventoryCorrections(run.Id.Value, run.Version, [new InventoryCorrectionInput(_binA.Id.Value, item, 2m)]),
            () => _fixture.Lb.Service(Administrator()).BookAsync(
                new StockBookingRequest(Guid.NewGuid(), BookingMode.Remove, _fixture.Lb.ValueDate, false,
                    [new StockBookingLineInput(1, item, 1m, _binA.Id.Value, null, "Inventur", null, null, null)], null, true),
                StockMovementOrigin.Inventory,
                null,
                CancellationToken.None),
            CancellationToken.None);

        result.Value.MovementCount.Should().Be(0);
        result.Value.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsDeskRuleNames.InventoryWmsSerialItem);
        _fixture.QuantityAt(_binA, item).Should().Be(4m);
        _fixture.Stock.Movements.Should().HaveCount(1, "nur die Einlagerung von SN-2");
        (await DeviationsAsync()).Should().BeEquivalentTo(before);
    }

    /// <summary>Die Abweichungsliste über <see cref="ListSerialStockDeviationsHandler"/> (Administrator).</summary>
    private async Task<IReadOnlyList<SerialStockDeviationDto>> DeviationsAsync()
    {
        var result = await new ListSerialStockDeviationsHandler(new DeskDeviationReader(_fixture), _codes, Administrator())
            .Handle(new ListSerialStockDeviations(null), CancellationToken.None);
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        return result.Value;
    }

    private List<(string Number, SerialState State, StorageLocationId? At, int Journal)> SerialSnapshot() =>
        _fixture.Serials.All
            .OrderBy(serial => serial.Number, StringComparer.Ordinal)
            .Select(serial => (serial.Number, serial.State, serial.LocationId, serial.JournalEntries.Count))
            .ToList();

    private ICurrentUser Administrator() => _fixture.Lb.Structure.Administrator(StructureFixture.DepartmentA);

    private StorageLocation WmsBin(string warehouse)
    {
        var chain = _fixture.Lb.Structure.Chain(warehouse, StructureFixture.DepartmentA);
        _wmsWarehouses.Add(chain.Warehouse.Id.Value);
        return chain.Bin;
    }

    private static WmsDeskLineInput Line(
        int number,
        Guid itemId,
        IReadOnlyList<string> serials,
        StorageLocation? source,
        StorageLocation? target,
        string description,
        decimal? quantity = null) =>
        new(number, itemId, quantity ?? serials.Count, serials, source?.Id.Value, target?.Id.Value, description);

    /// <summary>Abweichungen aus dem Bestand von LB und den Seriennummern im Speicher (wie der Leser der Infrastruktur).</summary>
    private sealed class DeskDeviationReader(WmsBookingFixture fixture) : IWmsSerialDeviationReader
    {
        public Task<IReadOnlyList<SerialStockDeviationRow>> ListAsync(Guid? clientId, int maxRows, CancellationToken cancellationToken)
        {
            var items = fixture.Items.Items.Values
                .Where(item => clientId is null || item.ClientId == clientId)
                .Select(item => new SerialItemFact(item.ItemId, item.ClientId, item.Number, item.Name, item.HasSerialNumbers))
                .ToList();
            var stock = fixture.Stock.Balances
                .Select(balance => new StockFact(balance.ItemId, balance.LocationId.Value, balance.Quantity));
            var serials = fixture.Serials.All
                .Where(serial => serial.Origin == DataOrigin.Wms
                    && serial.Kind == SerialKind.Serial
                    && serial.LocationId is not null
                    && serial.State is SerialState.InStock or SerialState.InStockReturned)
                .GroupBy(serial => (serial.ItemId, serial.LocationId!.Value.Value))
                .Select(group => new SerialCountFact(group.Key.ItemId, group.Key.Value, group.Count()));
            return Task.FromResult<IReadOnlyList<SerialStockDeviationRow>>(
                SerialStockDeviationRules.Compute(items, stock, serials).Take(maxRows + 1).ToList());
        }
    }

    private Task<Result<WmsBookingResult>> BookAsync(BookingMode mode, bool registerNew, params WmsDeskLineInput[] lines)
    {
        var locations = new WmsDeskLocations(
            _fixture.Lb.Structure.Store,
            _fixture.Lb.Structure.Names,
            _fixture.Lb.User,
            _admin,
            _codes);
        var handler = new BookWmsDeskHandler(
            _fixture.Engine(),
            Substitute.For<IWmsDeviceOrders>(),
            Substitute.For<IWmsTaskDirectory>(),
            Substitute.For<IWmsTaskReleaseHook>(),
            _clients,
            _fixture.Items,
            locations,
            Substitute.For<IWmsOrderRepository>(),
            _fixture.Bookings,
            _fixture.Lb.Session,
            _fixture.Lb.User,
            NullLogger<BookWmsDeskHandler>.Instance);
        return handler.Handle(new BookWmsDesk(Guid.NewGuid(), WmsBookingFixture.ClientId, mode, null, registerNew, lines), CancellationToken.None);
    }
}
