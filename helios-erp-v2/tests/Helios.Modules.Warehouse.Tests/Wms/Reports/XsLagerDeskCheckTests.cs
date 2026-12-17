#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.History;
using Helios.Modules.Warehouse.Tests.Wms.Import;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Reports;

/// <summary>
/// Prüflauf <c>xslager-desk-check</c> (Entwurf 7.3) mit Beispieldateien im Probelauf: alle Werte erfunden; Helios kommt
/// über einen Ersatz von <see cref="IXsLagerDeskTargets"/>, das nur Lesemethoden kennt: der Lauf schreibt nie.
/// </summary>
public sealed class XsLagerDeskCheckTests : IDisposable
{
    private readonly WmsImportTestFiles _files = new();
    private readonly FakeTargets _targets = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Beispiel_vergleicht_je_Lagerkunde_alt_gegen_neu()
    {
        WriteExample();
        var (run, report) = NewRun(XsLagerDeskCheck.Command, dryRun: true);
        var flow = new XsLagerDeskCheckFlow { Run = run, Directory = _files.Folder, Targets = _targets };

        await flow.RunAsync(CancellationToken.None);

        report.DryRun.Should().BeTrue();
        report.Counts["1 Seriennummern je Zustand: Lagerkunde 4711, Zustand 2, alt"].Should().Be(4);
        report.Counts["1 Seriennummern je Zustand: Lagerkunde 4711, Zustand 2, neu"].Should().Be(3);
        report.Counts["1 Seriennummern je Zustand: Lagerkunden mit Abweichung"].Should().Be(1);
        report.Counts.Should().NotContainKey("1 Seriennummern je Zustand: Lagerkunde 4711, Zustand 1, alt", "Zustand 1 ist gleich (14)");
        report.Counts["2 «Paletten (Seriennummern)» heute: Lagerkunde 4711, alt"].Should().Be(4);
        report.Counts["2 «Paletten (Seriennummern)» heute: Lagerkunde 4711, neu"].Should().Be(4);
        report.Counts["2 «Paletten (Seriennummern)» heute: Lagerkunde 4711, davon Mengenartikel alt"].Should().Be(1);
        report.Counts["2 «Paletten (Seriennummern)»: Lagerkunden gleich"].Should().Be(1);
        run.Findings.CountOf(XsLagerDeskCheckFlow.StockDiffers).Should().Be(1);
        report.Counts["3 Bestand je Kundenartikel: Lagerkunde 4711, Artikel mit Abweichung"].Should().Be(1);
        report.Counts["4 letzter Historien-Tag: Lagerkunden gleich"].Should().Be(1);
        _targets.HistoryDates.Should().Equal(new DateOnly(2026, 11, 30));
        Journal(report, ", alt wie Original").Should().Be(6);
        Journal(report, ", alt mit Berichtigung (C-097)").Should().Be(5);
        Journal(report, ", neu (L05)").Should().Be(5);
        Journal(report, ", Wirkung der Berichtigung (Berichtigung − Original)").Should().Be(-1);
        report.Counts["5 «Paletten (Lagerjournal)»: Lagerkunden gleich, verglichen mit «alt mit Berichtigung (C-097)»"].Should().Be(1, "L05 rechnet nach C-097 mit der Berichtigung");
        report.Issues.Should().NotContain(issue => issue.Contains("Lagerjournal", StringComparison.Ordinal));
        report.Counts["6 beide Palettenzahlen: Lagerkunde 4711, «Paletten (Seriennummern)»"].Should().Be(4);
        report.Counts["Fächer ohne vollständigen Platzcode (WR-M62; vor dem Stichtag bereinigen)"].Should().Be(3);
        run.Findings.CountOf("Lagerkunde des Exports fehlt in Helios (wms-clients)").Should().Be(1);
    }

    [Fact]
    public async Task Werkzeug_mit_anderer_Einstellung_als_der_Host_meldet_es_und_vergleicht_mit_seiner_Rechnung()
    {
        WriteExample();
        _targets.RelocationAtBothBins = false;
        _targets.JournalPallets = 6;
        var (run, report) = NewRun(XsLagerDeskCheck.Command, dryRun: true);

        await new XsLagerDeskCheckFlow { Run = run, Directory = _files.Folder, Targets = _targets, HostRelocationAtBothBins = true }.RunAsync(CancellationToken.None);

        report.Issues.Should().ContainSingle(issue => issue.Contains(XsLagerDeskCheck.RelocationSettingKey, StringComparison.Ordinal) && issue.Contains("nicht die Zahl der Liste L05", StringComparison.Ordinal));
        report.Counts["5 «Paletten (Lagerjournal)»: Lagerkunden gleich, verglichen mit «alt wie Original»"].Should().Be(1);
    }

    [Fact]
    public void Einstellung_des_Hosts_aus_der_Konfiguration_ohne_Eintrag_true_nach_C097()
    {
        XsLagerDeskCheck.HostRelocationAtBothBins(null).Should().BeTrue();
        XsLagerDeskCheck.HostRelocationAtBothBins(Configuration(null)).Should().BeTrue();
        XsLagerDeskCheck.HostRelocationAtBothBins(Configuration(" false ")).Should().BeFalse();
        var invalid = () => XsLagerDeskCheck.HostRelocationAtBothBins(Configuration("ja"));
        invalid.Should().Throw<InvalidDataException>().WithMessage("*" + XsLagerDeskCheck.RelocationSettingKey + "*");
    }

    [Fact]
    public void UseHostWmsSettings_ersetzt_die_Vorgabe_des_Werkzeugs()
    {
        var services = new ServiceCollection();
        services.TryAddSingleton(WmsSettings.Default);

        services.UseHostWmsSettings(Configuration(null));
        services.TryAddSingleton(WmsSettings.Default);
        using var provider = services.BuildServiceProvider();

        services.Count(descriptor => descriptor.ServiceType == typeof(WmsSettings)).Should().Be(1);
        var settings = provider.GetRequiredService<WmsSettings>();
        settings.JournalPalletsRelocationAtBothBins.Should().BeTrue("wie appsettings.json des Hosts (C-097)");
        settings.Should().Be(WmsSettings.Default with { JournalPalletsRelocationAtBothBins = true });
    }

    [Fact]
    public async Task Fehlende_Datei_laesst_ihre_Pruefung_aus()
    {
        WriteExample();
        File.Delete(Path.Combine(_files.Folder, WmsHistoryImport.RunFile));
        var (run, report) = NewRun(XsLagerDeskCheck.Command, dryRun: true);

        await new XsLagerDeskCheckFlow { Run = run, Directory = _files.Folder, Targets = _targets }.RunAsync(CancellationToken.None);

        report.Issues.Should().Contain(WmsHistoryImport.RunFile + " fehlt: die Prüfungen darauf entfallen.");
        report.Counts.Keys.Should().NotContain(key => key.StartsWith("4 ", StringComparison.Ordinal));
        report.Counts.Keys.Should().Contain(key => key.StartsWith("5 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Palettenzahlen_des_Originals_ohne_Datenbank()
    {
        var items = new Dictionary<int, WmsItemRow>
        {
            [7] = new() { Id = 7, ClientId = 4, GroupId = 1, HasSerialNumbers = true },
            [9] = new() { Id = 9, ClientId = 4, GroupId = 1, HasSerialNumbers = false },
            [11] = new() { Id = 11, ClientId = 4, GroupId = 2, HasSerialNumbers = true },
        };
        var accessories = new HashSet<int> { 2 };
        WmsSerialRow Serial(int id, int item, int status, int? parent) =>
            new() { Id = id, ItemId = item, Status = status, MappingId = parent is null ? 0 : 70, MappingType = 7, MappingParentId = parent };

        var (pallets, quantityItems) = XsLagerDeskCheckFlow.LegacySerialPallets(items, accessories, [Serial(1, 7, 1, 40), Serial(2, 7, 1, 40), Serial(3, 7, 2, 41), Serial(4, 9, 1, 41), Serial(5, 11, 1, 42), Serial(6, 7, 1, null)]);

        pallets.Should().Be(2, "X/40 einmal und Z/41; Zustand 2, Zubehör und Stücke ohne Fach zählen nicht");
        quantityItems.Should().Be(1);
        XsLagerDeskCheckFlow.LegacyGuid("bin", 40).Should().Be(XsLagerDeskCheckFlow.LegacyGuid("bin", 40)).And.NotBe(XsLagerDeskCheckFlow.LegacyGuid("item", 40));
    }

    private static IConfiguration Configuration(string? relocationAtBothBins) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(relocationAtBothBins is null
                ? Array.Empty<KeyValuePair<string, string?>>()
                : new[] { new KeyValuePair<string, string?>(XsLagerDeskCheck.RelocationSettingKey, relocationAtBothBins) })
            .Build();

    private static int Journal(OrderImportReport report, string suffix) =>
        report.Counts.Single(entry => entry.Key.StartsWith("5 «Paletten (Lagerjournal)» am ", StringComparison.Ordinal) && entry.Key.EndsWith(suffix, StringComparison.Ordinal)).Value;

    private void WriteExample()
    {
        _files.Write(WmsClientImport.ClientFile,
        [
            With(Row("intCompDepID", 4), ("intDepNumber", 4711), ("strName", "Kunde K")),
            With(Row("intCompDepID", 5), ("intDepNumber", 4712), ("strName", "Kunde ohne Helios")),
        ]);
        _files.Write(WmsItemImport.GroupFile,
        [
            With(Row("intItemGrpID", 1), ("intCompDepID", 4), ("IsAccessories", 0)),
            With(Row("intItemGrpID", 2), ("intCompDepID", 4), ("IsAccessories", 1)),
        ]);
        _files.Write(WmsItemImport.ItemFile,
        [
            Item(7, "X", 1, true), Item(8, "Y", 1, true), Item(9, "Z", 1, false), Item(10, "W", 1, true), Item(11, "V", 2, true),
        ]);
        var serials = new List<Dictionary<string, object?>>();
        var next = 1;
        void Add(int item, int status, int bin, int count)
        {
            for (var index = 0; index < count; index++)
            {
                serials.Add(With(Row("intSerialID", next++), ("intItemID", item), ("strSerialNo", "S" + next), ("intStatus", status),
                    ("intMappingID", 700 + bin), ("intMappingType", 7), ("intMappingParentID", bin), ("strMappingStatus", "A")));
            }
        }

        Add(7, 1, 40, 3);
        Add(7, 2, 40, 2);
        Add(8, 1, 40, 1);
        Add(7, 1, 41, 4);
        Add(9, 1, 41, 1);
        Add(10, 2, 42, 2);
        Add(11, 1, 42, 6);
        _files.Write(WmsSerialImport.SerialFile, serials);
        _files.Write(WmsStockImport.DetailFile,
        [
            With(Row("intDetailID", 1), ("intItemID", 9), ("decQty", 250), ("intMappingID", 741), ("intParentID", 41), ("strMappingStatus", "A")),
            With(Row("intDetailID", 2), ("intItemID", 7), ("decQty", 9), ("intMappingID", 740), ("intParentID", 40), ("strMappingStatus", "A")),
        ]);
        _files.Write(WmsHistoryImport.RunFile,
        [
            With(Row("intWMSStockHistoryQueueID", 1), ("dtmDate", "2026-11-29T23:00:00"), ("intCompDepID", 4), ("decTotalPalette", 3), ("decTotalQty", 8), ("intLocationCount", 2)),
            With(Row("intWMSStockHistoryQueueID", 2), ("dtmDate", "2026-11-30T23:00:00"), ("intCompDepID", 4), ("decTotalPalette", 4), ("decTotalQty", 9), ("intLocationCount", 2)),
        ]);
        _files.Write(WmsStockImport.JournalFile,
        [
            Move(1, 7, 1, 5, from: 0, to: 40),
            Move(2, 8, 1, 1, from: 0, to: 40),
            Move(3, 7, 1, 4, from: 0, to: 41),
            Move(4, 9, 1, 250, from: 0, to: 41),
            Move(5, 10, 1, 2, from: 0, to: 42),
            Move(6, 11, 1, 6, from: 0, to: 42),
            Move(7, 7, 3, 5, from: 40, to: 43),
        ]);
        _targets.SerialStates[1] = 14;
        _targets.SerialStates[2] = 3;
        _targets.Stock[9] = 250m;
        _targets.Stock[7] = 8m;
    }

    private static Dictionary<string, object?> Item(int id, string number, int group, bool serials) =>
        With(Row("intItemID", id), ("intCompDepID", 4), ("intGroupCompDepID", 4), ("intItemGrpID", group), ("strItemNo", number), ("IsSerialNo", serials ? 1 : 0), ("IsActive", 1));

    private static Dictionary<string, object?> Move(int id, int item, int type, decimal quantity, int from, int to) =>
        With(Row("intJournalID", id), ("intItemID", item), ("intMoveType", type), ("decQty", quantity), ("intWBinIDFrom", from), ("intWBinIDTo", to), ("dtmMoveDate", "2021-05-03T00:00:00"));

    private sealed class FakeTargets : IXsLagerDeskTargets
    {
        public Dictionary<int, int> SerialStates { get; } = [];

        public Dictionary<int, decimal> Stock { get; } = [];

        public List<DateOnly> HistoryDates { get; } = [];

        public bool RelocationAtBothBins { get; set; } = true;

        public int JournalPallets { get; set; } = 5;

        public bool JournalPalletsRelocationAtBothBins => RelocationAtBothBins;

        public Task<IReadOnlyDictionary<int, Guid>> ClientsByLegacyIdAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<int, Guid>>(new Dictionary<int, Guid> { [4] = Id(4) });

        public Task<IReadOnlyDictionary<int, int>> SerialStatesAsync(Guid clientId, CancellationToken ct) => Task.FromResult<IReadOnlyDictionary<int, int>>(SerialStates);

        public Task<int> SerialPalletsNowAsync(Guid clientId, CancellationToken ct) => Task.FromResult(4);

        public Task<int> JournalPalletsAsync(Guid clientId, DateOnly date, CancellationToken ct) => Task.FromResult(JournalPallets);

        public Task<WmsStockHistoryTotal?> HistoryAsync(Guid clientId, DateOnly date, CancellationToken ct)
        {
            HistoryDates.Add(date);
            return Task.FromResult<WmsStockHistoryTotal?>(new WmsStockHistoryTotal(clientId, date, 4m, 9m, 2));
        }

        public Task<IReadOnlyDictionary<int, decimal>> StockByLegacyItemAsync(Guid clientId, CancellationToken ct) => Task.FromResult<IReadOnlyDictionary<int, decimal>>(Stock);

        public Task<int> BinsWithoutCodeAsync(CancellationToken ct) => Task.FromResult(3);
    }
}
#endif
