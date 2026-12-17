using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Bookings;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Modules.Warehouse.Tests.Wms.Bookings;
using Helios.Modules.Warehouse.Tests.Wms.DeskBookings;
using Helios.Modules.Warehouse.Tests.Wms.Locations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Serials;

/// <summary>
/// Pflichttests der Angleichung an den Bestand (Entwurf «WMS-Kern» 8.5, WR-97; Entscheid C-097 vom 15.12.2026): Vorschau
/// bucht nichts, Ausführung mit genau der bestätigten Auswahl, fehlende Seriennummern aus dem Nummernkreis, überzählige
/// ausgebucht, nie eine Lagerbewegung. Alle Nummern und Namen sind erfunden.
/// </summary>
public sealed class AlignSerialStockTests
{
    private readonly AlignFixture _fixture = new();

    [Fact]
    public async Task Vorschau_bucht_nichts_und_schlaegt_je_Fach_vor()
    {
        var second = WmsChains.Bin(_fixture.Booking.Structure, _fixture.Chain.Rack, "02-00");
        var chair = _fixture.SerialItem("K001", "Stuhl");
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, chair, 5m);
        _fixture.AddSerials(chair, _fixture.Bin, 3);
        _fixture.Put(second, table, 1m);
        _fixture.AddSerials(table, second, 4);
        var before = _fixture.Snapshot();

        var preview = (await _fixture.Preview()).Value;

        preview.Cells.Should().HaveCount(2);
        var create = preview.Cells[0];
        create.Should().Match<SerialAlignCellDto>(cell => cell.ItemId == chair && cell.Action == SerialAlignAction.Create && cell.Count == 2
            && cell.StockQuantity == 5m && cell.SerialCount == 3 && cell.LocationCode == "H1-00-R01-01-00");
        create.Serials.Should().BeEmpty("Nummern reserviert erst die Ausführung");
        var remove = preview.Cells[1];
        remove.Should().Match<SerialAlignCellDto>(cell => cell.ItemId == table && cell.Action == SerialAlignAction.Remove && cell.Count == 3);
        remove.Serials.Should().HaveCount(4, "zur Auswahl alle Seriennummern des Fachs");
        remove.Serials.Count(serial => serial.Proposed).Should().Be(3);
        preview.Remaining.Should().Be(0);
        preview.Issues.Should().BeEmpty();
        _fixture.Snapshot().Should().Equal(before);
        _fixture.Counter.Calls.Should().BeEmpty();
        _fixture.Bookings.All.Should().BeEmpty();
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Fehlende_Seriennummern_entstehen_aus_dem_Nummernkreis_an_Lager_mit_Bemerkung_ohne_Lagerbewegung()
    {
        var chair = _fixture.SerialItem("K001", "Stuhl");
        _fixture.Put(_fixture.Bin, chair, 5m);
        _fixture.AddSerials(chair, _fixture.Bin, 3);

        var result = await _fixture.AlignProposal();

        result.IsSuccess.Should().BeTrue(Messages(result));
        result.Value.Created.Select(serial => serial.Number).Should().Equal("00000007-00000001", "00000007-00000002");
        result.Value.Removed.Should().BeEmpty();
        var created = _fixture.Serials.Added;
        created.Should().HaveCount(2).And.OnlyContain(serial =>
            serial.State == SerialState.InStock && serial.LocationId == _fixture.Bin.Id && serial.Origin == DataOrigin.Wms
            && serial.Kind == SerialKind.Serial && serial.ClientId == WmsClientId.From(AlignFixture.ClientId) && !serial.IsPrinted);
        created.Select(serial => serial.Id.Value).Should().Equal(result.Value.Created.Select(serial => serial.SerialNumberId));
        foreach (var serial in created)
        {
            serial.JournalEntries.Select(entry => entry.Move).Should().Equal(SerialMove.Captured, SerialMove.Inbound);
            serial.JournalEntries.Should().OnlyContain(entry => entry.Remarks == "Angleichung an Bestand" && entry.BookingId == _fixture.BookingId);
            serial.JournalEntries[1].LocationId.Should().Be(_fixture.Bin.Id);
        }

        _fixture.Counter.Calls.Should().Equal((7, 2));
        _fixture.Stock.QuantityAt(_fixture.Bin, chair).Should().Be(5m, "der Bestand selbst wird nicht gebucht");
        _fixture.Stock.Movements.Should().BeEmpty();
        (await _fixture.Deviations()).Should().BeEmpty();
    }

    [Fact]
    public async Task Ueberzaehlige_bucht_genau_die_gewaehlten_aus_nach_Zustand_4()
    {
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, table, 1m);
        var serials = _fixture.AddSerials(table, _fixture.Bin, 4);
        var preview = (await _fixture.Preview()).Value;
        var proposed = preview.Cells.Single().Serials.Where(serial => serial.Proposed).Select(serial => serial.SerialNumberId).ToList();
        var chosen = serials.Select(serial => serial.Id.Value).Where(id => id != proposed[0]).ToList();
        chosen.Should().HaveCount(3).And.NotEqual(proposed, "der Administrator wählt anders als der Vorschlag");
        var cell = preview.ToSelection().Single() with { SerialNumberIds = chosen };

        var result = await _fixture.Align([cell]);

        result.IsSuccess.Should().BeTrue(Messages(result));
        result.Value.Removed.Select(serial => serial.SerialNumberId).Should().BeEquivalentTo(chosen);
        result.Value.Created.Should().BeEmpty();
        foreach (var serial in serials)
        {
            if (chosen.Contains(serial.Id.Value))
            {
                serial.State.Should().Be(SerialState.Disposed);
                serial.LocationId.Should().BeNull();
                var entry = serial.JournalEntries.Should().ContainSingle().Subject;
                entry.Move.Should().Be(SerialMove.Outbound);
                entry.LocationId.Should().Be(_fixture.Bin.Id, "das Journal nennt das Fach");
                entry.Remarks.Should().Be("Angleichung an Bestand");
            }
            else
            {
                serial.State.Should().Be(SerialState.InStock);
                serial.JournalEntries.Should().BeEmpty();
            }
        }

        _fixture.Stock.QuantityAt(_fixture.Bin, table).Should().Be(1m);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Counter.Calls.Should().BeEmpty();
        (await _fixture.Deviations()).Should().BeEmpty();
    }

    [Fact]
    public async Task Vorschlag_nimmt_die_mit_der_aeltesten_letzten_Bewegung_zuerst()
    {
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, table, 2m);
        var at = new DateTimeOffset(2025, 3, 1, 8, 0, 0, TimeSpan.Zero);
        var newest = _fixture.Moved(table, "SN-D", at.AddDays(30));
        var oldest = _fixture.Moved(table, "SN-C", at);
        var withoutJournal = _fixture.Moved(table, "SN-B", null);
        var middle = _fixture.Moved(table, "SN-A", at.AddDays(10));
        var sameTime = _fixture.Moved(table, "SN-E", at.AddDays(10));

        var cell = (await _fixture.Preview()).Value.Cells.Single();

        cell.Count.Should().Be(3);
        cell.Serials.Select(serial => serial.Number).Should().Equal("SN-B", "SN-C", "SN-A", "SN-E", "SN-D");
        cell.Serials.Where(serial => serial.Proposed).Select(serial => serial.SerialNumberId)
            .Should().Equal(withoutJournal.Id.Value, oldest.Id.Value, middle.Id.Value);
        cell.Serials[0].LastMovementAt.Should().BeNull();
        cell.Serials[1].LastMovementAt.Should().Be(at);

        var result = await _fixture.AlignProposal();

        result.IsSuccess.Should().BeTrue(Messages(result));
        new[] { withoutJournal, oldest, middle }.Should().OnlyContain(serial => serial.State == SerialState.Disposed);
        new[] { sameTime, newest }.Should().OnlyContain(serial => serial.State == SerialState.InStock);
    }

    [Fact]
    public async Task Geaenderter_Bestand_seit_der_Vorschau_wird_abgelehnt_und_nichts_gebucht()
    {
        var chair = _fixture.SerialItem("K001", "Stuhl");
        _fixture.Put(_fixture.Bin, chair, 5m);
        _fixture.AddSerials(chair, _fixture.Bin, 3);
        var selection = (await _fixture.Preview()).Value.ToSelection();
        _fixture.Put(_fixture.Bin, chair, 1m);
        var before = _fixture.Snapshot();

        var result = await _fixture.Align(selection);

        result.ShouldFailWithRule(WmsAlignRuleNames.Changed);
        result.Errors[0].Message.Should().Contain("K001 Stuhl in H1-00-R01-01-00").And.Contain("Bestand 6 statt 5");
        _fixture.Snapshot().Should().Equal(before);
        _fixture.Serials.Added.Should().BeEmpty();
        _fixture.Counter.Calls.Should().BeEmpty();
        _fixture.Bookings.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Gewaehlte_Seriennummer_inzwischen_umgelagert_wird_abgelehnt_und_nichts_gebucht()
    {
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, table, 1m);
        var serials = _fixture.AddSerials(table, _fixture.Bin, 4);
        var selection = (await _fixture.Preview()).Value.ToSelection().Single();
        var moved = serials.Single(serial => serial.Id.Value == selection.SerialNumberIds[0]);
        var second = WmsChains.Bin(_fixture.Booking.Structure, _fixture.Chain.Rack, "02-00");
        moved.Apply(new SerialTransition(WmsBookingKind.Relocate, SerialState.InStock, second.Id, 1m, Guid.NewGuid(), null, null, null, null, string.Empty, string.Empty), DateTimeOffset.UtcNow, "Lager");

        // Gleiche Zahl im Fach wie in der Vorschau: eine andere Seriennummer kommt herein.
        _fixture.AddSerials(table, _fixture.Bin, 1);
        var before = _fixture.Snapshot();

        var result = await _fixture.Align([selection]);

        result.ShouldFailWithRule(WmsAlignRuleNames.Changed);
        _fixture.Snapshot().Should().Equal(before);
        _fixture.Bookings.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Auswahl_die_nicht_zur_Vorschau_passt_wird_abgelehnt()
    {
        var chair = _fixture.SerialItem("K001", "Stuhl");
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, chair, 2m);
        _fixture.Put(_fixture.Bin, table, 1m);
        var tables = _fixture.AddSerials(table, _fixture.Bin, 3);
        var selection = (await _fixture.Preview()).Value.ToSelection();
        var create = selection.Single(cell => cell.ItemId == chair);
        var remove = selection.Single(cell => cell.ItemId == table);

        (await _fixture.Align([remove with { SerialNumberIds = remove.SerialNumberIds.Take(1).ToList() }]))
            .ShouldFailWithRule(WmsAlignRuleNames.Selection);
        (await _fixture.Align([create with { SerialNumberIds = [tables[0].Id.Value] }]))
            .ShouldFailWithRule(WmsAlignRuleNames.Selection);
        (await _fixture.Align([create, create])).ShouldFailWithRule(WmsAlignRuleNames.Selection);
        (await _fixture.Align([create], clientId: Guid.Parse("0c000000-0000-4000-8000-0000000000c9"))).ShouldFailWithRule(WmsAlignRuleNames.Selection);
        (await _fixture.Align([])).ShouldFailWithRule(WmsAlignRuleNames.Selection);
        _fixture.Serials.Added.Should().BeEmpty();
        tables.Should().OnlyContain(serial => serial.State == SerialState.InStock);
        _fixture.Bookings.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Negativer_Bestand_zaehlt_als_0_und_wird_gemeldet()
    {
        var table = _fixture.SerialItem("K002", "Tisch");
        var lamp = _fixture.SerialItem("K003", "Lampe");
        // Negativer Bestand entsteht in Helios nicht (StockBalance > 0); die Regel gilt trotzdem (Leser: Bestand ungleich 0).
        _fixture.ExtraStock.Add(new StockFact(table, _fixture.Bin.Id.Value, -2m));
        var serials = _fixture.AddSerials(table, _fixture.Bin, 2);
        _fixture.ExtraStock.Add(new StockFact(lamp, _fixture.Bin.Id.Value, -1m));

        var preview = (await _fixture.Preview()).Value;

        var remove = preview.Cells.Single(cell => cell.ItemId == table);
        remove.Should().Match<SerialAlignCellDto>(cell => cell.Action == SerialAlignAction.Remove && cell.Count == 2 && cell.Rule == WmsAlignRuleNames.NegativeStock);
        var onlyNote = preview.Cells.Single(cell => cell.ItemId == lamp);
        onlyNote.Should().Match<SerialAlignCellDto>(cell => cell.Action == SerialAlignAction.None && cell.Rule == WmsAlignRuleNames.NegativeStock);
        onlyNote.Note.Should().Contain("-1");
        preview.ToSelection().Should().ContainSingle().Which.ItemId.Should().Be(table);

        var result = await _fixture.Align(preview.ToSelection());

        result.IsSuccess.Should().BeTrue(Messages(result));
        serials.Should().OnlyContain(serial => serial.State == SerialState.Disposed);
        result.Value.Issues.Should().ContainSingle(issue => issue.Rule == WmsAlignRuleNames.NegativeStock && issue.IsWarning);
        _fixture.Stock.Balances.Should().BeEmpty();
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Mengenartikel_erscheinen_nie()
    {
        var screws = _fixture.QuantityItem("M001", "Schrauben");
        _fixture.Put(_fixture.Bin, screws, 250m);
        var chair = _fixture.SerialItem("K001", "Stuhl");
        _fixture.AddSerials(chair, _fixture.Bin, 1);

        var deviations = await new ListSerialStockDeviationsHandler(_fixture.Reader, _fixture.Codes, _fixture.Admin)
            .Handle(new ListSerialStockDeviations(null), CancellationToken.None);
        var preview = (await _fixture.Preview()).Value;

        deviations.Value.Should().ContainSingle().Which.ItemId.Should().Be(chair);
        deviations.Value[0].Difference.Should().Be(1m);
        preview.Cells.Should().ContainSingle().Which.ItemId.Should().Be(chair);
        (await _fixture.Align([preview.ToSelection()[0] with { ItemId = screws }])).ShouldFailWithRule(WmsAlignRuleNames.Selection);
        SerialStockDeviationRules.Compute(
                [new SerialItemFact(screws, AlignFixture.ClientId, "M001", "Schrauben", false)],
                [new StockFact(screws, _fixture.Bin.Id.Value, 250m)],
                [])
            .Should().BeEmpty();
    }

    [Fact]
    public void Plan_Bestand_keine_ganze_Zahl_kein_Fach_und_zu_gross_bleiben_mit_Hinweis()
    {
        var bin = Location(StorageLocationKind.Bin);
        var rack = Location(StorageLocationKind.Rack);

        SerialAlignRules.Plan(3m, 1, bin).Should().Be(new SerialAlignPlan(SerialAlignAction.Create, 2, null, null));
        SerialAlignRules.Plan(1m, 3, bin).Should().Be(new SerialAlignPlan(SerialAlignAction.Remove, 2, null, null));
        SerialAlignRules.Plan(1m, 3, null).Action.Should().Be(SerialAlignAction.Remove, "ausbuchen geht an jedem Ort");
        SerialAlignRules.Plan(2.5m, 1, bin).Should().Match<SerialAlignPlan>(plan => plan.Action == SerialAlignAction.None && plan.Rule == WmsAlignRuleNames.Fraction);
        SerialAlignRules.Plan(3m, 1, rack).Should().Match<SerialAlignPlan>(plan => plan.Action == SerialAlignAction.None && plan.Rule == WmsAlignRuleNames.NoBin);
        SerialAlignRules.Plan(3m, 1, bin with { IsDeleted = true }).Rule.Should().Be(WmsAlignRuleNames.NoBin);
        SerialAlignRules.Plan(3m, 1, null).Rule.Should().Be(WmsAlignRuleNames.NoBin);
        SerialAlignRules.Plan(10_002m, 1, bin).Rule.Should().Be(WmsAlignRuleNames.TooLarge);
        SerialAlignRules.Plan(0m, 10_001, bin).Rule.Should().Be(WmsAlignRuleNames.TooLarge);
        SerialAlignRules.Plan(-0.5m, 0, bin).Should().Match<SerialAlignPlan>(plan => plan.Action == SerialAlignAction.None && plan.Rule == WmsAlignRuleNames.NegativeStock);
    }

    [Fact]
    public async Task Hoechstens_2000_Abweichungen_je_Aufruf_mit_Warnung()
    {
        for (var index = 0; index < WmsAlignLimits.MaxDeviationsPerCall + 1; index++)
        {
            var item = _fixture.SerialItem($"K{index:D5}", "Zelt");
            _fixture.Put(_fixture.Bin, item, 1m);
        }

        var preview = (await _fixture.Preview()).Value;

        preview.Cells.Should().HaveCount(WmsAlignLimits.MaxDeviationsPerCall);
        preview.Cells[^1].ItemNumber.Should().Be("K01999", "die ersten 2'000 nach Artikelnummer");
        preview.Remaining.Should().Be(1);
        preview.Issues.Should().ContainSingle().Which.Should().Match<WmsBookingIssue>(issue =>
            issue.Rule == WmsRuleNames.AlignMoreRemaining && issue.IsWarning && issue.Message.Contains("Es bleiben 1 Abweichungen"));
        new AlignSerialStockValidator().Validate(new AlignSerialStock(null, _fixture.BookingId, Enumerable.Repeat(preview.ToSelection()[0], 2_001).ToList()))
            .IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Hoechstens_10000_Seriennummern_je_Aufruf()
    {
        var chair = _fixture.SerialItem("K001", "Stuhl");
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, chair, 6_000m);
        _fixture.Put(_fixture.Bin, table, 6_000m);

        var preview = (await _fixture.Preview()).Value;

        preview.Cells.Should().ContainSingle().Which.ItemId.Should().Be(chair);
        preview.Remaining.Should().Be(1);
        preview.Issues.Should().ContainSingle(issue => issue.Rule == WmsRuleNames.AlignMoreRemaining);
    }

    [Fact]
    public async Task Dieselbe_BookingId_liefert_das_gespeicherte_Ergebnis_WR40()
    {
        var chair = _fixture.SerialItem("K001", "Stuhl");
        _fixture.Put(_fixture.Bin, chair, 2m);
        var selection = (await _fixture.Preview()).Value.ToSelection();

        var first = await _fixture.Align(selection);
        var second = await _fixture.Align(selection);

        first.IsSuccess.Should().BeTrue(Messages(first));
        second.Value.WasRepeated.Should().BeTrue();
        second.Value.Created.Should().Equal(first.Value.Created);
        _fixture.Serials.Added.Should().HaveCount(2);
        _fixture.Counter.Calls.Should().ContainSingle();
        _fixture.Bookings.All.Should().ContainSingle();

        var other = WmsBooking.Record(Guid.NewGuid(), Guid.NewGuid(), WmsBookingKind.Store, null, null, null, 1, DateTimeOffset.UtcNow, 0, "{}");
        _fixture.Bookings.Add(other);
        (await _fixture.Align(selection, bookingId: other.BookingId)).ShouldFailWithRule(WmsBookingRuleNames.BookingIdUsed);
    }

    [Fact]
    public async Task Vorgang_Art_9_Herkunft_1_ohne_Bewegungen_nennt_jede_Seriennummer()
    {
        var chair = _fixture.SerialItem("K001", "Stuhl");
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, chair, 1m);
        var removed = _fixture.AddSerials(table, _fixture.Bin, 1)[0];

        var result = await _fixture.AlignProposal(clientId: AlignFixture.ClientId);

        result.IsSuccess.Should().BeTrue(Messages(result));
        var booking = _fixture.Bookings.All.Should().ContainSingle().Subject;
        booking.Kind.Should().Be(WmsBookingKind.AlignStock);
        booking.Origin.Should().Be(WmsBookingEngine.OriginMask);
        booking.ClientId.Should().Be(WmsClientId.From(AlignFixture.ClientId));
        booking.LineCount.Should().Be(2);
        var record = WmsBookingRecord.TryParse(booking.ResultJson)!;
        record.MovementIds.Should().BeEmpty();
        record.StockBookingId.Should().BeNull();
        record.Lines.Should().OnlyContain(line => line.Text == WmsAlignLimits.Text && line.Quantity == 1m && line.SerialNumberId != null);
        record.Lines.Should().ContainSingle(line => line.SerialNumberId == removed.Id.Value && line.SourceLocationId == _fixture.Bin.Id.Value && line.TargetLocationId == null);
        record.Lines.Should().ContainSingle(line => line.ItemId == chair && line.TargetLocationId == _fixture.Bin.Id.Value && line.SerialNumber == "00000007-00000001");
        WmsBookingTexts.For(WmsBookingKind.AlignStock).Should().Be("Angleichung an Bestand");
        SerialAlignResult.Repeated(_fixture.BookingId, record).Should().BeEquivalentTo(result.Value with { WasRepeated = true });
    }

    [Fact]
    public async Task Belegte_Nummer_des_Nummernkreises_wird_uebersprungen()
    {
        var chair = _fixture.SerialItem("K001", "Stuhl");
        _fixture.Put(_fixture.Bin, chair, 2m);
        _fixture.Moved(chair, "00000007-00000001", null, state: SerialState.Disposed);

        var result = await _fixture.AlignProposal();

        result.Value.Created.Select(serial => serial.Number).Should().Equal("00000007-00000002", "00000007-00000003");
    }

    [Fact]
    public async Task Ohne_Administrator_abgelehnt_und_nichts_gebucht()
    {
        var chair = _fixture.SerialItem("K001", "Stuhl");
        _fixture.Put(_fixture.Bin, chair, 2m);
        var selection = (await _fixture.Preview()).Value.ToSelection();
        var editor = _fixture.Booking.Structure.Editor(StructureFixture.DepartmentA);

        (await _fixture.Preview(user: editor)).ShouldFailWith<ForbiddenError>();
        (await _fixture.Align(selection, user: editor)).ShouldFailWith<ForbiddenError>();
        (await new ListSerialStockDeviationsHandler(_fixture.Reader, _fixture.Codes, editor)
            .Handle(new ListSerialStockDeviations(null), CancellationToken.None)).ShouldFailWith<ForbiddenError>();
        _fixture.Serials.Added.Should().BeEmpty();
        _fixture.Bookings.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Leser_wird_in_Bloecken_zu_500_gefragt()
    {
        for (var index = 0; index < 600; index++)
        {
            var item = _fixture.SerialItem($"K{index:D4}", "Zelt");
            _fixture.AddSerials(item, _fixture.Bin, 1);
        }

        var result = await _fixture.AlignProposal();

        result.IsSuccess.Should().BeTrue(Messages(result));
        result.Value.Removed.Should().HaveCount(600);
        _fixture.AlignReader.MaxPerCall.Should().BeLessThanOrEqualTo(500);
    }

    /// <summary>
    /// Nachprüfung WN, offen 1: Drei Fächer mit Bestand 5'001 und je 5'000 Seriennummern. Die Vorschau zählt 3 neue
    /// Seriennummern und schlägt alle drei Fächer vor; die Ausführung liest von ihnen nur die Zahl (keine Seriennummer)
    /// und führt den Vorschlag aus, statt an 15'000 vorhandenen Seriennummern zu scheitern.
    /// </summary>
    [Fact]
    public async Task Vorschlag_mit_vielen_vorhandenen_Seriennummern_in_Faechern_zum_Anlegen_ist_ausfuehrbar()
    {
        var bins = new[]
        {
            _fixture.Bin,
            WmsChains.Bin(_fixture.Booking.Structure, _fixture.Chain.Rack, "02-00"),
            WmsChains.Bin(_fixture.Booking.Structure, _fixture.Chain.Rack, "03-00"),
        };
        var chair = _fixture.SerialItem("K001", "Stuhl");
        foreach (var bin in bins)
        {
            _fixture.Put(bin, chair, 5_001m);
            _fixture.AddSerials(chair, bin, 5_000);
        }

        var preview = (await _fixture.Preview()).Value;

        preview.Cells.Should().HaveCount(3).And.OnlyContain(cell => cell.Action == SerialAlignAction.Create && cell.Count == 1);
        preview.Remaining.Should().Be(0);
        preview.Issues.Should().BeEmpty();

        var result = await _fixture.Align(preview.ToSelection());

        result.IsSuccess.Should().BeTrue(Messages(result));
        result.Value.Created.Should().HaveCount(3);
        result.Value.Created.Select(serial => serial.LocationId).Should().BeEquivalentTo(bins.Select(bin => bin.Id.Value));
        _fixture.AlignReader.CandidateRows.Should().Be(0, "von Fächern zum Anlegen liest die Ausführung nur die Zahl");
        (await _fixture.Deviations()).Should().BeEmpty();
    }

    /// <summary>
    /// Nachprüfung WN, offen 1: Die Ausführung zählt die Grenze wie die Vorschau (neue plus alle Seriennummern der Fächer
    /// zum Ausbuchen). Die Vorschau nimmt von zwei Fächern mit je 6'000 Seriennummern nur das erste; eine von Hand um das
    /// zweite ergänzte Auswahl lehnt die Ausführung ab, ohne etwas zu buchen.
    /// </summary>
    [Fact]
    public async Task Ausfuehrung_zaehlt_die_Grenze_wie_die_Vorschau()
    {
        var second = WmsChains.Bin(_fixture.Booking.Structure, _fixture.Chain.Rack, "02-00");
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, table, 5_999m);
        _fixture.AddSerials(table, _fixture.Bin, 6_000);
        _fixture.Put(second, table, 5_999m);
        var inSecond = _fixture.AddSerials(table, second, 6_000);

        var preview = (await _fixture.Preview()).Value;

        var taken = preview.Cells.Should().ContainSingle().Subject;
        taken.LocationId.Should().Be(_fixture.Bin.Id.Value);
        preview.Remaining.Should().Be(1);
        var handMade = new SerialAlignCellInput(table, second.Id.Value, 5_999m, 6_000, [inSecond[0].Id.Value]);

        var result = await _fixture.Align([.. preview.ToSelection(), handMade]);

        result.ShouldFailWithRule(WmsAlignRuleNames.Selection);
        result.Errors[0].Message.Should().Contain("12000").And.Contain("10000");
        _fixture.Serials.All.Should().OnlyContain(serial => serial.State == SerialState.InStock);
        _fixture.Bookings.All.Should().BeEmpty();
        (await _fixture.AlignProposal()).IsSuccess.Should().BeTrue("der Vorschlag allein bleibt ausführbar");
    }

    /// <summary>
    /// Nachprüfung WN, offen 2: Ändern sich die Seriennummern eines Fachs zwischen der Liste und dem Lesen der Kandidaten,
    /// stellt die Vorschau das Fach zurück (keine unvollständige Kandidatenliste, kein Vorschlag, der an
    /// <c>wms.align.selection</c> scheitert) und warnt; die übrigen Fächer bleiben ausführbar, die nächste Vorschau nimmt
    /// das Fach mit dem neuen Stand.
    /// </summary>
    [Fact]
    public async Task Vorschau_stellt_ein_Fach_zurueck_dessen_Seriennummern_sich_waehrend_des_Lesens_aendern()
    {
        var second = WmsChains.Bin(_fixture.Booking.Structure, _fixture.Chain.Rack, "02-00");
        var chair = _fixture.SerialItem("K001", "Stuhl");
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, chair, 2m);
        _fixture.Put(_fixture.Bin, table, 1m);
        var tables = _fixture.AddSerials(table, _fixture.Bin, 4);
        _fixture.AlignReader.BeforeCandidates = () =>
        {
            _fixture.AlignReader.BeforeCandidates = null;
            tables[0].Apply(new SerialTransition(WmsBookingKind.Relocate, SerialState.InStock, second.Id, 1m, Guid.NewGuid(), null, null, null, null, string.Empty, string.Empty), DateTimeOffset.UtcNow, "Lager");
        };

        var preview = (await _fixture.Preview()).Value;

        preview.Cells.Should().ContainSingle().Which.ItemId.Should().Be(chair);
        preview.Remaining.Should().Be(1);
        preview.Issues.Should().ContainSingle(issue => issue.Rule == WmsRuleNames.AlignMoreRemaining && issue.IsWarning);
        (await _fixture.Align(preview.ToSelection())).IsSuccess.Should().BeTrue();

        var next = (await _fixture.Preview()).Value;

        var remove = next.Cells.Single(cell => cell.ItemId == table && cell.LocationId == _fixture.Bin.Id.Value);
        remove.Should().Match<SerialAlignCellDto>(cell => cell.Action == SerialAlignAction.Remove && cell.SerialCount == 3 && cell.Count == 2);
        remove.Serials.Should().HaveCount(3);
    }

    /// <summary>
    /// Nachprüfung WN, offen 2: Liefert das Lesen der Kandidaten mehr als 10'000 Seriennummern (gekürzt), stellt die
    /// Vorschau die nicht vollständig gelesenen Fächer zurück, statt eine gekürzte Liste vorzuschlagen.
    /// </summary>
    [Fact]
    public async Task Vorschau_gekuerzt_stellt_die_unvollstaendigen_Faecher_zurueck()
    {
        var table = _fixture.SerialItem("K002", "Tisch");
        _fixture.Put(_fixture.Bin, table, 1m);
        _fixture.AddSerials(table, _fixture.Bin, 2);
        _fixture.AlignReader.BeforeCandidates = () =>
        {
            _fixture.AlignReader.BeforeCandidates = null;
            _fixture.AddSerials(table, _fixture.Bin, WmsAlignLimits.MaxSerialsPerCall);
        };

        var preview = (await _fixture.Preview()).Value;

        preview.Cells.Should().BeEmpty();
        preview.ToSelection().Should().BeEmpty();
        preview.Remaining.Should().Be(1);
        preview.Issues.Should().ContainSingle(issue => issue.Rule == WmsRuleNames.AlignMoreRemaining);
    }

    /// <summary>
    /// Nachprüfung WN, offen 3: Die Ausführung liest und ändert nur in der Klammer (Transaktion mit Sperre je Mandant),
    /// auch die Prüfung «schon ausgeführt» (WR-40). Eine zweite Ausführung mit anderer <c>BookingId</c> für dasselbe Fach,
    /// die die Sperre nach der ersten bekommt, liest deren Stand und legt nichts doppelt an.
    /// </summary>
    [Fact]
    public async Task Ausfuehrung_nur_in_der_Klammer_und_die_zweite_legt_nichts_doppelt_an()
    {
        var chair = _fixture.SerialItem("K001", "Stuhl");
        _fixture.Put(_fixture.Bin, chair, 2m);
        var selection = (await _fixture.Preview()).Value.ToSelection();
        var outside = 0;
        _fixture.AlignReader.OnRead = () => outside += _fixture.Guard.Inside ? 0 : 1;

        var first = await _fixture.Align(selection);
        var second = await _fixture.Align(selection, bookingId: Guid.Parse("0c000000-0000-4000-8000-0000000000b2"));

        first.IsSuccess.Should().BeTrue(Messages(first));
        first.Value.Created.Should().HaveCount(2);
        second.ShouldFailWithRule(WmsAlignRuleNames.Changed);
        second.Errors[0].Message.Should().Contain("Seriennummern 2 statt 0");
        outside.Should().Be(0, "jedes Lesen der Ausführung geschieht unter der Sperre");
        _fixture.Guard.Entered.Should().Be(2);
        _fixture.Guard.Failed.Should().Be(1);
        _fixture.Serials.Added.Should().HaveCount(2);
        _fixture.Bookings.All.Should().ContainSingle();

        (await _fixture.Align(selection, user: _fixture.Booking.Structure.Editor(StructureFixture.DepartmentA))).ShouldFailWith<ForbiddenError>();
        _fixture.Guard.Entered.Should().Be(2, "ohne Recht wird die Sperre nicht genommen");
    }

    private static WmsLocationCodeInfo Location(StorageLocationKind kind) =>
        new(Guid.NewGuid(), kind, "F", "F", "H1-00-R01-01-00", "Pfad", null, true, false);

    private static string Messages(ResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}

/// <summary>Aufbau der Angleichung: Lagerorte von LB, Bestand und Seriennummern im Speicher, Nummernkreis im Speicher.</summary>
internal sealed class AlignFixture
{
    public static readonly Guid ClientId = Guid.Parse("0c000000-0000-4000-8000-0000000000c1");

    private readonly Dictionary<Guid, SerialItemFact> _items = [];
    private int _serials;

    public AlignFixture()
    {
        Chain = WmsChains.Coded(Booking.Structure);
        Codes = new FakeLocationCodes(Booking.Structure.Store);
        Reader = new FakeDeviationReader(this);
        AlignReader = new FakeSerialAlignReader(() => _items.Values, StockFacts, () => Serials.All);
        Clients.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(call =>
            (IReadOnlyList<WmsClientInfo>)call.Arg<IReadOnlyCollection<Guid>>().Select(id => DeskFixture.Client(id, "Museum Muster")).ToList());
    }

    public BookingFixture Booking { get; } = new();

    public BookingStock Stock => Booking.Stock;

    public (StorageLocation Warehouse, StorageLocation Floor, StorageLocation Rack, StorageLocation Bin) Chain { get; }

    public StorageLocation Bin => Chain.Bin;

    public FakeLocationCodes Codes { get; }

    public FakeDeviationReader Reader { get; }

    public FakeSerialAlignReader AlignReader { get; }

    public FakeSerialNumbers Serials { get; } = new();

    public FakeWmsBookings Bookings { get; } = new();

    public FakeWmsCounter Counter { get; } = new();

    public FakeAlignGuard Guard { get; } = new();

    public IWmsClientDirectory Clients { get; } = Substitute.For<IWmsClientDirectory>();

    public IReadOnlyCollection<SerialItemFact> ItemFacts => _items.Values;

    /// <summary>Bestand, den <see cref="StockBalance"/> nicht darstellt (negativ).</summary>
    public List<StockFact> ExtraStock { get; } = [];

    /// <summary>Bestand je Zeile wie der Leser (<c>stock_balances</c>) plus <see cref="ExtraStock"/>.</summary>
    public IEnumerable<StockFact> StockFacts() =>
        Stock.Balances.Select(balance => new StockFact(balance.ItemId, balance.LocationId.Value, balance.Quantity)).Concat(ExtraStock);

    public Guid BookingId { get; } = Guid.Parse("0c000000-0000-4000-8000-0000000000b1");

    public ICurrentUser Admin => Booking.Structure.Administrator(StructureFixture.DepartmentA);

    public Guid SerialItem(string number, string name)
    {
        var id = Guid.NewGuid();
        _items[id] = new SerialItemFact(id, ClientId, number, name, true);
        return id;
    }

    public Guid QuantityItem(string number, string name)
    {
        var id = Guid.NewGuid();
        _items[id] = new SerialItemFact(id, ClientId, number, name, false);
        return id;
    }

    public void Put(StorageLocation location, Guid itemId, decimal quantity) => Stock.Put(location, itemId, quantity);

    /// <summary>Seriennummern an Lager aus der Übernahme (ohne Journal).</summary>
    public IReadOnlyList<SerialNumber> AddSerials(Guid itemId, StorageLocation bin, int count)
    {
        var result = new List<SerialNumber>();
        for (var index = 0; index < count; index++)
        {
            _serials++;
            result.Add(Imported(itemId, $"SN{_serials:D6}", SerialState.InStock, bin));
        }

        return result;
    }

    /// <summary>Seriennummer im Fach; mit Zeitpunkt zuletzt dort eingelagert (eine Journalzeile), sonst ohne Journal.</summary>
    public SerialNumber Moved(Guid itemId, string number, DateTimeOffset? at, SerialState state = SerialState.InStock)
    {
        if (at is not { } movedAt)
        {
            return Imported(itemId, number, state, state is SerialState.InStock or SerialState.InStockReturned ? Bin : null);
        }

        var serial = Imported(itemId, number, SerialState.Captured, null);
        serial.Apply(new SerialTransition(WmsBookingKind.Store, SerialState.InStock, Bin.Id, 1m, Guid.NewGuid(), null, null, null, null, string.Empty, string.Empty), movedAt, "Lager");
        return serial;
    }

    /// <summary>Zustand, Fach und Zahl der Journalzeilen jeder Seriennummer.</summary>
    public IReadOnlyList<string> Snapshot() =>
        Serials.All.Select(serial => $"{serial.Number}:{serial.State}:{serial.LocationId?.Value}:{serial.JournalEntries.Count}").ToList();

    public Task<Result<SerialAlignPreviewDto>> Preview(Guid? clientId = null, ICurrentUser? user = null) =>
        new PreviewSerialStockAlignmentHandler(Reader, Codes, AlignReader, user ?? Admin)
            .Handle(new PreviewSerialStockAlignment(clientId), CancellationToken.None);

    public Task<Result<SerialAlignResult>> Align(
        IReadOnlyList<SerialAlignCellInput> cells,
        Guid? clientId = null,
        ICurrentUser? user = null,
        Guid? bookingId = null) =>
        new AlignSerialStockHandler(AlignReader, Codes, Serials, Counter, Clients, Bookings, Guard, user ?? Admin, Booking.Clock)
            .Handle(new AlignSerialStock(clientId, bookingId ?? BookingId, cells), CancellationToken.None);

    /// <summary>Vorschau, dann genau ihr Vorschlag.</summary>
    public async Task<Result<SerialAlignResult>> AlignProposal(Guid? clientId = null)
    {
        var preview = await Preview(clientId);
        preview.IsSuccess.Should().BeTrue();
        return await Align(preview.Value.ToSelection(), clientId);
    }

    public Task<IReadOnlyList<SerialStockDeviationRow>> Deviations() => Reader.ListAsync(null, 10_000, CancellationToken.None);

    private SerialNumber Imported(Guid itemId, string number, SerialState state, StorageLocation? bin)
    {
        var serial = SerialNumber.Import(
            SerialNumberId.New(),
            new SerialImportData(DataOrigin.Wms, SerialKind.Serial, number, itemId, WmsClientId.From(ClientId), state, bin?.Id, null, null, false, null));
        Serials.All.Add(serial);
        return serial;
    }
}

/// <summary>Abweichungen nach <see cref="SerialStockDeviationRules"/> aus dem Bestand und den Seriennummern im Speicher.</summary>
internal sealed class FakeDeviationReader(AlignFixture fixture) : IWmsSerialDeviationReader
{
    public Task<IReadOnlyList<SerialStockDeviationRow>> ListAsync(Guid? clientId, int maxRows, CancellationToken cancellationToken)
    {
        var items = fixture.ItemFacts.Where(item => clientId is null || item.ClientId == clientId).ToList();
        var counts = fixture.Serials.All
            .Where(serial => serial.Origin == DataOrigin.Wms && serial.Kind == SerialKind.Serial && serial.IsInStock && serial.LocationId is not null)
            .GroupBy(serial => (serial.ItemId, serial.LocationId!.Value.Value))
            .Select(group => new SerialCountFact(group.Key.ItemId, group.Key.Value, group.Count()));
        var stock = fixture.StockFacts();
        var rows = SerialStockDeviationRules.Compute(items, stock, counts);
        return Task.FromResult<IReadOnlyList<SerialStockDeviationRow>>(rows.Take(maxRows + 1).ToList());
    }
}
