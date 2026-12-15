using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Tests.Bookings;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Domain.Exceptions;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Bookings.WmsBookingFixture;

namespace Helios.Modules.Warehouse.Tests.Wms.Bookings;

/// <summary>Buchungsdienst (Entwurf «WMS-Kern» 5, 8.6) mit dem echten Buchungsweg von LB.</summary>
public sealed class WmsBookingEngineTests
{
    // ---- Einlagern, Vorgang, alles oder nichts -----------------------------------------------------

    [Fact]
    public async Task Store_puts_serials_in_stock_with_one_movement_per_item_and_bin()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Bildschirm", serials: true);
        var first = fixture.Serial("SN-001", item);
        var second = fixture.Serial("SN-002", item);

        var result = (await fixture.Book(WmsBookingKind.Store, SerialLine(1, "SN-001", target: bin), SerialLine(2, " SN-002 ", target: bin))).ShouldApply();

        result.SerialCount.Should().Be(2);
        result.Quantity.Should().Be(2m);
        result.MovementIds.Should().ContainSingle("F-WK-08: eine Bewegung je Artikel und Fach");
        fixture.QuantityAt(bin, item).Should().Be(2m);
        fixture.Stock.Movements.Should().ContainSingle().Which.Quantity.Should().Be(2m);
        first.State.Should().Be(SerialState.InStock);
        first.LocationId.Should().Be(bin.Id);
        second.State.Should().Be(SerialState.InStock);
        first.JournalEntries.Should().ContainSingle().Which.Remarks.Should().Be("Einlagerung");
        fixture.Bookings.All.Should().ContainSingle().Which.StockBookingId.Should().Be(result.BookingId);
        fixture.Lb.Session.Discards.Should().Be(0);
    }

    [Fact]
    public async Task The_same_booking_twice_returns_the_stored_result_without_changes()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Bildschirm", serials: true);
        fixture.Serial("SN-001", item);
        var input = Input(SerialLine(1, "SN-001", target: bin));

        var first = (await fixture.Book(WmsBookingKind.Store, input)).ShouldApply();
        var again = (await fixture.Book(WmsBookingKind.Store, input)).ShouldApply();

        again.WasRepeated.Should().BeTrue();
        again.SerialCount.Should().Be(first.SerialCount);
        again.MovementIds.Should().Equal(first.MovementIds);
        fixture.Stock.Movements.Should().ContainSingle();
        fixture.Bookings.All.Should().ContainSingle();
    }

    [Fact]
    public async Task One_wrong_line_books_nothing_and_the_booking_id_stays_usable()
    {
        // F-WK-02: das Original verwarf fehlerhafte Zeilen still und buchte den Rest.
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Bildschirm", serials: true);
        var good = fixture.Serial("SN-001", item);
        fixture.Serial("SN-002", item, SerialState.InStock, bin);
        fixture.Put(bin, item, 1m);
        var refused = Input(SerialLine(1, "SN-001", target: bin), SerialLine(2, "SN-002", target: bin));

        var issues = (await fixture.Book(WmsBookingKind.Store, refused)).ShouldRefuse(WmsRuleNames.SerialState);

        issues.Should().ContainSingle().Which.Message.Should().Contain("Zeile 2").And.Contain("SN-002").And.Contain("eingelagert");
        good.State.Should().Be(SerialState.Captured);
        good.JournalEntries.Should().BeEmpty();
        fixture.QuantityAt(bin, item).Should().Be(1m);
        fixture.Bookings.All.Should().BeEmpty();

        var corrected = refused with { Lines = [SerialLine(1, "SN-001", target: bin)] };
        (await fixture.Book(WmsBookingKind.Store, corrected)).ShouldApply().WasRepeated.Should().BeFalse();
        fixture.QuantityAt(bin, item).Should().Be(2m);
    }

    [Fact]
    public async Task Unknown_or_missing_target_is_refused_instead_of_stock_without_bin()
    {
        // F-WK-03, F-WK-04: das Original legte Bestand ohne Fach an.
        var fixture = new WmsBookingFixture();
        var item = fixture.Item("Kabel");
        var line = new WmsBookingLineInput(1, null, item, null, 3m, null, null, "Z-9-9-9", null, null);

        (await fixture.Book(WmsBookingKind.Store, line)).ShouldRefuse(WmsRuleNames.LocationUnknown);
        (await fixture.Book(WmsBookingKind.Store, QuantityLine(1, item, 3m))).ShouldRefuse(WmsRuleNames.TargetRequired);
        fixture.Stock.Balances.Should().BeEmpty();
    }

    [Fact]
    public async Task Target_by_code_and_rack_as_target()
    {
        var fixture = new WmsBookingFixture();
        var chain = fixture.Lb.Structure.Chain("Basel", StructureFixture.DepartmentA);
        var item = fixture.Item("Kabel");
        fixture.Codes.Codes["BS-EG-R1-F1"] = new WmsBinRef("BS-EG-R1-F1", chain.Bin.Id, null);

        var byCode = new WmsBookingLineInput(1, null, item, null, 3m, null, null, "BS-EG-R1-F1", null, null);
        (await fixture.Book(WmsBookingKind.Store, byCode)).ShouldApply();
        fixture.QuantityAt(chain.Bin, item).Should().Be(3m);

        (await fixture.Book(WmsBookingKind.Store, QuantityLine(1, item, 1m, target: chain.Rack))).ShouldRefuse(WmsRuleNames.LocationNotBin);
    }

    [Fact]
    public async Task Refusal_of_the_booking_path_changes_nothing_of_its_own()
    {
        // Ein Kundenartikel, den der Katalog des Buchungswegs nicht kennt: LB lehnt ab, der Dienst ändert nichts.
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = Guid.NewGuid();
        fixture.Items.Items[item] = Summary(item, ClientId, "K999", "Fremd", true, false);
        var serial = fixture.Serial("SN-001", item);

        var result = await fixture.Book(WmsBookingKind.Store, SerialLine(1, "SN-001", target: bin));

        result.IsSuccess.Should().BeTrue();
        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().NotBeEmpty().And.OnlyContain(issue => issue.LineNumber == 1 && !issue.IsWarning);
        serial.State.Should().Be(SerialState.Captured);
        serial.JournalEntries.Should().BeEmpty();
        fixture.Bookings.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Booking_id_of_another_stock_booking_is_refused()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var other = fixture.Lb.Item("Artikel");
        var bookingId = Guid.NewGuid();
        (await fixture.Lb.BookWith(bookingId, BookingMode.Store, false, true, BookingFixture.Line(1, other, 1m, target: bin))).ShouldBook();
        var item = fixture.Item("Bildschirm", serials: true);
        var serial = fixture.Serial("SN-001", item);

        var result = await fixture.Book(WmsBookingKind.Store, new WmsBookingInput(bookingId, ClientId, [SerialLine(1, "SN-001", target: bin)], WmsBookingEngine.OriginDevice));

        result.ShouldFailWithRule(WmsBookingRuleNames.BookingIdUsed);
        serial.State.Should().Be(SerialState.Captured);
    }

    [Fact]
    public async Task Request_errors_fail_before_reading()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();

        (await fixture.Engine().BookAsync(WmsBookingKind.AlignStock, Input(SerialLine(1, "X", target: bin)), null, null, CancellationToken.None))
            .ShouldFailWithRule(WmsBookingRuleNames.KindNotSupported);
        (await fixture.Book(WmsBookingKind.IssueForOrder, SerialLine(1, "X", source: bin)))
            .ShouldFailWithRule(WmsRuleNames.OrderRequired);
        (await fixture.Book(WmsBookingKind.Store, Input(SerialLine(1, "X", target: bin)), Context(WmsDirection.Receipt)))
            .ShouldFailWithRule(WmsRuleNames.OrderRequired);
        (await fixture.Book(WmsBookingKind.IssueForOrder, Input(SerialLine(1, "X", source: bin)), Context(WmsDirection.Receipt)))
            .ShouldFailWithRule(WmsRuleNames.OrderRequired);
    }

    [Fact]
    public async Task Too_many_lines_per_item_and_bin_are_refused()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var lines = Enumerable.Range(1, 201).Select(number => QuantityLine(number, fixture.Item($"Teil {number}"), 1m, target: bin)).ToArray();

        (await fixture.Book(WmsBookingKind.Store, lines)).ShouldRefuse(WmsBookingRuleNames.TooManyStockLines);
        fixture.Stock.Balances.Should().BeEmpty();
    }

    // ---- Seriennummern und Artikel -----------------------------------------------------------------

    [Fact]
    public async Task Item_rules_per_line()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var serialItem = fixture.Item("Bildschirm", serials: true);
        var foreign = fixture.Item("Fremd", client: OtherClientId);
        fixture.Serial("SN-001", serialItem);

        (await fixture.Book(WmsBookingKind.Store, QuantityLine(1, serialItem, 2m, target: bin)))
            .ShouldRefuse(WmsBookingRuleNames.SerialRequired);
        (await fixture.Book(WmsBookingKind.Store, QuantityLine(1, foreign, 2m, target: bin)))
            .ShouldRefuse(WmsRuleNames.SerialWrongClient);
        (await fixture.Book(WmsBookingKind.Store, SerialLine(1, "SN-001", target: bin), SerialLine(2, "SN-001", target: bin)))
            .ShouldRefuse(WmsBookingRuleNames.SerialDuplicate);
        (await fixture.Book(WmsBookingKind.Store, SerialLine(1, "SN-404", target: bin)))
            .ShouldRefuse(WmsRuleNames.SerialUnknown);
        (await fixture.Book(WmsBookingKind.Store, SerialLine(1, "SN 001", target: bin)))
            .ShouldRefuse(WmsRuleNames.SerialNumberSpace);
        (await fixture.Book(WmsBookingKind.Store, SerialLine(1, "SN-001", target: bin, itemId: foreign)))
            .ShouldRefuse(WmsRuleNames.SerialWrongItem);
        (await fixture.Book(WmsBookingKind.Store, new WmsBookingLineInput(1, null, null, null, 1m, null, null, null, bin.Id.Value, null)))
            .ShouldRefuse(WmsBookingRuleNames.LineEmpty);
        (await fixture.Book(WmsBookingKind.Store, QuantityLine(1, fixture.Item("Kabel"), 0.001m, target: bin)))
            .ShouldRefuse(WmsRuleNames.QuantityInvalid);
    }

    [Fact]
    public async Task Register_is_line_wise_and_writes_the_journal()
    {
        var fixture = new WmsBookingFixture();
        var item = fixture.Item("Bildschirm", serials: true);
        fixture.Serial("SN-OLD", item);
        var input = new WmsBookingInput(
            Guid.NewGuid(),
            ClientId,
            [SerialLine(1, "SN-NEW-1", itemId: item), SerialLine(2, "SN-OLD", itemId: item), SerialLine(3, "SN-NEW-2", itemId: item)],
            WmsBookingEngine.OriginMask);

        var result = (await fixture.Book(WmsBookingKind.Register, input)).ShouldApply();

        result.SerialCount.Should().Be(2);
        result.MovementIds.Should().BeEmpty();
        result.Issues.Should().ContainSingle().Which.Should().Match<WmsBookingIssue>(issue => issue.Rule == WmsRuleNames.SerialExists && issue.LineNumber == 2 && issue.IsWarning);
        fixture.Serials.Added.Select(serial => serial.Number).Should().Equal("SN-NEW-1", "SN-NEW-2");
        fixture.Serials.Added.Should().OnlyContain(serial => serial.State == SerialState.Captured && serial.JournalEntries.Count == 1);
        fixture.Serials.Added[0].JournalEntries[0].Move.Should().Be(SerialMove.Captured);
        fixture.Stock.Movements.Should().BeEmpty();
        fixture.Bookings.All.Should().ContainSingle().Which.StockBookingId.Should().BeNull();
    }

    [Fact]
    public async Task Register_without_a_valid_line_changes_nothing()
    {
        var fixture = new WmsBookingFixture();
        var item = fixture.Item("Kabel");

        (await fixture.Book(WmsBookingKind.Register, SerialLine(1, "SN-NEW", itemId: item)))
            .ShouldRefuse(WmsRuleNames.SerialItemRequired);
        fixture.Serials.Added.Should().BeEmpty();
        fixture.Bookings.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Store_registers_missing_serials_when_asked()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Bildschirm", serials: true);
        var input = new WmsBookingInput(Guid.NewGuid(), ClientId, [SerialLine(1, "SN-NEW", target: bin, itemId: item)], WmsBookingEngine.OriginMask, RegisterMissingSerials: true);

        (await fixture.Book(WmsBookingKind.Store, input)).ShouldApply();

        var serial = fixture.Serials.Added.Should().ContainSingle().Subject;
        serial.State.Should().Be(SerialState.InStock);
        serial.LocationId.Should().Be(bin.Id);
        serial.JournalEntries.Select(entry => entry.Move).Should().Equal(SerialMove.Captured, SerialMove.Inbound);
        fixture.QuantityAt(bin, item).Should().Be(1m);
    }

    [Fact]
    public async Task Store_from_disposed_warns_and_from_in_transit_closes_the_relocation()
    {
        // F-WK-30: das Original liess «unterwegs» offen und gab zu «entsorgt» keinen Hinweis.
        var fixture = new WmsBookingFixture();
        var from = fixture.Bin("Zürich");
        var bin = fixture.Bin("Basel");
        var item = fixture.Item("Bildschirm", serials: true);
        fixture.Serial("SN-OUT", item, SerialState.Disposed);
        var moving = fixture.Serial("SN-MOV", item, SerialState.InTransit);
        var relocation = WmsRelocation.Start(WmsRelocationId.New(), Guid.NewGuid(), item, moving.Id, 1m, from.Id, fixture.Lb.Clock.UtcNow.AddDays(-3), null);
        fixture.Relocations.Add(relocation);

        var result = (await fixture.Book(WmsBookingKind.Store, SerialLine(1, "SN-OUT", target: bin), SerialLine(2, "SN-MOV", target: bin))).ShouldApply();

        result.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsRuleNames.SerialWasDisposed);
        relocation.State.Should().Be(WmsRelocationState.Closed);
        relocation.InBookingId.Should().Be(result.BookingId);
        moving.State.Should().Be(SerialState.InStock);
    }

    // ---- Entsorgen, Quelle, Bestand ----------------------------------------------------------------

    [Fact]
    public async Task Dispose_takes_serial_from_its_bin()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Bildschirm", serials: true);
        var serial = fixture.Serial("SN-001", item, SerialState.InStock, bin);
        fixture.Put(bin, item, 1m);

        (await fixture.Book(WmsBookingKind.Dispose, SerialLine(1, "SN-001"))).ShouldApply();

        serial.State.Should().Be(SerialState.Disposed);
        serial.LocationId.Should().BeNull();
        serial.JournalEntries.Should().ContainSingle().Which.LocationId.Should().Be(bin.Id);
        fixture.QuantityAt(bin, item).Should().Be(0m);
    }

    [Fact]
    public async Task Serial_must_lie_at_the_given_source()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin("Zürich");
        var other = fixture.Bin("Basel");
        var item = fixture.Item("Bildschirm", serials: true);
        fixture.Serial("SN-001", item, SerialState.InStock, bin);
        fixture.Put(bin, item, 1m);

        (await fixture.Book(WmsBookingKind.Dispose, SerialLine(1, "SN-001", source: other))).ShouldRefuse(WmsRuleNames.SerialNotAtSource);
    }

    [Fact]
    public async Task Serial_stock_below_serials_is_refused_not_aligned()
    {
        // F-WK-07: Bestand und Seriennummern weichen ab → Fehler statt stiller Angleichung.
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Bildschirm", serials: true);
        fixture.Serial("SN-001", item, SerialState.InStock, bin);
        fixture.Serial("SN-002", item, SerialState.InStock, bin);
        fixture.Put(bin, item, 1m);

        var issues = (await fixture.Book(WmsBookingKind.Dispose, SerialLine(1, "SN-001"), SerialLine(2, "SN-002"))).ShouldRefuse(WmsRuleNames.StockInsufficient);

        issues.Should().ContainSingle().Which.Message.Should().Contain("weichen ab");
    }

    [Fact]
    public async Task Serial_in_stock_without_bin_changes_state_with_warning_but_cannot_be_relocated()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Bildschirm", serials: true);
        var serial = fixture.Serial("SN-001", item, SerialState.InStock);
        fixture.Serial("SN-002", item, SerialState.InStock);

        (await fixture.Book(WmsBookingKind.Relocate, SerialLine(1, "SN-002", target: bin))).ShouldRefuse(WmsRuleNames.SerialLocationRequired);

        var result = (await fixture.Book(WmsBookingKind.Dispose, SerialLine(1, "SN-001"))).ShouldApply();
        result.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsRuleNames.SerialLocationRequired);
        result.MovementIds.Should().BeEmpty();
        serial.State.Should().Be(SerialState.Disposed);
    }

    [Fact]
    public async Task Quantity_source_is_the_only_bin_with_stock_otherwise_required()
    {
        // F-WK-05, F-WK-06: das Original nahm irgendein Fach und prüfte den Bestand nicht.
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin("Zürich");
        var other = fixture.Bin("Basel");
        var single = fixture.Item("Kabel");
        var spread = fixture.Item("Stecker");
        fixture.Put(bin, single, 5m);
        fixture.Put(bin, spread, 5m);
        fixture.Put(other, spread, 5m);

        (await fixture.Book(WmsBookingKind.Dispose, QuantityLine(1, single, 2m))).ShouldApply();
        fixture.QuantityAt(bin, single).Should().Be(3m);

        (await fixture.Book(WmsBookingKind.Dispose, QuantityLine(1, spread, 2m))).ShouldRefuse(WmsRuleNames.SourceRequired);
        (await fixture.Book(WmsBookingKind.Dispose, QuantityLine(1, single, 2m, source: bin), QuantityLine(2, single, 2m, source: bin)))
            .ShouldRefuse(WmsRuleNames.StockInsufficient);
        fixture.QuantityAt(bin, single).Should().Be(3m);
    }

    [Fact]
    public async Task Quantity_lines_write_the_journal_of_the_item_code_with_the_quantity()
    {
        // F-WK-09: das Original schrieb Mengenartikel ohne Menge ins Journal.
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Kabel");
        var code = fixture.ItemCode("KABEL-01", item);

        (await fixture.Book(WmsBookingKind.Store, QuantityLine(1, item, 4m, target: bin))).ShouldApply();
        var byCode = new WmsBookingLineInput(1, "KABEL-01", null, null, 2.5m, null, null, null, bin.Id.Value, null, "Nachlieferung");
        (await fixture.Book(WmsBookingKind.Store, byCode)).ShouldApply();

        code.JournalEntries.Select(entry => entry.Quantity).Should().Equal(4m, 2.5m);
        code.JournalEntries[1].Remarks.Should().Be("Nachlieferung");
        code.State.Should().Be(SerialState.Captured);
        fixture.QuantityAt(bin, item).Should().Be(6.5m);
        fixture.Stock.Movements[1].Text.Should().Be("Nachlieferung");
    }

    [Fact]
    public async Task Quantity_item_without_code_gets_one_in_the_same_booking_and_its_journal_line()
    {
        // Nachprüfung W5: in Helios neu angelegte Mengenartikel haben keinen Artikelcode; ohne ihn schrieb die Buchung
        // keine Journalzeile (F-WK-09, WR-91, WR-96 galten nur für übernommene Artikel).
        var fixture = new WmsBookingFixture();
        var from = fixture.Bin("Zürich");
        var to = fixture.Bin("Basel");
        var item = fixture.Item("Kabel");
        var number = fixture.Items.Items[item].Number;

        (await fixture.Book(WmsBookingKind.Store, QuantityLine(1, item, 4m, target: from), QuantityLine(2, item, 1m, target: from))).ShouldApply();

        var code = fixture.Serials.Added.Should().ContainSingle("genau ein Artikelcode je Mengenartikel (WR-24)").Subject;
        code.Kind.Should().Be(SerialKind.ItemCode);
        code.Origin.Should().Be(DataOrigin.Wms);
        code.Number.Should().Be(number);
        code.ItemId.Should().Be(item);
        code.ClientId!.Value.Value.Should().Be(ClientId);
        code.JournalEntries.Select(entry => entry.Quantity).Should().Equal(4m, 1m);
        code.JournalEntries.Should().OnlyContain(entry => entry.Move == SerialMove.Inbound && entry.LocationId == from.Id && entry.Remarks == "Einlagerung");

        // Folgebuchungen (auch über den neuen Code) schreiben an denselben Code, ohne einen zweiten anzulegen.
        (await fixture.Book(WmsBookingKind.Relocate, QuantityLine(1, item, 2m, source: from, target: to))).ShouldApply();
        var byCode = new WmsBookingLineInput(1, number, null, null, 1m, null, from.Id.Value, null, null, null);
        (await fixture.Book(WmsBookingKind.Dispose, byCode)).ShouldApply();

        fixture.Serials.Added.Should().ContainSingle();
        code.JournalEntries.Select(entry => (entry.Move, entry.Quantity)).Should().Equal(
            (SerialMove.Inbound, 4m), (SerialMove.Inbound, 1m), (SerialMove.Relocation, 2m), (SerialMove.Outbound, 1m));
        code.State.Should().Be(SerialState.Captured);
        fixture.QuantityAt(from, item).Should().Be(2m);
        fixture.QuantityAt(to, item).Should().Be(2m);
    }

    [Fact]
    public async Task New_item_code_avoids_numbers_in_use_and_codes_of_the_own_client_win()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Kabel");
        var number = fixture.Items.Items[item].Number;
        var other = fixture.Item("Fremdkabel", client: OtherClientId);
        var foreignCode = SerialNumber.Import(
            SerialNumberId.New(),
            new SerialImportData(DataOrigin.Wms, SerialKind.ItemCode, number, other, WmsClientId.From(OtherClientId), SerialState.Captured, null, null, null, false, null));
        fixture.Serials.All.Add(foreignCode);

        (await fixture.Book(WmsBookingKind.Store, QuantityLine(1, item, 3m, target: bin))).ShouldApply();

        var code = fixture.Serials.Added.Should().ContainSingle().Subject;
        code.Number.Should().Be(WmsItemCodeNumber.WithSuffix(number, item)).And.StartWith(number + "-");
        code.JournalEntries.Should().ContainSingle().Which.Quantity.Should().Be(3m);

        // Gleiche Nummer bei zwei Lagerkunden: der Code des eigenen Lagerkunden gilt, nicht der zuerst gelesene.
        var shared = fixture.ItemCode("GEMEINSAM", item);
        fixture.Serials.All.Remove(shared);
        fixture.Serials.All.Insert(0, SerialNumber.Import(
            SerialNumberId.New(),
            new SerialImportData(DataOrigin.Wms, SerialKind.ItemCode, "GEMEINSAM", other, WmsClientId.From(OtherClientId), SerialState.Captured, null, null, null, false, null)));
        fixture.Serials.All.Add(shared);
        var byCode = new WmsBookingLineInput(1, null, null, "GEMEINSAM", 2m, null, null, null, bin.Id.Value, null);

        (await fixture.Book(WmsBookingKind.Store, byCode)).ShouldApply();

        shared.JournalEntries.Should().ContainSingle().Which.Quantity.Should().Be(2m);
        fixture.QuantityAt(bin, item).Should().Be(5m);
    }

    [Fact]
    public void Item_code_numbers_have_no_spaces_and_fit_the_column()
    {
        var item = Guid.Parse("12345678-9abc-4def-8123-456789abcdef");

        WmsItemCodeNumber.Of(" K 001 ", item).Should().Be("K001");
        WmsItemCodeNumber.Of("  ", item).Should().Be("123456789abc4def8123456789abcdef");
        WmsItemCodeNumber.Of(new string('A', 250), item).Should().HaveLength(WmsBookingEngine.MaxCodeLength);
        WmsItemCodeNumber.WithSuffix("K001", item).Should().Be("K001-12345678");
        WmsItemCodeNumber.WithSuffix(new string('A', 200), item).Should().HaveLength(WmsBookingEngine.MaxCodeLength).And.EndWith("-12345678");
    }

    // ---- Umlagern ----------------------------------------------------------------------------------

    [Fact]
    public async Task Relocate_moves_serial_and_stock()
    {
        var fixture = new WmsBookingFixture();
        var from = fixture.Bin("Zürich");
        var to = fixture.Bin("Basel");
        var item = fixture.Item("Bildschirm", serials: true);
        var serial = fixture.Serial("SN-001", item, SerialState.InStock, from);
        fixture.Put(from, item, 1m);

        (await fixture.Book(WmsBookingKind.Relocate, SerialLine(1, "SN-001", target: from))).ShouldRefuse(WmsBookingRuleNames.SameLocation);
        (await fixture.Book(WmsBookingKind.Relocate, SerialLine(1, "SN-001", target: to))).ShouldApply();

        serial.LocationId.Should().Be(to.Id);
        serial.JournalEntries.Should().ContainSingle().Which.Move.Should().Be(SerialMove.Relocation);
        fixture.QuantityAt(from, item).Should().Be(0m);
        fixture.QuantityAt(to, item).Should().Be(1m);
    }

    [Fact]
    public async Task Relocation_out_and_in_for_serials()
    {
        var fixture = new WmsBookingFixture();
        var from = fixture.Bin("Zürich");
        var to = fixture.Bin("Basel");
        var item = fixture.Item("Bildschirm", serials: true);
        var serial = fixture.Serial("SN-001", item, SerialState.InStock, from);
        fixture.Put(from, item, 1m);

        var outResult = (await fixture.Book(WmsBookingKind.RelocateOut, SerialLine(1, "SN-001"))).ShouldApply();

        serial.State.Should().Be(SerialState.InTransit);
        var relocation = fixture.Relocations.All.Should().ContainSingle().Subject;
        relocation.SerialNumberId.Should().Be(serial.Id);
        relocation.OutBookingId.Should().Be(outResult.BookingId);
        relocation.FromLocationId.Should().Be(from.Id);
        relocation.StartedByUserId.Should().Be(UserId);
        fixture.QuantityAt(from, item).Should().Be(0m);

        var inResult = (await fixture.Book(WmsBookingKind.RelocateIn, SerialLine(1, "SN-001", target: to))).ShouldApply();

        serial.State.Should().Be(SerialState.InStock);
        serial.LocationId.Should().Be(to.Id);
        relocation.State.Should().Be(WmsRelocationState.Closed);
        relocation.InBookingId.Should().Be(inResult.BookingId);
        fixture.QuantityAt(to, item).Should().Be(1m);
    }

    [Fact]
    public async Task Relocation_of_quantities_is_one_per_item_and_bin_and_closes_oldest_first()
    {
        var fixture = new WmsBookingFixture();
        var from = fixture.Bin("Zürich");
        var to = fixture.Bin("Basel");
        var item = fixture.Item("Kabel");
        fixture.Put(from, item, 10m);

        (await fixture.Book(WmsBookingKind.RelocateOut, QuantityLine(1, item, 2m, source: from), QuantityLine(2, item, 3m, source: from))).ShouldApply();
        fixture.Lb.Clock.UtcNow = fixture.Lb.Clock.UtcNow.AddHours(1);
        (await fixture.Book(WmsBookingKind.RelocateOut, QuantityLine(1, item, 1m, source: from))).ShouldApply();

        fixture.Relocations.All.Select(relocation => relocation.Quantity).Should().Equal(5m, 1m);
        fixture.QuantityAt(from, item).Should().Be(4m);

        (await fixture.Book(WmsBookingKind.RelocateIn, QuantityLine(1, item, 7m, target: to))).ShouldRefuse(WmsRuleNames.RelocationExceedsOpen);
        (await fixture.Book(WmsBookingKind.RelocateIn, QuantityLine(1, item, 5.5m, target: to))).ShouldApply();

        fixture.Relocations.All[0].State.Should().Be(WmsRelocationState.Closed);
        fixture.Relocations.All[1].OpenQuantity.Should().Be(0.5m);
        fixture.Relocations.All[1].State.Should().Be(WmsRelocationState.Open);
        fixture.QuantityAt(to, item).Should().Be(5.5m);
    }

    // ---- Auf Auftrag -------------------------------------------------------------------------------

    [Fact]
    public async Task Issue_for_order_distributes_completes_the_direction_and_records_tracking()
    {
        // F-WK-10, F-WK-15: das Original schrieb kein Tracking mit Auftrag und schloss nur gebuchte Zeilen ab.
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var screen = fixture.Item("Bildschirm", serials: true);
        var cable = fixture.Item("Kabel");
        var untouched = fixture.Item("Stecker");
        fixture.Serial("SN-001", screen, SerialState.InStock, bin);
        fixture.Serial("SN-002", screen, SerialState.InStock, bin);
        fixture.Put(bin, screen, 2m);
        fixture.Put(bin, cable, 10m);
        var order = fixture.Order((screen, 1m, WmsLineTypes.Issue), (screen, 1m, WmsLineTypes.Issue), (cable, 4m, WmsLineTypes.Issue), (untouched, 2m, WmsLineTypes.Issue), (cable, 3m, WmsLineTypes.Receipt));

        var result = (await fixture.Book(
            WmsBookingKind.IssueForOrder,
            Input(SerialLine(1, "SN-001"), SerialLine(2, "SN-002"), QuantityLine(3, cable, 4m, source: bin)),
            Context(WmsDirection.Issue))).ShouldApply();

        var issueLines = order.LinesOf(BookingFixture.TaskId, WmsDirection.Issue);
        issueLines.Select(line => line.DeliveredQuantity).Should().Equal(1m, 1m, 4m, 0m);
        issueLines.Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Completed);
        order.LinesOf(BookingFixture.TaskId, WmsDirection.Receipt).Should().OnlyContain(line => line.ProcessingState != WmsProcessingState.Completed);
        fixture.Serials.All.Where(serial => serial.ItemId == screen).Select(serial => serial.OrderLineId)
            .Should().Equal(issueLines[0].Id.Value, issueLines[1].Id.Value);
        fixture.Tracking.Stages.Should().HaveCount(3).And.OnlyContain(stage => stage.Direction == TrackingDirection.Outbound && stage.TaskId == BookingFixture.TaskId);
        fixture.Tracking.Stages.Single(stage => stage.ItemId == cable).Quantity.Should().Be(4m);
        fixture.Stock.Movements.Should().OnlyContain(movement => movement.Text == "Auslagerung auf Auftrag 150-00123-M1");
        fixture.Bookings.All.Single().TaskId.Should().Be(BookingFixture.TaskId);
        result.Quantity.Should().Be(6m);
    }

    [Fact]
    public async Task Items_not_on_the_task_and_overbooking_need_permission()
    {
        // F-WK-16: das Original nahm jeden Kundenartikel als neue Zeile an.
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var cable = fixture.Item("Kabel");
        var extra = fixture.Item("Stecker");
        fixture.Put(bin, cable, 10m);
        fixture.Put(bin, extra, 10m);
        var order = fixture.Order((cable, 2m, WmsLineTypes.Issue), (cable, 1m, WmsLineTypes.Issue));

        (await fixture.Book(WmsBookingKind.IssueForOrder, Input(QuantityLine(1, extra, 1m, source: bin)), Context(WmsDirection.Issue)))
            .ShouldRefuse(WmsRuleNames.LineNotOnTask);
        (await fixture.Book(WmsBookingKind.IssueForOrder, Input(QuantityLine(1, cable, 5m, source: bin)), Context(WmsDirection.Issue)))
            .ShouldRefuse(WmsRuleNames.LineOverbooked);
        order.Lines.Should().HaveCount(2).And.OnlyContain(line => line.DeliveredQuantity == 0m);

        (await fixture.Book(
            WmsBookingKind.IssueForOrder,
            Input(QuantityLine(1, cable, 5m, source: bin), QuantityLine(2, extra, 1m, source: bin)),
            Context(WmsDirection.Issue, overbooking: true, additional: true))).ShouldApply();

        var lines = order.LinesOf(BookingFixture.TaskId, WmsDirection.Issue);
        lines.Select(line => line.DeliveredQuantity).Should().Equal(2m, 3m, 1m);
        lines[2].IsAdditional.Should().BeTrue();
        lines[2].ItemId.Value.Should().Be(extra);
        fixture.Tracking.Stages.Single(stage => stage.ItemId == extra).PositionId.Should().Be(lines[2].Id.Value);
    }

    [Fact]
    public async Task Receive_for_order_returns_issued_serials()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var screen = fixture.Item("Bildschirm", serials: true);
        var serial = fixture.Serial("SN-001", screen, SerialState.Issued);
        var order = fixture.Order((screen, 1m, WmsLineTypes.Receipt));

        (await fixture.Book(WmsBookingKind.ReceiveForOrder, Input(SerialLine(1, "SN-001", target: bin)), Context(WmsDirection.Receipt))).ShouldApply();

        serial.State.Should().Be(SerialState.InStockReturned);
        serial.LocationId.Should().Be(bin.Id);
        serial.OrderLineId.Should().Be(order.Lines[0].Id.Value);
        fixture.Tracking.Stages.Should().ContainSingle().Which.Direction.Should().Be(TrackingDirection.Inbound);
        fixture.QuantityAt(bin, screen).Should().Be(1m);
    }

    [Fact]
    public async Task Missing_asset_number_is_a_warning()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var screen = fixture.Item("Bildschirm", serials: true, asset: true);
        fixture.Serial("SN-001", screen, SerialState.InStock, bin);
        fixture.Put(bin, screen, 1m);
        fixture.Order((screen, 1m, WmsLineTypes.Issue));

        var result = (await fixture.Book(WmsBookingKind.IssueForOrder, Input(SerialLine(1, "SN-001")), Context(WmsDirection.Issue))).ShouldApply();

        result.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsRuleNames.SerialAssetMissing);
    }

    [Fact]
    public async Task Order_kind_without_wms_order_fails()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();

        (await fixture.Book(WmsBookingKind.IssueForOrder, Input(SerialLine(1, "SN-001", source: bin)), Context(WmsDirection.Issue)))
            .ShouldFailWithRule(WmsRuleNames.TaskNotFound);
    }

    [Fact]
    public async Task Order_of_another_client_or_order_is_refused_by_the_engine()
    {
        // WR-42 «bzw. der Auftrag»: der Dienst prüft selbst; ein Aufrufer ohne Prüfung hätte mit AllowAdditionalItems
        // Kundenartikel als neue Zeilen an den Auftrag eines anderen Lagerkunden gehängt (Nachprüfung W5).
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var cable = fixture.Item("Kabel");
        var foreignItem = fixture.Item("Stecker", client: OtherClientId);
        fixture.Put(bin, cable, 5m);
        var foreign = WmsOrder.Create(WmsOrderId.New(), BookingFixture.OrderId, WmsClientId.From(OtherClientId), null, WmsOrderSource.Mask, null);
        foreign.AddTask(BookingFixture.TaskId);
        foreign.AddLine(BookingFixture.TaskId, new WmsLineInput(WmsItemId.From(foreignItem), 1m, WmsLineTypes.Issue, string.Empty, 0m, null));
        fixture.Orders.All.Add(foreign);

        (await fixture.Book(WmsBookingKind.IssueForOrder, Input(QuantityLine(1, cable, 1m, source: bin)), Context(WmsDirection.Issue, additional: true)))
            .ShouldFailWithRule(WmsRuleNames.LineWrongClient);

        foreign.Lines.Should().ContainSingle().Which.DeliveredQuantity.Should().Be(0m);
        fixture.QuantityAt(bin, cable).Should().Be(5m);
        fixture.Stock.Movements.Should().BeEmpty();
        fixture.Bookings.All.Should().BeEmpty();

        fixture.Orders.All.Clear();
        var own = fixture.Order((cable, 1m, WmsLineTypes.Issue));
        (await fixture.Book(WmsBookingKind.IssueForOrder, Input(QuantityLine(1, cable, 1m, source: bin)), Context(WmsDirection.Issue) with { OrderId = Guid.NewGuid() }))
            .ShouldFailWithRule(WmsRuleNames.OrderRequired);
        own.Lines.Should().ContainSingle().Which.DeliveredQuantity.Should().Be(0m);
        fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Failure_of_an_own_change_after_the_stock_booking_discards_and_records_nothing()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var cable = fixture.Item("Kabel");
        fixture.Put(bin, cable, 5m);
        var order = fixture.Order((cable, 2m, WmsLineTypes.Issue));
        fixture.Tracking.Failure = new BusinessRuleViolationException("wms.test.tracking", "Das Tracking lässt sich nicht schreiben.");

        var result = await fixture.Book(WmsBookingKind.IssueForOrder, Input(QuantityLine(1, cable, 2m, source: bin)), Context(WmsDirection.Issue));

        result.ShouldFailWithRule("wms.test.tracking");
        fixture.Lb.Session.Discards.Should().Be(1, "alle ungespeicherten Änderungen (Bewegung, Bestand, Code, Zeilen) werden verworfen");
        fixture.Bookings.All.Should().BeEmpty();
        fixture.Tracking.Stages.Should().BeEmpty();

        // Ein Konflikt der Versionsmarke bleibt eine Ausnahme (der Befehl meldet ihn), ohne eigenes Verwerfen.
        var retry = new WmsBookingFixture();
        var retryBin = retry.Bin();
        var retryCable = retry.Item("Kabel");
        retry.Put(retryBin, retryCable, 5m);
        retry.Order((retryCable, 2m, WmsLineTypes.Issue));
        retry.Tracking.Failure = new ConcurrencyConflictException("WmsOrder", Guid.NewGuid());

        var act = () => retry.Book(WmsBookingKind.IssueForOrder, Input(QuantityLine(1, retryCable, 2m, source: retryBin)), Context(WmsDirection.Issue));

        await act.Should().ThrowAsync<ConcurrencyConflictException>();
        retry.Lb.Session.Discards.Should().Be(0);
        retry.Bookings.All.Should().BeEmpty();
        order.Lines.Should().ContainSingle();
    }

    [Fact]
    public async Task Numbers_are_read_in_bounded_chunks()
    {
        var fixture = new WmsBookingFixture();
        var item = fixture.Item("Bildschirm", serials: true);
        var lines = Enumerable.Range(1, 1200).Select(number => SerialLine(number, $"SN-{number:0000}", itemId: item)).ToArray();

        (await fixture.Book(WmsBookingKind.Register, lines)).ShouldApply().SerialCount.Should().Be(1200);

        fixture.Serials.MaxNumbersPerCall.Should().BeLessThanOrEqualTo(500);
        fixture.Items.MaxIdsPerCall.Should().BeLessThanOrEqualTo(200);
    }
}
