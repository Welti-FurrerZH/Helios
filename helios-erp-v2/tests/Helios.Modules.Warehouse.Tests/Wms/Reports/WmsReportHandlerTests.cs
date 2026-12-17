#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Reports.Lists;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Spreadsheets;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Wms.Reports.ReportTestData;

namespace Helios.Modules.Warehouse.Tests.Wms.Reports;

/// <summary>Abfragen der Listen: Recht, Sichtbereich, Seite und Excel (WR-M80, WR-M97, WR-M99).</summary>
public sealed class WmsReportHandlerTests
{
    private readonly FakeReportStore _store = new();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();
    private readonly CapturingWriter _writer = new();
    private readonly RentTestClock _clock = new();
    private readonly RecordingTimeout _timeout = new();

    public WmsReportHandlerTests()
    {
        _clock.SetSwiss(new DateTime(2026, 12, 16, 14, 5, 0));
        _store.Items[ClientK] = [ItemRow(10, "X"), ItemRow(11, "Y"), ItemRow(12, "Z", serials: false)];
        _store.Serials.Add((ClientK, Serial(100, 10, SerialState.InStock, null), SerialKind.Serial));
        _store.Serials.Add((ClientK, Serial(101, 11, SerialState.InStock, null), SerialKind.Serial));
        _store.Stock[Id(12)] = 7.5m;
        _clients.GetAsync(ClientK, Arg.Any<CancellationToken>()).Returns(new WmsClientInfo(
            ClientK, 4711, "MUS", "Museum Muster", string.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), string.Empty, true, false, null));
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);
    }

    [Fact]
    public async Task Ohne_Recht_verboten()
    {
        var user = RentTestUsers.SignedIn("warehouse.stock.view");

        var list = await new ListWmsReportsHandler(user).Handle(new ListWmsReports(), CancellationToken.None);
        var page = await Page(user).Handle(new GetWmsReport(WmsReportKind.SerialList, Client(), 1, 0), CancellationToken.None);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        page.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Definitionen_mit_Recht()
    {
        var result = await new ListWmsReportsHandler(Viewer()).Handle(new ListWmsReports(), CancellationToken.None);

        result.Value.Should().HaveCount(16);
    }

    [Fact]
    public async Task Lagerkunde_ausserhalb_des_Sichtbereichs_gibt_es_nicht()
    {
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { ClientL });

        var result = await Page(Viewer()).Handle(new GetWmsReport(WmsReportKind.SerialList, Client(), 1, 0), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Stichtag_nach_heute_und_unbekannte_Auswertung()
    {
        var handler = Page(Viewer());

        var future = await handler.Handle(new GetWmsReport(WmsReportKind.SerialList, Client() with { Date = new DateOnly(2026, 12, 17) }, 1, 0), CancellationToken.None);
        var unknown = await handler.Handle(new GetWmsReport(WmsReportKind.Billing, Client(), 1, 0), CancellationToken.None);

        future.IsSuccess.Should().BeTrue("L14 kennt keinen Stichtag; das Feld wird geleert");
        WmsReportRulesTests.RuleOf(unknown.Errors.Single()).Should().Be(WmsReportRuleNames.UnknownKind, "L01 ist in diesem Test nicht registriert");
    }

    [Fact]
    public async Task Seite_auf_dem_Server_geblaettert()
    {
        var result = await Page(Viewer()).Handle(new GetWmsReport(WmsReportKind.SerialList, Client(), 2, 2), CancellationToken.None);

        result.Value.TotalCount.Should().Be(3);
        result.Value.Rows.Should().ContainSingle().Which[0].Should().Be("Z");
        result.Value.Totals.Should().Equal(new object?[] { null, null, null, null, 9.5m });
        result.Value.Kind.Should().Be(WmsReportKind.SerialList);
    }

    [Fact]
    public async Task Excel_mit_Blatt_Daten_Kopfzeilen_Zahlen_als_Zahl_und_Summe()
    {
        var result = await Export(WmsReportSettings.Default).Handle(new ExportWmsReport(WmsReportKind.SerialList, Client()), CancellationToken.None);

        result.Value.FileName.Should().Be("Artikel-Serien-Nr_4711_20261216.xlsx");
        result.Value.RowCount.Should().Be(3);
        var sheet = _writer.Sheets.Should().ContainSingle().Subject;
        sheet.Name.Should().Be("Daten");
        sheet.TitleLines.Should().Equal("Artikel – Serien-Nr", "Lagerkunde: 4711 Museum Muster", "Filter: keiner", "Stand 16.12.2026 14:05");
        sheet.Columns.Select(column => column.Header).Should().Equal("Artikelnummer", "Artikelbezeichnung", "Serien-Nr.", "Status", "Menge");
        sheet.Columns.Last().Kind.Should().Be(SpreadsheetValueKind.Decimal);
        var rows = sheet.Rows.ToList();
        rows.Should().HaveCount(4);
        rows[0][4].Should().BeOfType<decimal>().Which.Should().Be(1m);
        rows[3].Should().Equal(new object?[] { "Total", null, null, null, 9.5m });
    }

    [Fact]
    public async Task Excel_ueber_MaxExportRows_Bitte_Filter_einschraenken()
    {
        var result = await Export(new WmsReportSettings { MaxExportRows = 2 }).Handle(new ExportWmsReport(WmsReportKind.SerialList, Client()), CancellationToken.None);

        WmsReportRulesTests.RuleOf(result.Errors.Single()).Should().Be(WmsReportRuleNames.TooManyRows);
        _writer.Sheets.Should().BeEmpty();
    }

    [Fact]
    public async Task Excel_laeuft_mit_der_langen_Frist_des_Exports_und_setzt_sie_danach_zurueck()
    {
        // Abgleich N K8: Npgsql bricht nach 30 s ab, die Maske wartet auf den Export 10 min.
        var report = new ObservedReport(new L14SerialListReport(_store, WmsReportSettings.Default), _timeout);
        var handler = new ExportWmsReportHandler([report], _clients, Viewer(), _writer, _clock, WmsReportSettings.Default, _timeout);

        var result = await handler.Handle(new ExportWmsReport(WmsReportKind.SerialList, Client()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _timeout.Requested.Should().Equal(TimeSpan.FromMinutes(10));
        report.SeenTimeouts.Should().Equal(TimeSpan.FromMinutes(10));
        _timeout.Current.Should().BeNull("nach dem Export gilt wieder die bisherige Frist");
    }

    [Fact]
    public async Task Excel_setzt_die_Frist_auch_nach_einem_Fehler_zurueck()
    {
        var handler = Export(new WmsReportSettings { MaxExportRows = 2, ExportCommandTimeoutSeconds = 900 });

        var result = await handler.Handle(new ExportWmsReport(WmsReportKind.SerialList, Client()), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        _timeout.Requested.Should().Equal(TimeSpan.FromMinutes(15));
        _timeout.Current.Should().BeNull();
    }

    [Fact]
    public async Task Die_Seite_bleibt_bei_der_Frist_des_Hosts()
    {
        var report = new ObservedReport(new L14SerialListReport(_store, WmsReportSettings.Default), _timeout);
        var handler = new GetWmsReportHandler([report], _clients, Viewer(), _clock, WmsReportSettings.Default);

        var result = await handler.Handle(new GetWmsReport(WmsReportKind.SerialList, Client(), 1, 0), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        report.SeenTimeouts.Should().Equal(new TimeSpan?[] { null });
        _timeout.Requested.Should().BeEmpty();
    }

    [Theory]
    [InlineData(600, 600)]
    [InlineData(900, 900)]
    [InlineData(1, 30)]
    [InlineData(0, 30)]
    [InlineData(-5, 30)]
    [InlineData(7_200, 3_600)]
    public void Frist_des_Exports_aus_den_Einstellungen_begrenzt(int configured, int expectedSeconds)
    {
        WmsReportTimeouts.Export(new WmsReportSettings { ExportCommandTimeoutSeconds = configured })
            .Should().Be(TimeSpan.FromSeconds(expectedSeconds));
        WmsReportTimeouts.Export(WmsReportSettings.Default).Should().Be(TimeSpan.FromMinutes(10), "Vorgabe = Frist der Maske (wmsReportTimeoutMs)");
    }

    [Fact]
    public async Task Lagerkunden_der_Filterzeile_mit_dem_Recht_der_Listen_allein_im_Sichtbereich()
    {
        // Abgleich W6 (OL mit OW): Ohne diese Abfrage brauchte die Maske das Leserecht der Maske «Lagerkunde» (WR-M97).
        var source = Substitute.For<IWmsReportClients>();
        IReadOnlySet<Guid> visible = new HashSet<Guid> { ClientK };
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(visible);
        source.ListAsync(visible, ListWmsReportClients.MaxClients, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WmsReportClientOptionDto>>([new WmsReportClientOptionDto(ClientK, 4711, "MUS", "Museum Muster", true)]));

        var allowed = await new ListWmsReportClientsHandler(source, _clients, Viewer()).Handle(new ListWmsReportClients(), CancellationToken.None);
        var denied = await new ListWmsReportClientsHandler(source, _clients, RentTestUsers.SignedIn("warehouse.wms.clients.view"))
            .Handle(new ListWmsReportClients(), CancellationToken.None);

        allowed.Value.Should().ContainSingle().Which.Should().Be(new WmsReportClientOptionDto(ClientK, 4711, "MUS", "Museum Muster", true));
        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await source.Received(1).ListAsync(visible, ListWmsReportClients.MaxClients, Arg.Any<CancellationToken>());
    }

    private static ICurrentUser Viewer() => RentTestUsers.SignedIn(WmsReportPermissions.View);

    private IWmsReport[] Reports(WmsReportSettings settings) => [new L14SerialListReport(_store, settings)];

    private GetWmsReportHandler Page(ICurrentUser user) => new(Reports(WmsReportSettings.Default), _clients, user, _clock, WmsReportSettings.Default);

    private ExportWmsReportHandler Export(WmsReportSettings settings) => new(Reports(settings), _clients, Viewer(), _writer, _clock, settings, _timeout);

    /// <summary>Frist wie im Kontext der Anfrage: <see cref="Current"/> gilt bis zur Freigabe, danach die bisherige.</summary>
    private sealed class RecordingTimeout : IWmsReportCommandTimeout
    {
        public TimeSpan? Current { get; private set; }

        public List<TimeSpan> Requested { get; } = [];

        public IDisposable Extend(TimeSpan timeout)
        {
            Requested.Add(timeout);
            var before = Current;
            Current = timeout;
            return new Undo(() => Current = before);
        }

        private sealed class Undo(Action undo) : IDisposable
        {
            public void Dispose() => undo();
        }
    }

    /// <summary>Merkt sich die Frist, mit der die Auswertung läuft.</summary>
    private sealed class ObservedReport(IWmsReport inner, RecordingTimeout timeout) : IWmsReport
    {
        public List<TimeSpan?> SeenTimeouts { get; } = [];

        public WmsReportKind Kind => inner.Kind;

        public WmsReportDefinitionDto Definition => inner.Definition;

        public Task<FluentResults.Result<WmsReportData>> RunAsync(WmsReportFilter filter, int skip, int take, CancellationToken cancellationToken)
        {
            SeenTimeouts.Add(timeout.Current);
            return inner.RunAsync(filter, skip, take, cancellationToken);
        }
    }

    private sealed class CapturingWriter : ISpreadsheetWriter
    {
        public List<SpreadsheetSheet> Sheets { get; } = [];

        public byte[] Write(IReadOnlyList<SpreadsheetSheet> sheets)
        {
            Sheets.AddRange(sheets);
            return [1, 2, 3];
        }
    }
}
#endif
