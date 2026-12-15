#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Wms.Persistence;

/// <summary>
/// Regeln der Leser des WMS-Kerns ohne Datenbank (Nachprüfung WK): Platzcodes werden wie im Original ohne Rücksicht auf
/// Gross- und Kleinschreibung aufgelöst (WR-33; SQL Server mit einer Sortierung «CI»), und das Journal der
/// Mietkonto-Zeilen wird vollständig gelesen oder mit einer Regel abgelehnt, nie still abgeschnitten. Die Abfragen
/// selbst prüft <see cref="WmsCoreDatabaseTests"/> gegen PostgreSQL.
/// </summary>
public sealed class WmsReaderRulesTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly StorageLocationId Warehouse = Location(1);
    private static readonly StorageLocationId Floor = Location(2);
    private static readonly StorageLocationId Rack = Location(3);
    private static readonly StorageLocationId OtherRack = Location(4);
    private static readonly StorageLocationId Bin = Location(11);
    private static readonly StorageLocationId LowerBin = Location(12);
    private static readonly StorageLocationId OtherRackBin = Location(13);
    private static readonly StorageLocationId UmlautBin = Location(14);
    private static readonly StorageLocationId TwinA = Location(15);
    private static readonly StorageLocationId TwinB = Location(16);
    private static readonly StorageLocationId CaseTwinA = Location(17);
    private static readonly StorageLocationId CaseTwinB = Location(18);

    private static readonly Guid LineA = Guid.Parse("0a5e0000-0000-4000-8000-0000000002a1");
    private static readonly Guid LineB = Guid.Parse("0a5e0000-0000-4000-8000-0000000002b1");
    private static readonly Guid LineC = Guid.Parse("0a5e0000-0000-4000-8000-0000000002c1");
    private static readonly Guid LineD = Guid.Parse("0a5e0000-0000-4000-8000-0000000002d1");
    private static readonly Guid Item = Guid.Parse("0a5e0000-0000-4000-8000-000000000251");
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 7, 0, 0, TimeSpan.Zero);

    private static StorageLocationId Location(int number) =>
        StorageLocationId.From(Guid.Parse($"0a5e0000-0000-4000-8000-{number:D12}"));

    private static WmsLocationReader.LocationRow Row(StorageLocationId id, StorageLocationId? parent, string abbreviation) =>
        new(id, parent, abbreviation);

    // Gespeichert wie erfasst: Lager «zh», Geschoss «Eg», Regal «r01»; Fächer gemischt geschrieben.
    private static WmsBinRef Resolve(string code)
    {
        WmsLocationCode.TryParse(code, out var parts).Should().BeTrue(code);
        return WmsLocationReader.Resolve(
            code,
            parts,
            [Row(Warehouse, null, "zh")],
            [Row(Floor, Warehouse, "Eg")],
            [Row(Rack, Floor, "r01"), Row(OtherRack, Floor, "R02")],
            [
                Row(Bin, Rack, "01-00"),
                Row(LowerBin, Rack, "1a-10"),
                Row(OtherRackBin, OtherRack, "1A-10"),
                Row(UmlautBin, Rack, "ä-1"),
                Row(TwinA, Rack, "02-00"),
                Row(TwinB, Rack, "02-00"),
                Row(CaseTwinA, Rack, "03-x"),
                Row(CaseTwinB, Rack, "03-X"),
            ]);
    }

    [Fact]
    public void Platzcode_ohne_Ruecksicht_auf_Gross_und_Kleinschreibung_wie_im_Original()
    {
        Resolve("ZH-EG-R01-01-00").LocationId.Should().Be(Bin);
        Resolve("zh-eg-r01-01-00").LocationId.Should().Be(Bin);
        Resolve("Zh-eG-R01-1A-10").LocationId.Should().Be(LowerBin);
        Resolve("ZH-EG-R02-1a-10").LocationId.Should().Be(OtherRackBin, "gleiches Kürzel unter einem anderen Regal ist kein Doppel");
        Resolve("ZH-EG-R01-Ä-1").LocationId.Should().Be(UmlautBin);
        Resolve("ZH-EG-R01-01-00").IsResolved.Should().BeTrue();
    }

    [Fact]
    public void Platzcode_mehrdeutig_auch_bei_Doppeln_die_sich_nur_in_der_Schreibweise_unterscheiden()
    {
        // WL prüft die Eindeutigkeit unter Geschwistern ebenso ohne Gross- und Kleinschreibung (WR-32); übernommene
        // Doppel bleiben stehen und werden gemeldet.
        Resolve("ZH-EG-R01-02-00").Should().Be(new WmsBinRef("ZH-EG-R01-02-00", null, WmsRuleNames.LocationAmbiguous));
        Resolve("ZH-EG-R01-03-x").Rule.Should().Be(WmsRuleNames.LocationAmbiguous);
        Resolve("ZH-EG-R01-03-X").Rule.Should().Be(WmsRuleNames.LocationAmbiguous);
    }

    [Fact]
    public void Platzcode_unbekannt()
    {
        Resolve("ZH-EG-R01-99-00").Should().Be(new WmsBinRef("ZH-EG-R01-99-00", null, WmsRuleNames.LocationUnknown));
        Resolve("BE-EG-R01-01-00").Rule.Should().Be(WmsRuleNames.LocationUnknown);
        Resolve("ZH-OG-R01-01-00").Rule.Should().Be(WmsRuleNames.LocationUnknown);
        Resolve("ZH-EG-R03-01-00").Rule.Should().Be(WmsRuleNames.LocationUnknown);
    }

    [Fact]
    public void Vergleichsschluessel_wie_upper_in_PostgreSQL()
    {
        WmsLocationReader.Key("zh").Should().Be("ZH");
        WmsLocationReader.Key("ä-1x").Should().Be("Ä-1X");
        WmsLocationReader.Key("01-00").Should().Be("01-00");
    }

    // ---- Journal der Mietkonto-Zeilen -----------------------------------------------------------

    private static SerialJournalEntry Entry(int number, Guid line, SerialNumberId serial, int minutes) =>
        SerialJournalEntry.Import(
            Guid.Parse($"0a5e0000-0000-4000-8000-{number:D12}"),
            serial,
            new SerialJournalData(
                DataOrigin.Erp,
                Item,
                SerialMove.Outbound,
                SerialState.Issued,
                1m,
                null,
                line,
                null,
                null,
                null,
                null,
                string.Empty,
                string.Empty,
                0,
                Start.AddMinutes(minutes),
                "Test",
                null,
                null));

    private static SerialNumberId Serial(int number) =>
        SerialNumberId.From(Guid.Parse($"0a5e0000-0000-4000-8000-{number:D12}"));

    /// <summary>Wie die Abfrage: Filter, feste Reihenfolge, Grenze; merkt sich die Aufrufe.</summary>
    private sealed class JournalSource(IReadOnlyList<SerialJournalEntry> rows)
    {
        public List<(int Ids, int Take)> Calls { get; } = [];

        public Task<List<SerialJournalEntry>> Query(Guid?[] ids, int take, CancellationToken cancellationToken)
        {
            Calls.Add((ids.Length, take));
            return Task.FromResult(rows
                .Where(row => ids.Contains(row.RentAccountLineId))
                .OrderBy(row => row.SerialNumberId.Value)
                .ThenBy(row => row.CreatedAt)
                .ThenBy(row => row.Id)
                .Take(take)
                .ToList());
        }
    }

    private static List<SerialJournalEntry> Sorted(IEnumerable<SerialJournalEntry> rows) =>
        [.. rows.OrderBy(row => row.SerialNumberId.Value).ThenBy(row => row.CreatedAt).ThenBy(row => row.Id)];

    [Fact]
    public async Task Journal_der_Mietkonto_Zeilen_vollstaendig_auch_wenn_ein_Abschnitt_die_Grenze_ueberschreitet()
    {
        var rows = new List<SerialJournalEntry>
        {
            Entry(101, LineA, Serial(901), 30),
            Entry(102, LineA, Serial(901), 10),
            Entry(103, LineA, Serial(902), 20),
            Entry(104, LineB, Serial(903), 5),
            Entry(105, LineB, Serial(901), 40),
            Entry(106, LineC, Serial(904), 1),
            Entry(107, Guid.Parse("0a5e0000-0000-4000-8000-0000000002e1"), Serial(905), 1),
        };
        var source = new JournalSource(rows);

        var result = await SerialNumberRepository.ReadRentJournalAsync(
            [LineA, Guid.Empty, LineB, LineA, LineC, LineD], source.Query, maxPerQuery: 3, maxTotal: 10, None);

        result.Should().Equal(Sorted(rows.Take(6)), "jede Zeile genau einmal, nach Seriennummer, Zeit und Id");
        source.Calls.Should().Equal((4, 4), (2, 4), (1, 11), (1, 8), (2, 4));
        source.Calls.Where(call => call.Ids > 1).Should().OnlyContain(call => call.Take == 4, "ein Abschnitt liest nie mehr als die Grenze + 1");
    }

    [Fact]
    public async Task Eine_Zeile_ueber_der_Gesamtgrenze_wird_gemeldet_nicht_abgeschnitten()
    {
        var single = new JournalSource([.. Enumerable.Range(0, 6).Select(index => Entry(200 + index, LineA, Serial(910 + index), index))]);

        var act = () => SerialNumberRepository.ReadRentJournalAsync([LineA], single.Query, maxPerQuery: 2, maxTotal: 5, None);

        (await act.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be(WmsRuleNames.SerialJournalTooLarge);
        single.Calls.Should().Equal((1, 6));

        // Zwei Zeilen, zusammen über der Gesamtgrenze.
        var two = new JournalSource(
        [
            .. Enumerable.Range(0, 3).Select(index => Entry(300 + index, LineA, Serial(920 + index), index)),
            .. Enumerable.Range(0, 3).Select(index => Entry(310 + index, LineB, Serial(930 + index), index)),
        ]);

        var both = () => SerialNumberRepository.ReadRentJournalAsync([LineA, LineB], two.Query, maxPerQuery: 3, maxTotal: 5, None);

        (await both.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be(WmsRuleNames.SerialJournalTooLarge);
    }

    [Fact]
    public async Task Ohne_Zeilen_keine_Abfrage()
    {
        var source = new JournalSource([Entry(401, LineA, Serial(940), 0)]);

        var result = await SerialNumberRepository.ReadRentJournalAsync([Guid.Empty], source.Query, maxPerQuery: 3, maxTotal: 10, None);

        result.Should().BeEmpty();
        source.Calls.Should().BeEmpty();
        SerialNumberRepository.MaxRentJournalRows.Should().BeGreaterThan(SerialNumberRepository.MaxJournalRows);
    }
}
#endif
