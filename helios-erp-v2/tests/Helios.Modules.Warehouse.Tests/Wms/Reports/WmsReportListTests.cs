#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.History;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Reports;
using Helios.Modules.Warehouse.Infrastructure.Wms.Reports.Lists;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Wms.Reports.ReportTestData;

namespace Helios.Modules.Warehouse.Tests.Wms.Reports;

/// <summary>Je Liste ein Test mit kleinen, erfundenen Daten (Entwurf 8.9 OL; Beispiel zu WR-M82 bis WR-M85).</summary>
public sealed class WmsReportListTests
{
    private static readonly DateOnly Day = new(2026, 11, 30);
    private readonly FakeReportStore _store = new();
    private readonly IWmsStockHistoryReader _history = Substitute.For<IWmsStockHistoryReader>();

    public WmsReportListTests()
    {
        _store.Clients.Add(new WmsReportClientRow(ClientK, 4711, "Museum Muster", null));
        _store.Clients.Add(new WmsReportClientRow(ClientL, 4712, "Archiv Beispiel", null));
    }

    // ---- Beispiel 4.9: Lagerkunde K am Abend des 30.11. ------------------------------------------------------------

    [Fact]
    public async Task L02_Detail_zeigt_Zustaende_1_und_2_ohne_Mengenartikel_und_Zubehoer()
    {
        Example();
        var report = new L02PalletsDetailReport(_store, LocationPaths((1, "H1/00/R01/01-00"), (2, "H1/00/R01/02-00"), (3, "H1/00/R01/03-00")), Settings());

        var data = await Run(report, Client());

        Cells(data).Should().Equal(
            "W|Artikel W|H1/00/R01/03-00|2",
            "X|Artikel X|H1/00/R01/01-00|5",
            "X|Artikel X|H1/00/R01/02-00|4",
            "Y|Artikel Y|H1/00/R01/01-00|1");
        data.Totals.Should().Equal(new object?[] { null, null, null, 12 });
        data.Notes.Should().Equal(WmsReportCatalog.PalletsDetailNote);
    }

    [Fact]
    public async Task L03_Total_ruft_den_Vertrag_von_Teil_1_und_zeigt_4()
    {
        _history.CountSerialPalletsNowAsync(ClientK, Arg.Any<CancellationToken>()).Returns(new WmsSerialPalletCount(4, 9m, 2));

        var data = await Run(new L03PalletsTotalReport(_history, Settings()), Client());

        Cells(data).Should().Equal("4");
        data.Columns.Single().Header.Should().Be("Paletten (Seriennummern)");
        await _history.Received(1).CountSerialPalletsNowAsync(ClientK, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task L04_zeigt_den_Lauf_des_Stichtags_2_4_9()
    {
        _history.ListTotalsAsync(ClientK, Day, Day, Arg.Any<CancellationToken>()).Returns([new WmsStockHistoryTotal(ClientK, Day, 4m, 9m, 2)]);

        var data = await Run(new L04PalletsByLocationReport(_history, Settings()), AtDate(Day));

        Cells(data).Should().Equal("2|4|9");
        await _history.Received(1).ListTotalsAsync(ClientK, Day, Day, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task L04_ohne_Lauf_leer_mit_Hinweis_und_ohne_Lagerorte_leere_Zelle()
    {
        _history.ListTotalsAsync(ClientK, Day, Day, Arg.Any<CancellationToken>()).Returns([]);
        var report = new L04PalletsByLocationReport(_history, Settings());

        var none = await Run(report, AtDate(Day));
        _history.ListTotalsAsync(ClientK, Day, Day, Arg.Any<CancellationToken>()).Returns([new WmsStockHistoryTotal(ClientK, Day, 3m, 7m, null)]);
        var legacy = await Run(report, AtDate(Day));

        none.Rows.Should().BeEmpty();
        none.Notes.Should().Equal("Für den 30.11.2026 gibt es keinen Lauf der Bestandshistorie.");
        legacy.Rows.Single()[0].Should().BeNull("ein übernommener Lauf ohne «Anzahl Lagerorte»");
    }

    [Fact]
    public async Task L05_ruft_den_Vertrag_von_Teil_1_und_zeigt_5_mit_Hinweis()
    {
        _history.CountJournalPalletsAsync(ClientK, Day, Arg.Any<CancellationToken>()).Returns(5);

        var data = await Run(new L05PalletsAtDateReport(_history, Settings()), AtDate(Day));

        Cells(data).Should().Equal("5");
        data.Notes.Should().Equal(WmsReportCatalog.JournalPalletsNote);
        await _history.Received(1).CountJournalPalletsAsync(ClientK, Day, Arg.Any<CancellationToken>());
    }

    // ---- L06 bis L09 und L11: Bewegungen je Artikel -----------------------------------------------------------------

    [Fact]
    public async Task L06_Bestand_am_Ende_des_Stichtags_aus_Journal_und_Bewegungen_ohne_Zubehoer()
    {
        Flows();

        var data = await Run(new L06ItemCountReport(_store, Clock(), Settings()), AtDate(Day));

        Cells(data).Should().Equal("X|Artikel X|1|1", "Z|Artikel Z|238|0");
        data.Totals.Should().Equal(new object?[] { null, null, 239m, 1m });
    }

    [Fact]
    public async Task L06_Stichtag_vor_den_Bewegungen_des_Tages_danach()
    {
        Flows();

        var data = await Run(new L06ItemCountReport(_store, Clock(), Settings()), AtDate(Day.AddDays(-1)));

        Cells(data).Should().Equal("X|Artikel X|2|2", "Z|Artikel Z|250|0");
    }

    [Fact]
    public async Task L07_bis_L09_Ein_Aus_und_Entsorgung_im_Zeitraum()
    {
        Flows();
        var period = Period(Day, Day);

        var issued = await Run(new L07ItemsIssuedReport(_store, Clock(), Settings()), period);
        var received = await Run(new L08ItemsReceivedReport(_store, Clock(), Settings()), period);
        var disposed = await Run(new L09ItemsDisposedReport(_store, Clock(), Settings()), period);

        Cells(issued).Should().Equal("X|Artikel X|1|1", "Z|Artikel Z|12|0");
        issued.Totals.Should().Equal(new object?[] { null, null, 13m, 1m }, "«davon Seriennummern» ist die Zahl des Originals (F-WM-2)");
        Cells(received).Should().BeEmpty("die Umlagerung in zwei Schritten zählt nicht als Einlagerung");
        Cells(disposed).Should().Equal("Z|Artikel Z|2|0");
        disposed.Columns.Select(column => column.Key).Should().Equal("itemNumber", "itemName", "quantity", "serialCount");
    }

    [Fact]
    public async Task Korrekturen_zaehlen_im_Bestand_aber_nicht_als_Ein_Aus_oder_Entsorgung()
    {
        // Angleichung Art 9 (Nachzug WN, C-097 Q-WK-8): X +2 «Eingang» Zustand 1, −1 «Ausgang» Zustand 4; Inventur des
        // Mengenartikels Z: +3 und −1 (Herkunft 3).
        _store.Items[ClientK] = [ItemRow(10, "X"), ItemRow(12, "Z", serials: false)];
        _store.Journal.Add((ClientK, Id(10), SerialMove.Inbound, SerialState.InStock, null, At(Day.AddDays(-5), 9)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Inbound, SerialState.InStock, WmsBookingKind.AlignStock, At(Day, 9)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Inbound, SerialState.InStock, WmsBookingKind.AlignStock, At(Day, 9)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Outbound, SerialState.Disposed, WmsBookingKind.AlignStock, At(Day, 10)));
        _store.Movements.Add((Id(12), StockMovementKind.Inbound, null, 0, 10m, Day.AddDays(-5), false));
        _store.Movements.Add((Id(12), StockMovementKind.Inbound, null, 0, 3m, Day, true));
        _store.Movements.Add((Id(12), StockMovementKind.Outbound, null, 0, 1m, Day, true));
        var period = Period(Day, Day);

        var stock = await Run(new L06ItemCountReport(_store, Clock(), Settings()), AtDate(Day));
        var issued = await Run(new L07ItemsIssuedReport(_store, Clock(), Settings()), period);
        var received = await Run(new L08ItemsReceivedReport(_store, Clock(), Settings()), period);
        var disposed = await Run(new L09ItemsDisposedReport(_store, Clock(), Settings()), period);
        var turnover = await Run(new L11TurnoverReport(_store, Clock(), Settings()), Period(Day.AddDays(1), Day.AddDays(1)));

        Cells(stock).Should().Equal("X|Artikel X|2|2", "Z|Artikel Z|12|0");
        issued.Rows.Should().BeEmpty();
        received.Rows.Should().BeEmpty();
        disposed.Rows.Should().BeEmpty();
        Cells(turnover).Should().Equal("X|Artikel X|2|2|0|0|0", "Z|Artikel Z|12|0|0|0|0");
    }

    [Fact]
    public async Task Stueck_in_offener_Umlagerung_bleibt_im_Bestand()
    {
        // Helios bucht die Umlagerung in zwei Schritten; nach dem «Ausgang» (Zustand 7) fehlt der «Eingang» noch. Das
        // Original zählt die Umlagerung (Bewegung 3) im Bestand nicht.
        _store.Items[ClientK] = [ItemRow(10, "X")];
        _store.Journal.Add((ClientK, Id(10), SerialMove.Inbound, SerialState.InStock, null, At(Day.AddDays(-5), 9)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Outbound, SerialState.InTransit, WmsBookingKind.RelocateOut, At(Day, 8)));

        var data = await Run(new L06ItemCountReport(_store, Clock(), Settings()), AtDate(Day));

        Cells(data).Should().Equal("X|Artikel X|1|1");
    }

    [Fact]
    public async Task L11_Bestand_am_Vortag_Auslagerungen_und_Umschlag()
    {
        Flows();

        var data = await Run(new L11TurnoverReport(_store, Clock(), Settings()), Period(Day, Day));

        Cells(data).Should().Equal("X|Artikel X|2|2|1|1|50", "Z|Artikel Z|250|0|10|0|4");
        data.Totals.Should().Equal(new object?[] { null, null, 252m, 2m, 11m, 1m, 4.37m });
        data.Columns.Select(column => column.Key).Should().Equal("itemNumber", "itemName", "stock", "serialStock", "issued", "serialIssued", "turnover");
    }

    [Fact]
    public async Task L11_ohne_Bestand_zeigt_Strich()
    {
        _store.Items[ClientK] = [ItemRow(10, "N")];
        _store.Serials.Add((ClientK, Serial(100, 10, SerialState.Issued, null), SerialKind.Serial));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Outbound, SerialState.Issued, WmsBookingKind.IssueForOrder, At(Day, 10)));

        var data = await Run(new L11TurnoverReport(_store, Clock(), Settings()), Period(Day, Day));

        data.Rows.Single()[6].Should().Be("–");
    }

    // ---- L10, L12 bis L16 -----------------------------------------------------------------------------------------

    [Fact]
    public async Task L10_offene_Umlagerungen_mit_allen_Journalzeilen()
    {
        _store.Items[ClientK] = [ItemRow(10, "X")];
        _store.Serials.Add((ClientK, Serial(100, 10, SerialState.InStock, 1), SerialKind.Serial));
        _store.Serials.Add((ClientK, Serial(101, 10, SerialState.InStock, 1), SerialKind.Serial));
        _store.Serials.Add((ClientK, Serial(102, 10, SerialState.InTransit, null), SerialKind.Serial));
        _store.Relocations.Add((ClientK, new WmsReportRelocationCount(Id(100), 1)));
        _store.Relocations.Add((ClientK, new WmsReportRelocationCount(Id(101), 2)));
        _store.JournalRows.Add(new WmsReportJournalRow(Id(100), SerialMove.Inbound, SerialState.InStock, Id(1), null, string.Empty, "Muster", At(Day, 8)));
        _store.JournalRows.Add(new WmsReportJournalRow(Id(100), SerialMove.Relocation, SerialState.InStock, Id(1), Id(500), "Scanner", "Muster", At(Day, 9)));
        _store.JournalRows.Add(new WmsReportJournalRow(Id(101), SerialMove.Relocation, SerialState.InStock, Id(1), null, string.Empty, "Muster", At(Day, 9)));
        _store.JournalRows.Add(new WmsReportJournalRow(Id(102), SerialMove.Outbound, SerialState.InTransit, Id(1), null, string.Empty, "Beispiel", At(Day, 11)));
        _store.LineTasks[Id(500)] = Id(600);
        var report = new L10OpenRelocationsReport(_store, Tasks(TaskView(600, 123456, 1, Day)), LocationPaths((1, "H1/00/R01/01-00")), Settings());

        var data = await Run(report, Client());

        data.Rows.Select(row => Join(row, 0, 3, 5, 6)).Should().Equal(
            "SN100||Eingang|eingelagert",
            "SN100|1-23456-M1|Umlagerung|eingelagert",
            "SN102||Ausgang|Umlagerung");
        data.Rows[0][4].Should().Be("H1/00/R01/01-00");
        data.Rows[0][9].Should().BeOfType<DateTimeOffset>();
    }

    [Fact]
    public async Task L12_Auslagerungen_der_Seriennummern_mit_Etappe_im_Zeitraum_und_Auftrag()
    {
        _store.Items[ClientK] = [ItemRow(10, "X")];
        _store.LineTasks[Id(500)] = Id(600);
        _store.LineTasks[Id(501)] = Id(610);
        _store.LineTasks[Id(502)] = Id(620);
        _store.Issued.Add((ClientK, new WmsReportIssuedRow(Id(100), "SN100", Id(10), Id(500), "A-1", At(Day, 9))));
        _store.Issued.Add((ClientK, new WmsReportIssuedRow(Id(101), "SN101", Id(10), Id(501), string.Empty, At(Day, 9))));
        _store.Issued.Add((ClientK, new WmsReportIssuedRow(Id(102), "SN102", Id(10), Id(502), string.Empty, At(Day, 9))));
        var tasks = Tasks(TaskView(600, 15000123, 1, Day, dossier: 20263031234L), TaskView(610, 15000124, 1, Day), TaskView(620, 15000123, 2, Day.AddDays(5)));
        var report = new L12SerialsIssuedReport(_store, tasks, Settings());

        var all = await Run(report, Period(Day, Day));
        var one = await Run(report, Period(Day, Day) with { OrderNumber = 15000124 });

        all.Rows.Select(row => Join(row, 0, 1, 3, 6, 7)).Should().Equal("202.63.03.1234|150-00123|2026-11-30|SN100|A-1", "555|150-00124|2026-11-30|SN101|");
        all.Columns.Take(2).Should().OnlyContain(column => column.Kind == WmsReportValueKind.Text, "Dossier- und Auftragsnummer in der Schreibweise von Helios");
        one.Rows.Should().ContainSingle().Which[6].Should().Be("SN101");
    }

    [Fact]
    public async Task L12_bricht_ab_wenn_das_Verzeichnis_die_Grenze_der_Etappen_erreicht()
    {
        // Das Verzeichnis liest höchstens 2'000 Etappen je Zeitraum; der Rest fehlte sonst ohne Hinweis.
        var many = Enumerable.Range(0, WmsOrderLimits.MaxTasksPerPeriod).Select(index => TaskView(10_000 + index, 15000000 + index, 1, Day)).ToArray();
        var report = new L12SerialsIssuedReport(_store, Tasks(many), Settings());

        var result = await report.RunAsync(Period(Day, Day), 0, 100, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        WmsReportRulesTests.RuleOf(result.Errors.Single()).Should().Be(WmsReportRuleNames.TooManyRows);
        result.Errors.Single().Message.Should().Contain("Etappen");
    }

    [Fact]
    public async Task L13_Anzeige_und_Auftragsnummer_filtern_in_jeder_Anzeige()
    {
        _store.Items[ClientK] = [ItemRow(10, "X"), ItemRow(11, "D", deleted: true)];
        _store.Status.Add((ClientK, new WmsReportSerialStatusRow(Id(100), "SN100", Id(10), SerialState.Issued, Id(500), "A-1")));
        _store.Status.Add((ClientK, new WmsReportSerialStatusRow(Id(101), "SN101", Id(10), SerialState.InStock, null, string.Empty)));
        _store.Status.Add((ClientK, new WmsReportSerialStatusRow(Id(102), "SN102", Id(10), SerialState.Issued, Id(501), string.Empty)));
        _store.Status.Add((ClientK, new WmsReportSerialStatusRow(Id(103), "SN103", Id(10), SerialState.Captured, null, null, HasMove: false)));
        _store.Status.Add((ClientK, new WmsReportSerialStatusRow(Id(104), "SN104", Id(11), SerialState.InStock, null, string.Empty)));
        _store.LineTasks[Id(500)] = Id(600);
        _store.LineTasks[Id(501)] = Id(610);
        var report = new L13SerialStatusReport(_store, Tasks(TaskView(600, 123456, 1, Day), TaskView(610, 123457, 1, Day)), Settings());

        var all = await Run(report, Client());
        var withOrder = await Run(report, Client() with { SerialOrder = WmsSerialOrderFilter.WithOrder });
        var without = await Run(report, Client() with { SerialOrder = WmsSerialOrderFilter.WithoutOrder });
        var order = await Run(report, Client() with { OrderNumber = 123456 });

        all.Rows.Select(row => Join(row, 2, 4, 5)).Should().Equal(
            ["SN100|bei Kunde|1-23456", "SN101|eingelagert|", "SN102|bei Kunde|1-23457"],
            "wie das Original ohne Seriennummer ohne Ein- oder Auslagerung (SN103) und ohne gelöschten Kundenartikel (SN104)");
        withOrder.Rows.Select(row => row[2]).Should().Equal("SN100", "SN102");
        without.Rows.Select(row => row[2]).Should().Equal("SN101");
        order.Rows.Should().ContainSingle("FW-21: die Auftragsnummer filtert auch in der Anzeige «alle»").Which[2].Should().Be("SN100");
    }

    [Fact]
    public async Task L14_alle_Seriennummern_und_Mengenartikel_mit_Bestand()
    {
        _store.Items[ClientK] = [ItemRow(10, "X"), ItemRow(11, "Z", serials: false), ItemRow(12, "Q", serials: false), ItemRow(13, "D", deleted: true)];
        _store.Serials.Add((ClientK, Serial(100, 10, SerialState.InStock, 1), SerialKind.Serial));
        _store.Serials.Add((ClientK, Serial(101, 10, SerialState.Disposed, null), SerialKind.Serial));
        _store.Serials.Add((ClientK, Serial(103, 13, SerialState.InStock, 1), SerialKind.Serial));
        _store.Serials.Add((ClientK, Serial(102, 11, SerialState.InStock, 1), SerialKind.ItemCode));
        _store.Stock[Id(11)] = 250m;
        _store.Stock[Id(12)] = 0m;

        var data = await Run(new L14SerialListReport(_store, Settings()), Client());

        Cells(data).Should().Equal("X|Artikel X|SN100|eingelagert|1", "X|Artikel X|SN101|entsorgt|1", "Z|Artikel Z|||250");
        data.Totals.Should().Equal(new object?[] { null, null, null, null, 252m });
    }

    [Fact]
    public async Task L15_ein_Lagerkunde_oder_alle_sichtbaren_nach_Lagerort()
    {
        _store.Items[ClientK] = [ItemRow(10, "X")];
        _store.Items[ClientL] = [ItemRow(20, "L")];
        _store.Serials.Add((ClientK, Serial(100, 10, SerialState.InStock, 2), SerialKind.Serial));
        _store.Serials.Add((ClientK, Serial(101, 10, SerialState.InStockReturned, 1), SerialKind.Serial));
        _store.Serials.Add((ClientK, Serial(102, 10, SerialState.Issued, 1), SerialKind.Serial));
        _store.Serials.Add((ClientK, Serial(103, 10, SerialState.InStock, null), SerialKind.Serial));
        _store.Serials.Add((ClientL, Serial(200, 20, SerialState.InStock, 1), SerialKind.Serial));
        var clients = Substitute.For<IWmsClientDirectory>();
        clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);
        var report = new L15BinInformationReport(_store, clients, LocationPaths((1, "A/01"), (2, "B/02")), Settings());

        var one = await Run(report, Client());
        var all = await Run(report, new WmsReportFilter(null, true, null, null, null, null, null, null));

        Cells(one).Should().Equal("A/01|X|SN101|Artikel X|4711 Museum Muster|40/120/75.5|rot|Holz", "B/02|X|SN100|Artikel X|4711 Museum Muster|40/120/75.5|rot|Holz");
        all.Rows.Select(row => row[2]).Should().Equal("SN200", "SN101", "SN100");
    }

    [Fact]
    public async Task L16_offene_Menge_mit_Teillieferung_ohne_geloeschte_Etappe()
    {
        _store.Items[ClientK] = [ItemRow(10, "X"), ItemRow(11, "Z", serials: false)];
        _store.OpenLines.Add((ClientK, new WmsReportOpenLineRow(Id(500), Id(600), Id(10), 5m, 2m, "Raum 1", 1)));
        _store.OpenLines.Add((ClientK, new WmsReportOpenLineRow(Id(501), Id(600), Id(11), 4m, 4m, "Raum 2", 1)));
        _store.OpenLines.Add((ClientK, new WmsReportOpenLineRow(Id(502), Id(610), Id(11), 3m, 0m, string.Empty, 1)));
        var report = new L16ReservedItemsReport(_store, Tasks(TaskView(600, 123456, 1, Day), TaskView(610, 123457, 1, Day, deleted: true)), Settings());

        var data = await Run(report, Client());

        Cells(data).Should().Equal("1-23456|Umzug|X|Artikel X|3|Raum 1|Auslagern");
        data.Totals.Should().Equal(new object?[] { null, null, null, null, 3m, null, null });
    }

    [Fact]
    public async Task L01_je_Etappe_Mengen_der_Prozessschritte_und_Betrag()
    {
        var client = WmsClientId.From(ClientK);
        var city = WmsPriceDistance.Create(WmsPriceDistanceId.New(), client, "Stadt", 0m, 10m, true);
        var model = WmsPriceModel.Create(WmsPriceModelId.New(), client, "Modell");
        var carry = model.AddStep(WmsPriceStepId.New(), 2, "Tragen", 1);
        var pack = model.AddStep(WmsPriceStepId.New(), 2, "Verpacken", 2);
        model.AddStepGroup(2, carry.Id, null, "Tragen");
        model.AddStepGroup(2, pack.Id, null, "Verpacken");
        var category = WmsItemCategoryId.New();
        model.SetPrice(category, city.Id, carry.Id, 5m);
        var pricing = Substitute.For<IWmsPricingStore>();
        pricing.FindModelAsync(ClientK, Arg.Any<CancellationToken>()).Returns(model);
        pricing.ListDistancesAsync(ClientK, Arg.Any<CancellationToken>()).Returns([city]);
        pricing.ListStepCostLinesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new WmsStepCostLine(Id(600), Id(500), Id(10), category.Value, 2, 3m, 4m)]);
        var calculator = Substitute.For<IWmsPriceCalculator>();
        calculator.StepCostsAsync(ClientK, Day, Day, null, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<WmsStepCost>>([new WmsStepCost(Id(600), carry.Id.Value, "Tragen", 1, 2, 20m)]));
        var tasks = Tasks(TaskView(600, 123456, 1, Day), TaskView(610, 123457, 2, Day));
        var report = new L01BillingReport(_store, tasks, pricing, calculator, Settings());

        var data = await Run(report, Period(Day, Day));

        data.Columns.Select(column => column.Header).Should().Equal("Auftrag", "Titel", "Gebäude", "Tragen", "Verpacken", "Datum", "Betrag");
        Cells(data).Should().Equal("1-23456-M1|Umzug|Gebäude Nord|4|0|2026-11-30|20", "1-23457-M2|Umzug|Gebäude Nord|0|0|2026-11-30|0");
        data.Totals.Should().Equal(new object?[] { null, null, null, 4m, 0m, null, 20m });
    }

    [Fact]
    public async Task Mehr_Zeilen_als_die_Grenze_heisst_Bitte_Filter_einschraenken()
    {
        Example();
        var report = new L02PalletsDetailReport(_store, LocationPaths(), Settings(maxRows: 3));

        var result = await report.RunAsync(Client(), 0, 10, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        WmsReportRulesTests.RuleOf(result.Errors.Single()).Should().Be(WmsReportRuleNames.TooManyRows);
    }

    [Fact]
    public async Task Seite_aus_der_ganzen_Tabelle_mit_Summe_ueber_alle()
    {
        Example();
        var report = new L02PalletsDetailReport(_store, LocationPaths(), Settings());

        var page = (await report.RunAsync(Client(), 1, 2, CancellationToken.None)).Value;

        page.TotalCount.Should().Be(4);
        page.Rows.Select(row => row[3]).Should().Equal(5, 4);
        page.Totals.Should().Equal(new object?[] { null, null, null, 12 });
    }

    private void Example()
    {
        // Fach 1: X (3 im Zustand 1, 2 im Zustand 2), Y (1 im Zustand 1); Fach 2: X (4 im Zustand 1), Mengenartikel Z
        // (Artikelcode); Fach 3: W (2 im Zustand 2), V aus der Gruppe «Zubehör» (6 im Zustand 1).
        _store.Items[ClientK] = [ItemRow(10, "X"), ItemRow(11, "Y"), ItemRow(12, "Z", serials: false), ItemRow(13, "W"), ItemRow(14, "V", accessories: true)];
        var serial = 100;
        void Add(int item, SerialState state, int bin, int count, SerialKind kind = SerialKind.Serial)
        {
            for (var index = 0; index < count; index++)
            {
                _store.Serials.Add((ClientK, Serial(serial++, item, state, bin), kind));
            }
        }

        Add(10, SerialState.InStock, 1, 3);
        Add(10, SerialState.InStockReturned, 1, 2);
        Add(11, SerialState.InStock, 1, 1);
        Add(10, SerialState.InStock, 2, 4);
        Add(12, SerialState.InStock, 2, 1, SerialKind.ItemCode);
        Add(13, SerialState.InStockReturned, 3, 2);
        Add(14, SerialState.InStock, 3, 6);
        Add(10, SerialState.Issued, 1, 2);
    }

    private void Flows()
    {
        // X: 2 Seriennummern eingelagert (Original), am Stichtag eine ausgeliefert, eine in zwei Schritten umgelagert.
        // Z: 250 Stück, am Stichtag 10 ausgelagert, eine übernommene Umlagerung mit nur dem Ausgang (A-WK-05) und deren
        // Eingang, 2 Stück entsorgt. V ist Zubehör und fehlt überall.
        _store.Items[ClientK] = [ItemRow(10, "X"), ItemRow(12, "Z", serials: false), ItemRow(14, "V", accessories: true)];
        var before = Day.AddDays(-10);
        _store.Journal.Add((ClientK, Id(10), SerialMove.Inbound, SerialState.InStock, null, At(before, 9)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Inbound, SerialState.InStock, null, At(before, 9)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Relocation, SerialState.InStock, null, At(before, 10)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Outbound, SerialState.Issued, WmsBookingKind.IssueForOrder, At(Day, 7)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Outbound, SerialState.InTransit, WmsBookingKind.RelocateOut, At(Day, 8)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Inbound, SerialState.InStock, WmsBookingKind.RelocateIn, At(Day, 9)));
        _store.Journal.Add((ClientK, Id(10), SerialMove.Outbound, SerialState.Issued, null, At(Day.AddDays(1), 0)));
        _store.Journal.Add((ClientK, Id(14), SerialMove.Inbound, SerialState.InStock, null, At(before, 9)));
        _store.Movements.Add((Id(12), StockMovementKind.Inbound, null, 0, 250m, before, false));
        _store.Movements.Add((Id(12), StockMovementKind.Outbound, WmsBookingKind.IssueForOrder, 0, 10m, Day, false));
        _store.Movements.Add((Id(12), StockMovementKind.Outbound, null, 1, 5m, Day, false));
        _store.Movements.Add((Id(12), StockMovementKind.Inbound, null, 2, 5m, Day, false));
        _store.Movements.Add((Id(12), StockMovementKind.Transfer, null, 0, 7m, Day, false));
        _store.Movements.Add((Id(12), StockMovementKind.Outbound, WmsBookingKind.Dispose, 0, 2m, Day, false));
    }

    /// <summary>Zeitpunkt in Zürich (Winterzeit, UTC+1).</summary>
    private static DateTimeOffset At(DateOnly date, int hour) => new(date.ToDateTime(new TimeOnly(hour, 30)), TimeSpan.FromHours(1));

    private static async Task<WmsReportData> Run(IWmsReport report, WmsReportFilter filter)
    {
        var result = await report.RunAsync(filter, 0, 1_000, CancellationToken.None);
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        result.Value.Columns.Should().HaveCount(result.Value.Rows.FirstOrDefault()?.Count ?? result.Value.Columns.Count);
        return result.Value;
    }

    private static IEnumerable<string> Cells(WmsReportData data) => data.Rows.Select(row => string.Join("|", row.Select(Text)));

    private static string Join(IReadOnlyList<object?> row, params int[] indexes) => string.Join("|", indexes.Select(index => Text(row[index])));

    private static string Text(object? cell) => cell switch
    {
        null => string.Empty,
        DateOnly date => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        decimal number => number.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
        IFormattable value => value.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => cell.ToString() ?? string.Empty,
    };
}
#endif
