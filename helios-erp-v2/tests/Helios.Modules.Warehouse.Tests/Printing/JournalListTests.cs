using FluentAssertions;
using FluentResults;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Tests.Printing;

/// <summary>«Lagerjournal» (Paket LD): Bereich, Summen, Auftrag, Text, Artikelgruppe, Grenzen.</summary>
public sealed class JournalListTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 31);

    private readonly PrintingFixture _fixture = new();

    private static WarehouseListFilter Period(Guid? department = null) => new(From: From, To: To, DepartmentId: department);

    [Fact]
    public async Task Summen_je_Artikel_sind_richtig_beschriftet_und_der_Saldo_ist_Ein_minus_Aus()
    {
        // Original: decQtyOut = Summe der Einlagerungen, Saldo = Aus − Ein (vertauscht).
        var (_, _, _, bin) = _fixture.Chain("Halle 1", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, bin, 10m, From.AddDays(1));
        _fixture.Outbound(item, bin, 3m, From.AddDays(2));

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        result.IsSuccess.Should().BeTrue();
        var rows = _fixture.Renderer.Rows();
        rows[0].Style.Should().Be(PrintRowStyle.GroupHeader);
        rows[0].Cells[0].Should().Be("1001 Karton");
        rows[1].Cells[2].Should().Be("Einlagerung");
        rows[2].Cells[2].Should().Be("Auslagerung");
        rows[3].Style.Should().Be(PrintRowStyle.Subtotal);
        rows[3].Cells.Should().StartWith(["Total", string.Empty, "Saldo", "7", "Einlagerung 10", "Auslagerung 3"]);
        JournalList.Totals(_fixture.Journal.Movements).Should().Be((10m, 3m, 7m));
    }

    [Fact]
    public async Task Der_Bereich_filtert_die_Bewegungen()
    {
        // Original: Der Bereich leerte nur den Lagernamen anderer Bereiche; die Zeilen blieben.
        var (_, _, _, binA) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        var (_, _, _, binB) = _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, binA, 5m, From.AddDays(1), "in Zürich");
        _fixture.Inbound(item, binB, 7m, From.AddDays(1), "in Basel");
        _fixture.Transfer(item, binB, binA, 1m, From.AddDays(2), "Basel nach Zürich");

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentA));

        result.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("in Zürich", "Basel nach Zürich");
        _fixture.Renderer.Head().Should().Contain("Bereich: Zürich");
    }

    [Fact]
    public async Task Ohne_Administratorrecht_gilt_der_eigene_Bereich_und_ein_fremder_wird_abgelehnt()
    {
        var (_, _, _, binA) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        var (_, _, _, binB) = _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, binA, 5m, From.AddDays(1), "in Zürich");
        _fixture.Inbound(item, binB, 7m, From.AddDays(1), "in Basel");
        var viewer = _fixture.Viewer(PrintingFixture.DepartmentA);

        var own = await _fixture.Build(viewer, WarehouseListKind.Journal, Period());
        own.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("in Zürich");

        var other = await _fixture.Build(viewer, WarehouseListKind.Journal, Period(PrintingFixture.DepartmentB));
        other.ShouldFailWithListRule(WarehouseListRules.DepartmentNotAllowed);
    }

    [Fact]
    public async Task Ein_Bereich_mit_mehr_als_500_Orten_wird_in_Teilen_gelesen_ohne_Doppel()
    {
        var (_, _, rack, first) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var bins = Enumerable.Range(0, 600).Select(index => _fixture.Tree.Add(StorageLocationKind.Bin, rack, $"F{index:000}")).ToList();
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, first, 2m, From.AddDays(1), "erste");
        _fixture.Transfer(item, first, bins[^1], 1m, From.AddDays(2), "quer über die Teile");

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentA));

        result.IsSuccess.Should().BeTrue();
        _fixture.Journal.Searches.Should().OnlyContain(filter => filter.LocationIds != null && filter.LocationIds.Count <= 500);
        _fixture.Journal.Searches.Should().HaveCountGreaterThan(1);
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("erste", "quer über die Teile");
    }

    [Fact]
    public async Task Auftrag_und_Schein_die_es_nicht_gibt_ergeben_einen_Fehler_statt_aller_Bewegungen()
    {
        // Original: Eine unbekannte Auftrags-Nr. druckte alles, eine unbekannte Schein-Nr. alle Etappen.
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        _fixture.Inbound(_fixture.Item("1001", "Karton"), bin, 1m, From.AddDays(1));
        _fixture.Orders.AddTask(30000001, 1);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { OrderNumber = 30000001, TaskNumber = 2 });

        result.ShouldFailWithListRule(WarehouseListRules.TaskNotFound);
        _fixture.Renderer.Last.Should().BeNull();
    }

    [Fact]
    public async Task Auftrag_und_Schein_filtern_die_Etappe_und_die_Spalte_zeigt_die_Nummer()
    {
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        var task = _fixture.Orders.AddTask(30000001, 2);
        var otherTask = _fixture.Orders.AddTask(30000001, 3);
        var position = _fixture.Orders.Position(task, item.Id);
        _fixture.Outbound(item, bin, 1m, From.AddDays(1), "zur Etappe", orderId: task.OrderId, taskId: task.TaskId, positionId: position.PositionId);
        _fixture.Inbound(item, bin, 5m, From.AddDays(1), "andere Etappe", orderId: otherTask.OrderId, taskId: otherTask.TaskId);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { OrderNumber = 30000001, TaskNumber = 2 });

        result.IsSuccess.Should().BeTrue();
        var row = _fixture.Renderer.NormalRows().Should().ContainSingle().Subject;
        row.Cells[6].Should().Be("300-00001-M2");
        row.Cells[8].Should().Be("zur Etappe");
        _fixture.Renderer.Head().Should().Contain("Auftrag: 300-00001-M2");
    }

    [Fact]
    public async Task Ohne_Auftrag_im_Host_meldet_der_Filter_den_fehlenden_Port()
    {
        _fixture.Orders.IsAvailable = false;

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { OrderNumber = 30000001, TaskNumber = 1 });

        result.ShouldFailWithListRule($"integration.{UnavailableWarehouseOrderGateway.PortName}.unavailable");

        var orderOnly = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { OrderNumber = 30000001 });
        orderOnly.ShouldFailWithListRule($"integration.{UnavailableWarehouseOrderGateway.PortName}.unavailable");
    }

    [Fact]
    public async Task Die_Auftrags_Nr_allein_zeigt_alle_Arbeitsschritte_des_Auftrags()
    {
        // Original: OD.intOrderTaskID = ISNULL(NULL, OD.intOrderTaskID) – ohne Schein-Nr. alle Etappen.
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        var first = _fixture.Orders.AddTask(30000001, 1);
        var second = _fixture.Orders.AddTask(30000001, 2);
        var other = _fixture.Orders.AddTask(30000002, 1);
        first.OrderId.Should().Be(second.OrderId).And.NotBe(other.OrderId);
        var position = _fixture.Orders.Position(second, item.Id);
        _fixture.Outbound(item, bin, 1m, From.AddDays(1), "Etappe 1 ohne Position", orderId: first.OrderId, taskId: first.TaskId);
        _fixture.Outbound(item, bin, 2m, From.AddDays(2), "Etappe 2", orderId: second.OrderId, taskId: second.TaskId, positionId: position.PositionId);
        _fixture.Inbound(item, bin, 5m, From.AddDays(1), "anderer Auftrag", orderId: other.OrderId, taskId: other.TaskId);
        _fixture.Inbound(item, bin, 9m, From.AddDays(1), "ohne Auftrag");

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { OrderNumber = 30000001 });

        result.IsSuccess.Should().BeTrue();
        var rows = _fixture.Renderer.NormalRows();
        rows.Select(row => row.Cells[8]).Should().Equal("Etappe 1 ohne Position", "Etappe 2");
        rows[0].Cells[6].Should().Be("300-00001", "ohne Position kennt die Liste nur den Auftrag");
        rows[1].Cells[6].Should().Be("300-00001-M2");
        _fixture.Renderer.Head().Should().Contain("Auftrag: 300-00001");
        var search = _fixture.Journal.Searches.Should().ContainSingle().Subject;
        search.OrderId.Should().Be(first.OrderId);
        search.TaskId.Should().BeNull();
    }

    [Fact]
    public async Task Eine_Auftrags_Nr_die_es_nicht_gibt_ergibt_einen_Fehler_statt_aller_Bewegungen()
    {
        // Original: Eine unbekannte Auftrags-Nr. (intOrderID = NULL) druckte alle Bewegungen.
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        _fixture.Inbound(_fixture.Item("1001", "Karton"), bin, 1m, From.AddDays(1));
        _fixture.Orders.AddTask(30000001, 1);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { OrderNumber = 30000009 });

        result.ShouldFailWithListRule(JournalList.OrderNotFound);
        result.Errors.Single().Message.Should().Be("Auftrag 300-00009 gibt es nicht. Bitte die Auftrags-Nr. prüfen.");
        _fixture.Renderer.Last.Should().BeNull();
        _fixture.Journal.Searches.Should().BeEmpty();
    }

    [Fact]
    public async Task Der_Text_steht_immer_auch_bei_einer_Einlagerung()
    {
        // Original: Einlagerung + leere Seriennummer liess den Text verschwinden.
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        _fixture.Inbound(_fixture.Item("1001", "Karton"), bin, 1m, From.AddDays(1), "Lieferung Muster AG");

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        result.IsSuccess.Should().BeTrue();
        var row = _fixture.Renderer.NormalRows().Should().ContainSingle().Subject;
        row.Cells[8].Should().Be("Lieferung Muster AG");
        row.Cells[5].Should().Be("Halle/EG/R1/F1");
    }

    [Fact]
    public async Task Mit_Artikel_gilt_die_Artikelgruppe_nicht_wie_im_Original()
    {
        // Original: Mit Artikel setzt die Prozedur die Artikelgruppe auf NULL (SET @intType = NULL).
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var group = Guid.NewGuid();
        var inGroup = _fixture.Item("1001", "Karton", groupId: group);
        var otherGroup = _fixture.Item("1002", "Decke", groupId: Guid.NewGuid());
        _fixture.Inbound(inGroup, bin, 1m, From.AddDays(1), "in der Gruppe");
        _fixture.Inbound(otherGroup, bin, 1m, From.AddDays(1), "andere Gruppe");

        var byGroup = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { ItemGroupId = group });
        byGroup.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("in der Gruppe");
        _fixture.Renderer.Head().Should().Contain("nur die gewählte Artikelgruppe");

        var both = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { ItemGroupId = group, ItemId = otherGroup.Id });
        both.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("andere Gruppe");
        _fixture.Renderer.Head().Should().NotContain("Artikelgruppe");
    }

    [Fact]
    public async Task Mit_Bereich_erscheint_eine_Bewegung_ohne_Ort_ueber_den_Pfad_im_Lagerhaus_des_Bereichs()
    {
        // Übernahme: Bewegungen an nicht übernommenen Fächern haben keinen Ort, nur den Pfad (253'486 Zeilen).
        // Der Leser sucht über die Orte des Bereichs und über die Namen seiner Lagerhäuser im Pfad.
        var (_, _, _, bin) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, bin, 2m, From.AddDays(1), "mit Ort");
        var imported = _fixture.Journal.RecordImported(StockMovementKind.Inbound, item.Id, 3m, string.Empty, "Halle Zürich/EG/R9", From.AddDays(2), "ohne Ort");
        _fixture.Journal.RecordImported(StockMovementKind.Outbound, item.Id, 1m, "Halle Zürich", string.Empty, From.AddDays(3), "nur das Lagerhaus");
        _fixture.Journal.RecordImported(StockMovementKind.Inbound, item.Id, 4m, string.Empty, "Halle Basel/EG/R1", From.AddDays(2), "anderer Bereich");
        _fixture.Journal.RecordImported(StockMovementKind.Inbound, item.Id, 5m, string.Empty, string.Empty, From.AddDays(2), "ohne Pfad");

        var withDepartment = await _fixture.Build(_fixture.Viewer(PrintingFixture.DepartmentA), WarehouseListKind.Journal, Period());

        withDepartment.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("mit Ort", "ohne Ort", "nur das Lagerhaus");
        _fixture.Renderer.NormalRows()[1].Cells[5].Should().Be("Halle Zürich/EG/R9");
        _fixture.Renderer.Head().Should().Contain("Bereich: Zürich").And.NotContain("nicht enthalten");
        _fixture.Journal.Searches.Should().ContainSingle()
            .Which.WarehouseNames.Should().Equal("Halle Zürich");

        var all = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());
        all.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8])
            .Should().BeEquivalentTo("mit Ort", "ohne Ort", "nur das Lagerhaus", "anderer Bereich", "ohne Pfad");
        _fixture.Renderer.Head().Should().Contain("Bereich: alle Bereiche");
        _fixture.Journal.Searches[^1].WarehouseNames.Should().BeNull("ohne Bereich sucht der Leser ohne Ort und ohne Namen");

        var zurich = new DepartmentLocations(_fixture.Tree.Build(), PrintingFixture.DepartmentA);
        zurich.Touches(imported).Should().BeTrue();
        new DepartmentLocations(_fixture.Tree.Build(), PrintingFixture.DepartmentB).Touches(imported).Should().BeFalse();
    }

    [Fact]
    public async Task Der_Pfad_eines_Lagerhauses_mit_gleichem_Namensanfang_gehoert_nicht_zum_Bereich()
    {
        // «Lager 1» (Bereich A) und «Lager 10» (Bereich B): Der Pfad «Lager 10/…» beginnt mit «Lager 1»,
        // gehört aber nicht dazu; verglichen wird der Name oder «Name/».
        _fixture.Chain("Lager 1", PrintingFixture.DepartmentA);
        _fixture.Chain("Lager 10", PrintingFixture.DepartmentB);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Journal.RecordImported(StockMovementKind.Inbound, item.Id, 1m, string.Empty, "Lager 1/EG/R1", From.AddDays(1), "in Lager 1");
        _fixture.Journal.RecordImported(StockMovementKind.Inbound, item.Id, 2m, string.Empty, "Lager 10/EG/R1", From.AddDays(1), "in Lager 10");
        _fixture.Journal.RecordImported(StockMovementKind.Transfer, item.Id, 3m, "Lager 10/EG/R1", "Lager 1/EG/R2", From.AddDays(2), "von 10 nach 1");
        _fixture.Journal.RecordImported(StockMovementKind.Outbound, item.Id, 4m, "Lager 10", string.Empty, From.AddDays(3), "nur Lager 10");

        var a = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentA));
        a.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("in Lager 1", "von 10 nach 1");
        // Schon der Leser liefert die fremden Pfade nicht (nicht erst der Filter danach).
        var search = _fixture.Journal.Searches.Should().ContainSingle().Subject;
        (await _fixture.Journal.SearchAsync(search, 0, 100)).Items.Select(movement => movement.Text)
            .Should().Equal("in Lager 1", "von 10 nach 1");

        var b = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentB));
        b.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("in Lager 10", "von 10 nach 1", "nur Lager 10");
    }

    [Fact]
    public async Task Ohne_Orte_sucht_der_Loader_einmal_mit_den_Namen_und_ohne_beides_gar_nicht()
    {
        var item = _fixture.Item("1001", "Karton");
        _fixture.Journal.RecordImported(StockMovementKind.Inbound, item.Id, 1m, string.Empty, "Lager 1/EG", From.AddDays(1), "in Lager 1");
        _fixture.Journal.RecordImported(StockMovementKind.Inbound, item.Id, 1m, string.Empty, "Lager 2/EG", From.AddDays(1), "in Lager 2");
        var filter = new StockMovementFilter(From, To, null, null, null, null, null, null);

        var byName = await WarehouseJournalLoader.LoadAsync(_fixture.Journal, filter, [], ["Lager 1"], 100, 100, CancellationToken.None);

        byName.Value.Select(movement => movement.Text).Should().Equal("in Lager 1");
        var search = _fixture.Journal.Searches.Should().ContainSingle().Subject;
        search.LocationIds.Should().BeEmpty();
        search.WarehouseNames.Should().Equal("Lager 1");

        _fixture.Journal.Searches.Clear();
        var nothing = await WarehouseJournalLoader.LoadAsync(_fixture.Journal, filter, [], [], 100, 100, CancellationToken.None);
        nothing.Value.Should().BeEmpty();
        _fixture.Journal.Searches.Should().BeEmpty("ein Bereich ohne Orte und ohne Lagerhaus hat keine Bewegung");
    }

    [Fact]
    public void Die_Namen_gehen_mit_der_ersten_Suche_und_ueber_50_in_eigenen_Suchen()
    {
        var filter = new StockMovementFilter(From, To, null, null, null, null, null, null);
        var locations = Enumerable.Range(0, 501).Select(_ => StorageLocationId.New()).ToList();
        var names = Enumerable.Range(1, 120).Select(index => $"Lager {index}").ToList();

        var searches = WarehouseJournalLoader.Searches(filter, locations, names);

        searches.Select(search => search.LocationIds!.Count).Should().Equal(500, 1, 0);
        searches.Select(search => search.WarehouseNames?.Count ?? 0).Should().Equal(50, 50, 20);
        WarehouseJournalLoader.Searches(filter, locations, null).Select(search => search.WarehouseNames).Should().OnlyContain(part => part == null);
    }

    [Fact]
    public async Task Eine_Bewegung_an_einem_ausgecheckten_Container_gehoert_ueber_den_Pfad_zum_Bereich()
    {
        // Der Container lag bei der Buchung in Zürich und steht heute ausserhalb des Lagers.
        var (_, floorA, _, _) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var container = _fixture.Tree.Add(StorageLocationKind.Container, floorA, "Container", "C-12");
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, container, 4m, From.AddDays(1), "in den Container");
        _fixture.Tree.Move(container, null);

        var zurich = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentA));
        zurich.IsSuccess.Should().BeTrue();
        var row = _fixture.Renderer.NormalRows().Should().ContainSingle().Subject;
        row.Cells[5].Should().Be("Halle Zürich/EG/C-12");

        var basel = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentB));
        basel.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Should().BeEmpty();
    }

    [Fact]
    public async Task Mit_Artikelgruppe_nennt_die_Meldung_die_gelesenen_Bewegungen_und_die_Grenze_der_Liste()
    {
        _fixture.Settings = WarehouseSettings.Default with { MaxListRows = 2 };
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton", groupId: Guid.NewGuid());
        for (var index = 0; index < (2 * WarehouseListRules.GroupScanFactor) + 1; index++)
        {
            _fixture.Inbound(item, bin, 1m, From.AddDays(1));
        }

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { ItemGroupId = Guid.NewGuid() });

        result.ShouldFailWithListRule(WarehouseRuleNames.ListTooManyRows);
        result.Errors.Single().Message.Should().Be("Im Zeitraum liegen mehr als 8 Bewegungen; die Liste hat höchstens 2 Zeilen. Bitte Zeitraum oder Filter einschränken.");
    }

    [Fact]
    public async Task Mehr_Zeilen_als_erlaubt_ergeben_die_Regel()
    {
        _fixture.Settings = WarehouseSettings.Default with { MaxListRows = 3 };
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, bin, 1m, From.AddDays(1));
        _fixture.Inbound(item, bin, 1m, From.AddDays(2));

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        // Zwei Bewegungen + Gruppenkopf + Summe = 4 Zeilen > 3.
        result.ShouldFailWithListRule(WarehouseRuleNames.ListTooManyRows);
    }

    [Fact]
    public async Task Auftragsnummern_kommen_ueber_die_Positionen_in_Teilen_zu_200()
    {
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        var task = _fixture.Orders.AddTask(30000001, 1);
        for (var index = 0; index < 250; index++)
        {
            var position = _fixture.Orders.Position(task, item.Id);
            _fixture.Inbound(item, bin, 1m, From.AddDays(1), orderId: task.OrderId, taskId: task.TaskId, positionId: position.PositionId);
        }

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        result.IsSuccess.Should().BeTrue();
        _fixture.Orders.MaxPositionsPerCall.Should().Be(200);
        _fixture.Renderer.NormalRows().Should().OnlyContain(row => row.Cells[6] == "300-00001-M1");
    }

    [Fact]
    public async Task Ohne_Leserecht_wird_nichts_gedruckt()
    {
        var result = await _fixture.Build(_fixture.User(PrintingFixture.DepartmentA), WarehouseListKind.Journal, Period());

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ein_nicht_darstellbares_Dokument_wird_zur_Regel()
    {
        _fixture.Renderer.Throws = "Zu viele Zeilen.";

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        result.ShouldFailWithListRule(WarehouseListRules.NotPrintable);
    }

    [Fact]
    public async Task Das_Drucklayout_des_Bereichs_gilt_und_die_Liste_bleibt_quer()
    {
        _fixture.Layouts.Layout = new WarehousePrintLayout(null, "Firma", "company", PrintPageSetup.A4Portrait, new PrintLetterhead { HeaderRichText = "Welti" });

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentB));

        result.IsSuccess.Should().BeTrue();
        _fixture.Layouts.Requests.Should().Equal(PrintingFixture.DepartmentB);
        var document = _fixture.Renderer.Last!;
        document.Letterhead!.HeaderRichText.Should().Be("Welti");
        document.Page.WidthMm.Should().Be(297);
        document.Page.HeightMm.Should().Be(210);
        document.Page.MarginLeftMm.Should().Be(PrintPageSetup.A4Portrait.MarginLeftMm);
    }

    [Fact]
    public async Task Scheitert_das_Drucklayout_erscheint_die_Liste_ohne_Briefkopf()
    {
        _fixture.Layouts.Fails = true;

        var result = await _fixture.Build(_fixture.Administrator(PrintingFixture.DepartmentA), WarehouseListKind.Journal, Period());

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Lagerjournal-2026-12-01_2026-12-31.pdf");
        result.Value.ToString().Should().Be("WarehouseListPdf { Bytes = 4, Seiten = 2 }");
        _fixture.Layouts.Requests.Should().Equal(PrintingFixture.DepartmentA);
        _fixture.Renderer.Last!.Page.Should().Be(WarehouseListLayout.Landscape);
    }

    // ---- Prüfung --------------------------------------------------------------------------------

    [Fact]
    public void Die_Pruefung_verlangt_den_Zeitraum_von_hoechstens_MaxListRangeDays_Tagen()
    {
        var validator = new BuildWarehouseListValidator(WarehouseSettings.Default with { MaxListRangeDays = 31 });

        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, new WarehouseListFilter()))
            .ShouldHaveValidationErrorFor("Filter.From");
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, new WarehouseListFilter(From: From, To: From.AddDays(31))))
            .ShouldHaveValidationErrorFor("Filter.To").WithErrorMessage("Der Zeitraum darf höchstens 31 Tage umfassen.");
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, new WarehouseListFilter(From: From, To: From.AddDays(30))))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, new WarehouseListFilter(From: From, To: From.AddDays(-1))))
            .ShouldHaveValidationErrorFor("Filter.To").WithErrorMessage(BuildWarehouseListValidator.RangeOrderMessage);
    }

    [Fact]
    public void Die_Auftrags_Nr_gilt_allein_die_Schein_Nr_verlangt_die_Auftrags_Nr()
    {
        var validator = new BuildWarehouseListValidator();

        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, Period() with { OrderNumber = 30000001 }))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, Period() with { OrderNumber = 30000001, TaskNumber = 2 }))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, Period() with { TaskNumber = 2 }))
            .ShouldHaveValidationErrorFor("Filter.OrderNumber").WithErrorMessage(BuildWarehouseListValidator.OrderMissingMessage);
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, Period() with { OrderNumber = 0 }))
            .ShouldHaveValidationErrorFor("Filter.OrderNumber");
        validator.TestValidate(new BuildWarehouseList((WarehouseListKind)9, Period()))
            .ShouldHaveValidationErrorFor(query => query.Kind);
    }
}

/// <summary>Erwartungen an Ergebnisse der Drucklisten.</summary>
internal static class PrintingResults
{
    public static void ShouldFailWithListRule(this ResultBase result, string rule)
    {
        result.IsFailed.Should().BeTrue();
        result.Errors.OfType<BusinessRuleError>().Should().ContainSingle()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(rule);
    }
}
