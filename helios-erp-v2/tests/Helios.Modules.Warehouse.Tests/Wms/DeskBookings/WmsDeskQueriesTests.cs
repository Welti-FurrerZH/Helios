using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>Abfragen der Handbuchung: Lagerkunden, Kundenartikel, Fächer, Seriennummern, Vorprüfung, Etappen, Vorschlag.</summary>
public sealed class WmsDeskQueriesTests
{
    [Theory]
    [InlineData("226.11.04", true)]
    [InlineData("2261104", true)]
    [InlineData("226.11.05", false)]
    [InlineData(".", false)]
    public void Etappen_nach_der_Dossiernummer_mit_oder_ohne_Punkte_gesucht(string search, bool expected) =>
        WmsDeskQuerySupport.MatchesTask(new WmsDeskTaskDto(Guid.NewGuid(), 2261104003L, 30012345, 1, new DateOnly(2026, 12, 17), "Muster AG", 1, null), search)
            .Should().Be(expected);

    private static readonly Guid Client = DeskFixture.ClientId;
    private static readonly Guid Item = DeskFixture.SerialItem;

    private readonly DeskLocationsFixture _places = new();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();
    private readonly IWmsTaskDirectory _tasks = Substitute.For<IWmsTaskDirectory>();
    private readonly IStockRepository _stock = Substitute.For<IStockRepository>();
    private readonly List<StockBalance> _balances = [];
    private readonly List<WmsTaskLineView> _lines = [];
    private ICurrentUser _user;

    public WmsDeskQueriesTests()
    {
        _user = _places.User(DeskFixture.Viewer);
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);
        _clients.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => DeskFixture.Client(call.Arg<Guid>(), call.Arg<Guid>() == Client ? "Museum Muster" : "Galerie Beispiel"));
        _stock.ListOfItemsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<StockBalance>)_balances.Where(balance => call.Arg<IReadOnlyCollection<Guid>>().Contains(balance.ItemId)).ToList());
        Reader.GetItemAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<Guid>() == Item ? Row(Item, Client, "A-100", true) : null);
        Reader.GetReservedAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, decimal> { [Item] = 2m });
        Reader.CountSerialsInStockAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, int>());
        Reader.FindSerialsAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns([]);
        Reader.ListItemsAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<Guid?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new WmsDeskItemPage([], 0));
        _tasks.GetTaskAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => DeskTasks.View(call.Arg<Guid>(), DeskFixture.OrderId, Client, 15000123, 2));
        _tasks.ListLinesAsync(Arg.Any<Guid>(), Arg.Any<WmsDirection?>(), Arg.Any<CancellationToken>())
            .Returns(_ => (IReadOnlyList<WmsTaskLineView>)_lines.ToList());
    }

    private IWmsDeskReader Reader => _places.Reader;

    // ---- Rechte: jede Abfrage verlangt beide Rechte -----------------------------------------------

    public static TheoryData<string, string> Routes()
    {
        var data = new TheoryData<string, string>();
        foreach (var route in new[] { "clients", "groups", "items", "item", "sources", "targets", "serials", "check", "tasks", "propose" })
        {
            data.Add(route, WarehousePermissions.StockView);
            data.Add(route, WmsPermissions.DeskBookingsView);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Jede_Abfrage_ohne_eines_der_beiden_Rechte_ist_verboten(string route, string missing)
    {
        _user = _places.User(DeskFixture.Viewer.Where(permission => permission != missing).ToArray());

        var errors = await RunAsync(route);

        errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await Reader.DidNotReceiveWithAnyArgs().ListItemsAsync(default, default, default, default, default, default);
        await Reader.DidNotReceiveWithAnyArgs().ListClientsAsync(default, default);
        await Reader.DidNotReceiveWithAnyArgs().ListGroupsAsync(default, default, default);
    }

    [Theory]
    [InlineData("clients")]
    [InlineData("groups")]
    [InlineData("items")]
    [InlineData("item")]
    [InlineData("sources")]
    [InlineData("targets")]
    [InlineData("serials")]
    [InlineData("check")]
    [InlineData("tasks")]
    [InlineData("propose")]
    public async Task Jede_Abfrage_mit_beiden_Rechten_antwortet(string route)
    {
        (await RunAsync(route)).Should().BeEmpty();
    }

    // ---- Lagerkunden und Kundenartikel ----------------------------------------------------------------

    [Fact]
    public async Task Lagerkunden_nur_im_Sichtbereich_auch_ohne_Recht_der_Lagerkunden_Maske()
    {
        var visible = new HashSet<Guid> { Client };
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(visible);
        Reader.ListClientsAsync(visible, Arg.Any<CancellationToken>()).Returns([new WmsDeskClientDto(Client, 7, "MUS", "Museum Muster")]);

        var result = await new ListWmsDeskClientsHandler(_clients, Reader, _user).Handle(new ListWmsDeskClients(), CancellationToken.None);

        result.Value.Should().ContainSingle().Which.ClientId.Should().Be(Client);
        _user.HasPermission(WmsPermissions.ClientsView).Should().BeFalse();
    }

    [Fact]
    public async Task Gruppen_des_Lagerkunden_unter_den_Rechten_der_Handbuchung_in_der_Reihenfolge_des_Lesers()
    {
        var first = new WmsDeskGroupDto(Guid.NewGuid(), "20", "Vitrinen");
        var second = new WmsDeskGroupDto(Guid.NewGuid(), "10", "Bilder");
        Reader.ListGroupsAsync(Client, WmsDeskLimits.MaxGroups, Arg.Any<CancellationToken>()).Returns([first, second]);

        var result = await new ListWmsDeskGroupsHandler(_clients, Reader, _user).Handle(new ListWmsDeskGroups(Client), CancellationToken.None);

        result.Value.Should().Equal(first, second);
        _user.HasPermission(WmsPermissions.ItemGroupsView).Should().BeFalse();
        _user.HasPermission(WmsPermissions.ItemsView).Should().BeFalse();
    }

    [Fact]
    public async Task Gruppen_eines_nicht_sichtbaren_Lagerkunden_gelten_als_nicht_gefunden()
    {
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { DeskFixture.OtherClientId });

        var result = await new ListWmsDeskGroupsHandler(_clients, Reader, _user).Handle(new ListWmsDeskGroups(Client), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        await Reader.DidNotReceiveWithAnyArgs().ListGroupsAsync(default, default, default);
    }

    [Fact]
    public void Gruppen_brauchen_den_Lagerkunden()
    {
        var validator = new ListWmsDeskGroupsValidator();

        validator.Validate(new ListWmsDeskGroups(Guid.Empty)).Errors.Should().ContainSingle()
            .Which.ErrorCode.Should().Be(WmsDeskRuleNames.ClientRequired);
        validator.Validate(new ListWmsDeskGroups(Client)).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Artikelliste_blaettert_ueber_den_Leser_mit_reservierter_Menge()
    {
        Reader.ListItemsAsync(Client, "vit", null, 50, 50, Arg.Any<CancellationToken>())
            .Returns(new WmsDeskItemPage([Row(Item, Client, "A-100", true, stock: 5m)], 51));

        var result = await new ListWmsDeskItemsHandler(_clients, Reader, _user)
            .Handle(new ListWmsDeskItems(Client, "vit", null, 2, 50), CancellationToken.None);

        result.Value.TotalCount.Should().Be(51);
        result.Value.Page.Should().Be(2);
        result.Value.Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new { ItemId = Item, Number = "A-100", Stock = 5m, Reserved = 2m });
    }

    [Fact]
    public async Task Artikelliste_eines_nicht_sichtbaren_Lagerkunden_gilt_als_nicht_gefunden()
    {
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());

        var result = await new ListWmsDeskItemsHandler(_clients, Reader, _user)
            .Handle(new ListWmsDeskItems(Client, null, null), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        await Reader.DidNotReceiveWithAnyArgs().ListItemsAsync(default, default, default, default, default, default);
    }

    [Fact]
    public async Task Ein_Artikel_des_Moduls_Artikel_ist_kein_Kundenartikel()
    {
        var result = await new GetWmsDeskItemHandler(_clients, Reader, _user).Handle(new GetWmsDeskItem(Guid.NewGuid()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeNull();
    }

    [Fact]
    public async Task Ein_Kundenartikel_eines_nicht_sichtbaren_Lagerkunden_bleibt_verborgen()
    {
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { DeskFixture.OtherClientId });

        var result = await new GetWmsDeskItemHandler(_clients, Reader, _user).Handle(new GetWmsDeskItem(Item), CancellationToken.None);

        result.Value.Should().BeNull();
    }

    // ---- Fächer --------------------------------------------------------------------------------------

    [Fact]
    public async Task Ziele_nur_Faecher_unter_WMS_Lagerhaeusern_im_Sichtbereich_nach_Platzcode()
    {
        var result = await Targets(new ListWmsDeskTargets(null));

        result.Select(target => target.LocationId).Should().Equal(_places.BinZh1, _places.BinZh2);
        result.Select(target => target.Code).Should().Equal("ZH-1-A-01", "ZH-1-A-02");
    }

    [Fact]
    public async Task Ziele_ohne_Bereich_sehen_alle_WMS_Lagerhaeuser_aber_nie_Container_oder_andere_Lagerhaeuser()
    {
        _user = _places.User(DeskFixture.Viewer);
        _places.Names.UserDepartments.Clear();

        var result = await Targets(new ListWmsDeskTargets(null));

        result.Select(target => target.Code).Should().Equal("BS-1-A-01", "ZH-1-A-01", "ZH-1-A-02");
        result.Select(target => target.LocationId).Should().NotContain([_places.Container, _places.BinLg]);
    }

    [Fact]
    public async Task Ziele_mit_Suche_und_hoechstens_Take()
    {
        (await Targets(new ListWmsDeskTargets("a-02"))).Select(target => target.LocationId).Should().Equal(_places.BinZh2);
        (await Targets(new ListWmsDeskTargets(null, 1))).Should().ContainSingle();
    }

    [Fact]
    public async Task Fach_ohne_vollstaendige_Kuerzel_traegt_den_Pfad_als_Platzcode()
    {
        _places.Abbreviations.Remove(_places.RackZh);

        var result = await Targets(new ListWmsDeskTargets(null));

        result.Should().OnlyContain(target => target.Code == target.Path);
    }

    [Fact]
    public async Task Quellen_nur_Faecher_mit_Bestand_im_Sichtbereich_unter_WMS_Lagerhaeusern()
    {
        Balance(_places.BinZh2, 3m);
        Balance(_places.BinZh1, 1m).Remove(1m);
        Balance(_places.BinBs, 1m);
        Balance(_places.BinLg, 2m);
        Reader.CountSerialsInStockAsync(Item, Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, int> { [_places.BinZh2] = 3 });

        var result = await Sources(new ListWmsDeskSources(Item));

        result.Should().ContainSingle().Which.Should().BeEquivalentTo(new { LocationId = _places.BinZh2, Code = "ZH-1-A-02", Quantity = 3m, SerialCount = 3 });
    }

    [Fact]
    public async Task Quellen_eines_Kundenartikels_in_250_Faechern_200_nach_Platzcode_mit_Suche_die_uebrigen()
    {
        for (var number = 3; number <= 251; number++)
        {
            Balance(_places.AddBin(number.ToString("000", System.Globalization.CultureInfo.InvariantCulture)), 1m);
        }

        Balance(_places.BinZh1, 1m);

        var first = await Sources(new ListWmsDeskSources(Item));
        var rest = await Sources(new ListWmsDeskSources(Item, "ZH-1-A-2", 200));

        first.Should().HaveCount(WmsDeskLimits.MaxTake);
        first.Select(source => source.Code).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        first[0].Code.Should().Be("ZH-1-A-003");
        first.Select(source => source.Code).Should().Contain("ZH-1-A-01");
        first[^1].Code.Should().Be("ZH-1-A-201");
        rest.Select(source => source.Code).Should().Contain("ZH-1-A-251").And.Contain("ZH-1-A-202");
    }

    [Fact]
    public async Task Quellen_eines_unbekannten_Kundenartikels_gelten_als_nicht_gefunden()
    {
        var result = await new ListWmsDeskSourcesHandler(_clients, Reader, _places.Locations(_user), _stock, _user)
            .Handle(new ListWmsDeskSources(Guid.NewGuid()), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Seriennummern -----------------------------------------------------------------------------

    [Fact]
    public async Task Seriennummern_im_Fach_aus_dem_Leser_mit_Zustandstext()
    {
        var serial = new WmsDeskSerialRow(Guid.NewGuid(), "SN-1", Item, "A-100", Client, SerialState.InStockReturned, _places.BinZh1);
        Reader.ListSerialsInStockAsync(Item, _places.BinZh1, WmsDeskLimits.MaxSerials, Arg.Any<CancellationToken>()).Returns([serial]);

        var result = await new ListWmsDeskSerialsHandler(_clients, Reader, _places.Locations(_user), _user)
            .Handle(new ListWmsDeskSerials(Item, _places.BinZh1), CancellationToken.None);

        result.Value.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            serial.SerialId,
            Number = "SN-1",
            State = SerialState.InStockReturned,
        });
        result.Value[0].StateText.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Seriennummern_eines_Fachs_ausserhalb_des_Sichtbereichs_werden_abgelehnt()
    {
        var result = await new ListWmsDeskSerialsHandler(_clients, Reader, _places.Locations(_user), _user)
            .Handle(new ListWmsDeskSerials(Item, _places.BinBs), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(WarehouseRuleNames.LocationNotVisible);
        await Reader.DidNotReceiveWithAnyArgs().ListSerialsInStockAsync(default, default, default, default);
    }

    // ---- Vorprüfung ----------------------------------------------------------------------------------

    [Fact]
    public async Task Vorpruefung_beim_Auslagern_liefert_die_Regelnamen_der_Buchung()
    {
        Reader.FindSerialsAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new WmsDeskSerialRow(Guid.NewGuid(), "OK-1", Item, "A-100", Client, SerialState.InStock, _places.BinZh1),
            new WmsDeskSerialRow(Guid.NewGuid(), "ANDERS-1", Guid.NewGuid(), "B-7", Client, SerialState.InStock, _places.BinZh1),
            new WmsDeskSerialRow(Guid.NewGuid(), "FREMD-1", Item, "A-100", DeskFixture.OtherClientId, SerialState.InStock, _places.BinZh1),
            new WmsDeskSerialRow(Guid.NewGuid(), "AUS-1", Item, "A-100", Client, SerialState.Issued, null),
            new WmsDeskSerialRow(Guid.NewGuid(), "WEG-1", Item, "A-100", Client, SerialState.InStock, _places.BinZh2),
        ]);

        var result = await Check(BookingMode.Remove, _places.BinZh1, false, "OK-1", "ANDERS-1", "FREMD-1", "AUS-1", "WEG-1", "NEU-1", "OK-1", "SN 1");

        result.Select(check => (check.Number, check.Rule, check.IsWarning)).Should().Equal(
            ("OK-1", null, false),
            ("ANDERS-1", WmsRuleNames.SerialWrongItem, false),
            ("FREMD-1", WmsRuleNames.SerialWrongClient, false),
            ("AUS-1", WmsRuleNames.SerialState, false),
            ("WEG-1", WmsRuleNames.SerialNotAtSource, false),
            ("NEU-1", WmsRuleNames.SerialUnknown, false),
            ("OK-1", WmsDeskRuleNames.SerialDuplicate, false),
            ("SN 1", WmsRuleNames.SerialNumberSpace, false));
        result[4].Message.Should().Be("Seriennummer WEG-1 liegt nicht in ZH-1-A-01, sondern in ZH-1-A-02.");
        result[0].LocationCode.Should().Be("ZH-1-A-01");
    }

    [Fact]
    public async Task Vorpruefung_beim_Einlagern_mit_Schalter_meldet_neue_Nummern_als_Warnung_und_entsorgte_als_Warnung()
    {
        Reader.FindSerialsAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(
            [new WmsDeskSerialRow(Guid.NewGuid(), "ALT-1", Item, "A-100", Client, SerialState.Disposed, null)]);

        var result = await Check(BookingMode.Store, null, true, "ALT-1", "NEU-1");

        result.Select(check => (check.Rule, check.IsWarning)).Should().Equal(
            (WmsRuleNames.SerialWasDisposed, true),
            (WmsDeskRuleNames.SerialRegistered, true));
    }

    [Fact]
    public async Task Vorpruefung_ohne_Schalter_meldet_unbekannte_Nummern_als_Fehler()
    {
        var result = await Check(BookingMode.Store, null, false, "NEU-1");

        result.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Rule = WmsRuleNames.SerialUnknown, IsKnown = false, IsWarning = false });
    }

    [Fact]
    public async Task Vorpruefung_fuer_Mengenartikel_ist_eine_Regelverletzung()
    {
        Reader.GetItemAsync(Item, Arg.Any<CancellationToken>()).Returns(Row(Item, Client, "K-200", false));

        var result = await new CheckWmsDeskSerialsHandler(_clients, Reader, _places.Locations(_user), _user)
            .Handle(new CheckWmsDeskSerials(Client, Item, BookingMode.Store, null, false, false, ["X"]), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
    }

    [Fact]
    public async Task Vorpruefung_liest_alle_Nummern_mit_einer_Abfrage()
    {
        var numbers = Enumerable.Range(1, WmsDeskLimits.MaxSerials).Select(number => $"SN-{number}").ToArray();

        var result = await Check(BookingMode.Store, null, true, numbers);

        result.Should().HaveCount(WmsDeskLimits.MaxSerials);
        await Reader.Received(1).FindSerialsAsync(Arg.Is<IReadOnlyCollection<string>>(set => set.Count == WmsDeskLimits.MaxSerials), Arg.Any<CancellationToken>());
    }

    // ---- Etappen und Vorschlag -------------------------------------------------------------------------

    [Fact]
    public async Task Etappenliste_nur_mit_offenen_Zeilen_nach_Auftragsnummer_absteigend_mit_fremder_Sperre()
    {
        var older = Guid.NewGuid();
        var newer = Guid.NewGuid();
        var mine = Guid.NewGuid();
        var customer = Guid.NewGuid();
        var me = _user.Id!.Value.Value;
        _places.Names.AddCustomer(customer, "Kunst AG");
        Reader.ListOpenTasksAsync(Client, WmsDirection.Issue, WmsDeskLimits.MaxOpenTasks, Arg.Any<CancellationToken>())
            .Returns([new WmsDeskTaskRow(older, 2), new WmsDeskTaskRow(newer, 1), new WmsDeskTaskRow(mine, 4)]);
        _tasks.GetTasksAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
        [
            DeskTasks.View(older, Guid.NewGuid(), Client, 100, 1, customerId: customer),
            DeskTasks.View(newer, Guid.NewGuid(), Client, 300, 2, lockedBy: Guid.NewGuid(), lockedByName: "Beispiel Bea"),
            DeskTasks.View(mine, Guid.NewGuid(), Client, 200, 1, lockedBy: me, lockedByName: "Ich"),
        ]);

        var result = await Tasks(new ListWmsDeskTasks(Client, WmsDirection.Issue, null));

        result.TotalCount.Should().Be(3);
        result.Items.Select(task => (task.OrderNumber, task.OpenLineCount, task.LockedByName, task.CustomerName))
            .Should().Equal((300, 1, "Beispiel Bea", string.Empty), (200, 4, null, string.Empty), (100, 2, null, "Kunst AG"));
    }

    [Fact]
    public async Task Etappenliste_sucht_in_Auftrag_und_Auftraggeber_und_blaettert()
    {
        var tasks = Enumerable.Range(1, 5).Select(number => (Id: Guid.NewGuid(), Number: 1000 + number)).ToList();
        Reader.ListOpenTasksAsync(default, default, default, default)
            .ReturnsForAnyArgs(tasks.Select(task => new WmsDeskTaskRow(task.Id, 1)).ToList());
        _tasks.GetTasksAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(tasks.Select(task => DeskTasks.View(task.Id, Guid.NewGuid(), Client, task.Number, 1)).ToList());

        var page = await Tasks(new ListWmsDeskTasks(Client, WmsDirection.Receipt, null, 2, 2));
        var found = await Tasks(new ListWmsDeskTasks(Client, WmsDirection.Receipt, "1003-M1"));

        page.Items.Select(task => task.OrderNumber).Should().Equal(1003, 1002);
        page.TotalCount.Should().Be(5);
        found.Items.Should().ContainSingle().Which.OrderNumber.Should().Be(1003);
    }

    [Fact]
    public async Task Etappenliste_ohne_offene_Etappen_ist_leer_ohne_Abfrage_des_Verzeichnisses()
    {
        Reader.ListOpenTasksAsync(default, default, default, default).ReturnsForAnyArgs([]);

        var result = await Tasks(new ListWmsDeskTasks(Client, WmsDirection.Issue, null));

        result.Items.Should().BeEmpty();
        await _tasks.DidNotReceiveWithAnyArgs().GetTasksAsync(default!, default);
    }

    [Fact]
    public async Task Vorschlag_ist_die_offene_Menge_mit_Quelle_nur_bei_genau_einem_Fach()
    {
        var single = Guid.NewGuid();
        var twice = Guid.NewGuid();
        _lines.Add(DeskTasks.Line(DeskFixture.TaskId, single, 5m, WmsDirection.Issue, delivered: 2m, itemNumber: "S-1", hasSerialNumbers: false));
        _lines.Add(DeskTasks.Line(DeskFixture.TaskId, twice, 1m, WmsDirection.Issue));
        _lines.Add(DeskTasks.Line(DeskFixture.TaskId, Item, 1m, WmsDirection.Issue, delivered: 1m, state: WmsProcessingState.Completed));
        Balance(_places.BinZh1, 3m, single);
        Balance(_places.BinLg, 3m, single);
        Balance(_places.BinZh1, 1m, twice);
        Balance(_places.BinZh2, 1m, twice);

        var result = await Propose(new ProposeWmsDeskLines(DeskFixture.TaskId, WmsDirection.Issue));

        result.Value.Select(line => (line.ItemId, line.OpenQuantity, line.SourceLocationId, line.SourceCode)).Should().Equal(
            (single, 3m, (Guid?)_places.BinZh1, "ZH-1-A-01"),
            (twice, 1m, (Guid?)null, (string?)null));
    }

    [Fact]
    public async Task Vorschlag_beim_Einlagern_ohne_Quelle()
    {
        _lines.Add(DeskTasks.Line(DeskFixture.TaskId, Item, 2m, WmsDirection.Receipt));
        Balance(_places.BinZh1, 3m);

        var result = await Propose(new ProposeWmsDeskLines(DeskFixture.TaskId, WmsDirection.Receipt));

        result.Value.Should().ContainSingle().Which.SourceLocationId.Should().BeNull();
        await _stock.DidNotReceiveWithAnyArgs().ListOfItemsAsync(default!, default);
    }

    [Fact]
    public async Task Vorschlag_einer_Etappe_mit_201_offenen_Zeilen_ist_zu_gross_mit_200_nicht()
    {
        for (var index = 0; index < WmsDeskLimits.MaxTaskLines; index++)
        {
            _lines.Add(DeskTasks.Line(DeskFixture.TaskId, Guid.NewGuid(), 1m, WmsDirection.Receipt));
        }

        var fits = await Propose(new ProposeWmsDeskLines(DeskFixture.TaskId, WmsDirection.Receipt));
        _lines.Add(DeskTasks.Line(DeskFixture.TaskId, Guid.NewGuid(), 1m, WmsDirection.Receipt));
        var tooLarge = await Propose(new ProposeWmsDeskLines(DeskFixture.TaskId, WmsDirection.Receipt));

        fits.Value.Should().HaveCount(WmsDeskLimits.MaxTaskLines);
        tooLarge.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(WmsDeskRuleNames.TaskTooLarge);
    }

    [Fact]
    public async Task Vorschlag_einer_Etappe_eines_nicht_sichtbaren_Lagerkunden_gilt_als_nicht_gefunden()
    {
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());

        var result = await Propose(new ProposeWmsDeskLines(DeskFixture.TaskId, WmsDirection.Issue));

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Hilfen ----------------------------------------------------------------------------------------

    private static WmsDeskItemRow Row(Guid itemId, Guid clientId, string number, bool hasSerials, decimal stock = 0m) =>
        new(itemId, clientId, number, "Vitrine", null, string.Empty, hasSerials, false, true, stock);

    private StockBalance Balance(Guid locationId, decimal quantity, Guid? itemId = null)
    {
        var balance = StockBalance.Open(StockBalanceId.New(), new StorageLocationId(locationId), itemId ?? Item, quantity, DateTimeOffset.UnixEpoch);
        _balances.Add(balance);
        return balance;
    }

    private async Task<IReadOnlyList<WmsDeskTargetDto>> Targets(ListWmsDeskTargets request) =>
        (await new ListWmsDeskTargetsHandler(_places.Locations(_user), _user).Handle(request, CancellationToken.None)).Value;

    private async Task<IReadOnlyList<WmsDeskSourceDto>> Sources(ListWmsDeskSources request) =>
        (await new ListWmsDeskSourcesHandler(_clients, Reader, _places.Locations(_user), _stock, _user).Handle(request, CancellationToken.None)).Value;

    private async Task<IReadOnlyList<WmsDeskSerialCheckDto>> Check(BookingMode mode, Guid? source, bool registerNew, params string[] numbers) =>
        (await new CheckWmsDeskSerialsHandler(_clients, Reader, _places.Locations(_user), _user)
            .Handle(new CheckWmsDeskSerials(Client, Item, mode, source, false, registerNew, numbers), CancellationToken.None)).Value;

    private async Task<PagedResult<WmsDeskTaskDto>> Tasks(ListWmsDeskTasks request) =>
        (await new ListWmsDeskTasksHandler(_clients, Reader, _tasks, _places.Names, _user).Handle(request, CancellationToken.None)).Value;

    private Task<Result<IReadOnlyList<WmsDeskLineProposalDto>>> Propose(ProposeWmsDeskLines request) =>
        new ProposeWmsDeskLinesHandler(_clients, _tasks, _places.Locations(_user), _stock, _user).Handle(request, CancellationToken.None);

    private async Task<IReadOnlyList<IError>> RunAsync(string route)
    {
        var locations = _places.Locations(_user);
        return route switch
        {
            "clients" => (await new ListWmsDeskClientsHandler(_clients, Reader, _user).Handle(new ListWmsDeskClients(), CancellationToken.None)).Errors,
            "groups" => (await new ListWmsDeskGroupsHandler(_clients, Reader, _user).Handle(new ListWmsDeskGroups(Client), CancellationToken.None)).Errors,
            "items" => (await new ListWmsDeskItemsHandler(_clients, Reader, _user).Handle(new ListWmsDeskItems(Client, null, null), CancellationToken.None)).Errors,
            "item" => (await new GetWmsDeskItemHandler(_clients, Reader, _user).Handle(new GetWmsDeskItem(Item), CancellationToken.None)).Errors,
            "sources" => (await new ListWmsDeskSourcesHandler(_clients, Reader, locations, _stock, _user).Handle(new ListWmsDeskSources(Item), CancellationToken.None)).Errors,
            "targets" => (await new ListWmsDeskTargetsHandler(locations, _user).Handle(new ListWmsDeskTargets(null), CancellationToken.None)).Errors,
            "serials" => (await new ListWmsDeskSerialsHandler(_clients, Reader, locations, _user).Handle(new ListWmsDeskSerials(Item, _places.BinZh1), CancellationToken.None)).Errors,
            "check" => (await new CheckWmsDeskSerialsHandler(_clients, Reader, locations, _user)
                .Handle(new CheckWmsDeskSerials(Client, Item, BookingMode.Store, null, false, true, ["SN-1"]), CancellationToken.None)).Errors,
            "tasks" => (await new ListWmsDeskTasksHandler(_clients, Reader, _tasks, _places.Names, _user)
                .Handle(new ListWmsDeskTasks(Client, WmsDirection.Issue, null), CancellationToken.None)).Errors,
            "propose" => (await Propose(new ProposeWmsDeskLines(DeskFixture.TaskId, WmsDirection.Issue))).Errors,
            _ => throw new ArgumentOutOfRangeException(nameof(route), route, null),
        };
    }
}
