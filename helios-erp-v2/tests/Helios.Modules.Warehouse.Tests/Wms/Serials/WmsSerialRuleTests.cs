using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Serials;

namespace Helios.Modules.Warehouse.Tests.Wms.Serials;

/// <summary>Prüfung gescannter Codes (WR-21, WR-24), Seriennummern beim Kunden für den Verkauf (Mietkonto) und Abweichungen (WR-97).</summary>
public sealed class WmsSerialRuleTests
{
    private static readonly Guid ClientId = Guid.Parse("0e000000-0000-4000-8000-0000000000c1");

    [Fact]
    public void Artikelcode_ist_fuer_jede_Buchung_zulaessig_ausser_Erfassen()
    {
        var code = Code(isSerialItem: false, SerialState.Captured);

        WmsScanRules.Check(WmsBookingKind.Store, code).IsAllowed.Should().BeTrue();
        WmsScanRules.Check(WmsBookingKind.IssueForOrder, code).IsAllowed.Should().BeTrue();
        var register = WmsScanRules.Check(WmsBookingKind.Register, code);
        register.IsAllowed.Should().BeFalse();
        register.Rule.Should().Be(WmsRuleNames.SerialExists);
    }

    [Fact]
    public void Seriennummer_folgt_dem_Zustandsmodell_und_nennt_den_Zustand()
    {
        var issued = WmsScanRules.Check(WmsBookingKind.IssueForOrder, Code(true, SerialState.Issued));
        var store = WmsScanRules.Check(WmsBookingKind.Store, Code(true, SerialState.Issued));
        var exists = WmsScanRules.Check(WmsBookingKind.Register, Code(true, SerialState.InStock));

        issued.IsAllowed.Should().BeFalse();
        issued.Rule.Should().Be(WmsRuleNames.SerialState);
        issued.Message.Should().Contain("SN-1").And.Contain("«");
        store.IsAllowed.Should().BeTrue();
        store.IsWarning.Should().BeFalse();
        exists.Rule.Should().Be(WmsRuleNames.SerialExists);
        exists.Message.Should().Be("Die Seriennummer SN-1 ist schon erfasst.");
    }

    [Fact]
    public void Entsorgte_Seriennummer_wieder_einlagern_ist_erlaubt_mit_Warnung()
    {
        var check = WmsScanRules.Check(WmsBookingKind.Store, Code(true, SerialState.Disposed));

        check.IsAllowed.Should().BeTrue();
        check.IsWarning.Should().BeTrue();
        check.Rule.Should().Be(WmsRuleNames.SerialWasDisposed);
    }

    [Fact]
    public void Beim_Kunden_ist_nur_wer_zuletzt_auf_dieser_Mietzeile_ausgegeben_und_nicht_zurueckgenommen_wurde()
    {
        var rentLine = Guid.NewGuid();
        var otherLine = Guid.NewGuid();
        var atCustomer = SerialNumberId.New();
        var returned = SerialNumberId.New();
        var reissued = SerialNumberId.New();
        var elsewhere = SerialNumberId.New();
        var start = new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero);
        var journal = new List<SerialJournalEntry>
        {
            Entry(atCustomer, rentLine, SerialState.Issued, start),
            Entry(returned, rentLine, SerialState.Issued, start),
            Entry(returned, rentLine, SerialState.InStockReturned, start.AddDays(3)),
            Entry(reissued, rentLine, SerialState.Issued, start),
            Entry(reissued, rentLine, SerialState.InStockReturned, start.AddDays(1)),
            Entry(reissued, rentLine, SerialState.Issued, start.AddDays(2)),
            Entry(elsewhere, otherLine, SerialState.Issued, start),
        };

        RentSaleRules.SerialsAtCustomer(journal, rentLine).Should().BeEquivalentTo(new[] { atCustomer, reissued });
        RentSaleRules.SerialsAtCustomer([], rentLine).Should().BeEmpty();
    }

    [Fact]
    public void Abweichungen_nur_fuer_ungleiche_Zellen_von_Artikeln_mit_Seriennummern()
    {
        var item = Guid.NewGuid();
        var bin1 = Guid.NewGuid();
        var bin2 = Guid.NewGuid();
        var bin3 = Guid.NewGuid();
        var unknownItem = Guid.NewGuid();

        var rows = SerialStockDeviationRules.Compute(
            [new SerialItemFact(item, ClientId, "X", "Stuhl", true)],
            [new StockFact(item, bin1, 5m), new StockFact(item, bin2, 2m), new StockFact(unknownItem, bin1, 9m)],
            [new SerialCountFact(item, bin1, 3), new SerialCountFact(item, bin2, 2), new SerialCountFact(item, bin3, 1)]);

        rows.Select(row => (row.LocationId, row.StockQuantity, row.SerialCount, row.Difference)).Should().BeEquivalentTo(new[]
        {
            (bin1, 5m, 3, -2m),
            (bin3, 0m, 1, 1m),
        });
    }

    private static WmsCodeInfo Code(bool isSerialItem, SerialState state) =>
        new(Guid.NewGuid(), "SN-1", Guid.NewGuid(), "X", "Stuhl", ClientId, isSerialItem, state, null, string.Empty, null);

    private static SerialJournalEntry Entry(SerialNumberId serial, Guid rentLine, SerialState state, DateTimeOffset at) =>
        SerialJournalEntry.Import(
            Guid.NewGuid(),
            serial,
            new SerialJournalData(
                DataOrigin.Erp,
                Guid.NewGuid(),
                state == SerialState.Issued ? SerialMove.Outbound : SerialMove.Inbound,
                state,
                1m,
                state == SerialState.Issued ? null : StorageLocationId.New(),
                rentLine,
                null,
                null,
                null,
                null,
                string.Empty,
                string.Empty,
                0,
                at,
                "Test",
                null,
                null));
}
