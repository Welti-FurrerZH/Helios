using FluentAssertions;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using static Helios.Modules.Warehouse.Tests.Inventory.InventoryFixture;

namespace Helios.Modules.Warehouse.Tests.Inventory;

/// <summary>
/// «Speichern» der Maske «Lager Inventur» (Paket LN; Entwurf «Lager» R-L44): Korrekturen verbuchen über den echten
/// Buchungsweg (<c>StockBookingService</c>, Paket LB) mit Beständen und Bewegungen im Speicher.
/// </summary>
public sealed class InventoryBookingTests
{
    private readonly InventoryFixture _fixture = new();
    private readonly ICurrentUser _user;

    public InventoryBookingTests() => _user = _fixture.Editor(StructureFixture.DepartmentA);

    [Fact]
    public async Task Verbuchen_bucht_alle_Differenzen_in_einem_Schritt_mit_der_Valuta_der_Inventur_F_L24()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var box = _fixture.Item("Karton");
        var blanket = _fixture.Item("Decke");
        _fixture.Stock.Put(bin, tape, 10m);
        _fixture.Stock.Put(bin, blanket, 4m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m), (bin, box, 3m), (bin, blanket, 4m));
        var inventoryDate = run.InventoryDate;
        _fixture.Clock.UtcNow = _fixture.Clock.UtcNow.AddDays(5);

        var booked = (await _fixture.Book(
            _user,
            run,
            Correction(bin, tape, 8m),
            Correction(bin, box, 3m),
            Correction(bin, blanket, 4m))).ShouldBeBooked();

        _fixture.Stock.QuantityAt(bin, tape).Should().Be(8m);
        _fixture.Stock.QuantityAt(bin, box).Should().Be(3m);
        _fixture.Stock.QuantityAt(bin, blanket).Should().Be(4m);

        _fixture.Stock.Movements.Should().HaveCount(2, "ohne Differenz entsteht keine Bewegung");
        var outbound = _fixture.Stock.Movements.Single(movement => movement.Kind == StockMovementKind.Outbound);
        outbound.ItemId.Should().Be(tape);
        outbound.Quantity.Should().Be(2m);
        outbound.FromLocationId.Should().Be(bin.Id);
        outbound.Text.Should().Be("Korrektur Auslagerung nach Inventur");
        var inbound = _fixture.Stock.Movements.Single(movement => movement.Kind == StockMovementKind.Inbound);
        inbound.ItemId.Should().Be(box);
        inbound.Quantity.Should().Be(3m);
        inbound.ToLocationId.Should().Be(bin.Id);
        inbound.Text.Should().Be("Korrektur Einlagerung nach Inventur");
        _fixture.Stock.Movements.Should().OnlyContain(movement =>
            movement.ValueDate == inventoryDate
            && movement.Origin == StockMovementOrigin.Inventory
            && movement.InventoryRunId == run.Id
            && movement.OrderSync == SyncState.None
            && movement.BookedByUserId == _user.Id!.Value.Value);
        inventoryDate.Should().NotBe(_fixture.Clock.Today, "die Valuta ist das Datum der Inventur, nicht der Buchungstag");

        // Im Original stand der Lauf nach der ersten Zeile im Status 3, die übrigen Zeilen blieben liegen.
        run.Status.Should().Be(InventoryStatus.Booked);
        run.Lines.Should().HaveCount(3).And.OnlyContain(line => line.IsBooked);
        run.Counts.Should().OnlyContain(count => count.Status == 3);
        var tapeLine = run.Lines.Single(line => line.ItemId == tape);
        tapeLine.SystemQuantity.Should().Be(10m);
        tapeLine.CorrectedQuantity.Should().Be(8m);
        tapeLine.MoveKind.Should().Be(StockMovementKind.Outbound);
        tapeLine.MovementId.Should().Be(outbound.Id);
        var boxLine = run.Lines.Single(line => line.ItemId == box);
        boxLine.SystemQuantity.Should().Be(0m);
        boxLine.CorrectedQuantity.Should().Be(3m);
        boxLine.MoveKind.Should().Be(StockMovementKind.Inbound);
        boxLine.MovementId.Should().Be(inbound.Id);
        var blanketLine = run.Lines.Single(line => line.ItemId == blanket);
        blanketLine.SystemQuantity.Should().Be(4m);
        blanketLine.CorrectedQuantity.Should().Be(4m);
        blanketLine.MoveKind.Should().BeNull();
        blanketLine.MovementId.Should().BeNull();

        booked.MovementCount.Should().Be(2);
        booked.MovementIds.Should().Equal(outbound.Id.Value, inbound.Id.Value);
        booked.BookingId.Should().Be(outbound.BookingId);
        booked.OrderSynced.Should().BeTrue();
        _fixture.Session.Discards.Should().Be(0);
    }

    [Fact]
    public async Task Korrektur_0_ist_zulaessig_und_leert_den_Bestand_F_L19()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var balance = _fixture.Stock.Put(bin, tape, 6m);
        var run = await _fixture.Compressed(_user, (bin, tape, 0m));

        var booked = (await _fixture.Book(_user, run, Correction(bin, tape, 0m))).ShouldBeBooked();

        // Im Original überging «Speichern» jede Zeile mit Korrektur 0: Ein Bestand liess sich nie auf 0 korrigieren.
        booked.MovementCount.Should().Be(1);
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(0m);
        _fixture.Stock.Removed.Should().ContainSingle().Which.Should().BeSameAs(balance);
        var line = run.Lines.Should().ContainSingle().Subject;
        line.CorrectedQuantity.Should().Be(0m);
        line.SystemQuantity.Should().Be(6m);
        line.MoveKind.Should().Be(StockMovementKind.Outbound);
        _fixture.Stock.Movements.Should().ContainSingle().Which.Quantity.Should().Be(6m);
    }

    [Fact]
    public async Task Korrektur_gleich_Bestand_verbucht_die_Zeile_ohne_Bewegung()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 6m);
        var run = await _fixture.Compressed(_user, (bin, tape, 6m));

        var booked = (await _fixture.Book(_user, run, Correction(bin, tape, 6m))).ShouldBeBooked();

        booked.MovementCount.Should().Be(0);
        booked.MovementIds.Should().BeEmpty();
        booked.BookingId.Should().Be(Guid.Empty);
        _fixture.Stock.Movements.Should().BeEmpty();
        run.Status.Should().Be(InventoryStatus.Booked);
        run.Lines.Should().ContainSingle().Which.IsBooked.Should().BeTrue();
    }

    [Fact]
    public async Task Bestand_ohne_Zaehlung_erhaelt_mit_einer_Korrektur_eine_Zeile_und_Zeilen_ohne_Korrektur_bleiben_R_L43()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var blanket = _fixture.Item("Decke");
        _fixture.Stock.Put(bin, tape, 10m);
        _fixture.Stock.Put(bin, blanket, 4m);
        var run = await _fixture.Compressed(_user, (bin, tape, 9m));

        var booked = (await _fixture.Book(_user, run, Correction(bin, tape, null), Correction(bin, blanket, 0m))).ShouldBeBooked();

        booked.MovementCount.Should().Be(1);
        _fixture.Stock.QuantityAt(bin, blanket).Should().Be(0m);
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(10m, "leer = keine Korrektur");
        run.Status.Should().Be(InventoryStatus.Booked);
        run.Lines.Should().HaveCount(2);
        var uncounted = run.Lines.Single(line => line.ItemId == blanket);
        uncounted.CountedQuantity.Should().Be(0m);
        uncounted.IsBooked.Should().BeTrue();
        uncounted.SystemQuantity.Should().Be(4m);
        uncounted.CorrectedQuantity.Should().Be(0m);
        uncounted.MovementId.Should().Be(_fixture.Stock.Movements.Single().Id);
        var untouched = run.Lines.Single(line => line.ItemId == tape);
        untouched.Status.Should().Be(2);
        untouched.CorrectedQuantity.Should().BeNull();
        run.Counts.Should().ContainSingle().Which.Status.Should().Be(2);
    }

    [Fact]
    public async Task Ohne_gesetzte_Korrektur_meldet_das_Verbuchen_dass_es_nichts_zu_verbuchen_gibt_R_L44()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.Compressed(_user, (bin, tape, 9m));

        (await _fixture.Book(_user, run)).ShouldFailWithRule(WarehouseRuleNames.InventoryNothingToBook);
        (await _fixture.Book(_user, run, Correction(bin, tape, null))).ShouldFailWithRule(WarehouseRuleNames.InventoryNothingToBook);

        run.Status.Should().Be(InventoryStatus.Compressed);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(10m);
    }

    [Fact]
    public async Task Verbucht_wird_nur_im_Status_2_ohne_offene_Zaehlungen_und_nur_einmal()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.NewRun(_user);
        (await _fixture.Count(_user, run, bin, tape, 9m)).ShouldSucceed();

        (await _fixture.Book(_user, run, Correction(bin, tape, 9m))).ShouldFailWithRule(WarehouseRuleNames.InventoryNotCompressed);

        (await _fixture.Compress(_user, run)).ShouldSucceed();
        (await _fixture.Count(_user, run, bin, tape, 1m)).ShouldSucceed();
        (await _fixture.Book(_user, run, Correction(bin, tape, 9m))).ShouldFailWithRule(WarehouseRuleNames.InventoryUncompressedCounts);
        _fixture.Stock.Movements.Should().BeEmpty();

        (await _fixture.Compress(_user, run)).ShouldSucceed();
        (await _fixture.BookWith(_user, run, run.Version + 1, [Correction(bin, tape, 9m)])).ShouldFailWith<ConflictError>();
        (await _fixture.Book(_user, run, Correction(bin, tape, 9m))).ShouldBeBooked();
        (await _fixture.Book(_user, run, Correction(bin, tape, 8m))).ShouldFailWithRule(WarehouseRuleNames.InventoryClosed);

        _fixture.Stock.Movements.Should().ContainSingle();
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(9m);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1.005)]
    public async Task Eine_ungueltige_Korrektur_verbucht_nichts(double corrected)
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var box = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, tape, 10m);
        _fixture.Stock.Put(bin, box, 5m);
        var run = await _fixture.Compressed(_user, (bin, tape, 9m), (bin, box, 4m));
        var invalid = Correction(bin, box, (decimal)corrected);

        var result = await _fixture.Book(_user, run, Correction(bin, tape, 9m), invalid);

        result.ShouldFailWithRule(WarehouseRuleNames.InventoryCorrectionNegative);
        run.Status.Should().Be(InventoryStatus.Compressed);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(10m);
        new BookInventoryCorrectionsValidator()
            .Validate(new BookInventoryCorrections(run.Id.Value, run.Version, [invalid]))
            .IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Eine_Korrektur_ohne_Zeile_im_Vergleich_oder_doppelt_wird_abgelehnt()
    {
        var bin = _fixture.Bin();
        var elsewhere = _fixture.Bin("Oerlikon");
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        _fixture.Stock.Put(elsewhere, tape, 3m);
        var run = await _fixture.Compressed(_user, (bin, tape, 9m));

        (await _fixture.Book(_user, run, Correction(elsewhere, tape, 0m))).ShouldFailWithRule(WarehouseRuleNames.InventoryLineNotFound);
        (await _fixture.Book(_user, run, Correction(bin, tape, 9m), Correction(bin, tape, 8m))).ShouldFailWithRule(InventoryRuleNames.CorrectionDuplicate);

        run.Status.Should().Be(InventoryStatus.Compressed);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Stock.QuantityAt(elsewhere, tape).Should().Be(3m, "ein nicht gezählter Ort wird nie korrigiert");
    }

    [Fact]
    public async Task Hat_sich_der_Bestand_seit_der_Anzeige_geaendert_wird_nichts_verbucht()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var balance = _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m));

        // Die Maske zeigte «Menge an Lager» 10; inzwischen hat jemand 1 ausgelagert.
        balance.Remove(1m);
        var conflict = await _fixture.Book(_user, run, Correction(bin, tape, 8m, expectedSystem: 10m));

        conflict.ShouldFailWith<ConflictError>();
        conflict.Errors[0].Message.Should().Contain("Zeile 1").And.Contain("F1");
        run.Status.Should().Be(InventoryStatus.Compressed);
        _fixture.Stock.Movements.Should().BeEmpty();

        // Nach dem Aktualisieren stimmt die Anzeige wieder; die Differenz gilt gegen den heutigen Bestand.
        (await _fixture.Book(_user, run, Correction(bin, tape, 8m, expectedSystem: 9m))).ShouldBeBooked();
        _fixture.Stock.Movements.Should().ContainSingle().Which.Quantity.Should().Be(1m);
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(8m);
    }

    [Fact]
    public async Task Lehnt_der_Buchungsweg_einen_spaeteren_Teil_ab_scheitert_der_Befehl_und_der_Lauf_bleibt_offen()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var gone = _fixture.Item("Aus dem Artikelstamm entfernt");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m), (bin, gone, 5m));
        _fixture.Structure.Items.Items.RemoveAll(item => item.Id == gone);

        var result = await _fixture.Book(_user, run, Correction(bin, tape, 8m), Correction(bin, gone, 5m));

        // Die Auslagerung (Zeile 1) war schon angewendet, als die Einlagerung (Zeile 2) abgelehnt wurde. Ein
        // erfolgreiches Ergebnis würde gespeichert; darum scheitert der Befehl und nennt die Zeile selbst.
        result.ShouldFailWithRule(WarehouseRuleNames.BookingItemUnavailable);
        result.Errors[0].Message.Should().StartWith($"Zeile 2 («{InventoryTexts.UnknownItem}», Zürich/EG/R1/F1): ", "die Zeile ist die Stelle in der Anfrage");
        _fixture.Session.Discards.Should().Be(1, "die ungespeicherten Änderungen des ersten Teils werden verworfen");
        run.Status.Should().Be(InventoryStatus.Compressed);
        run.Lines.Should().OnlyContain(line => !line.IsBooked && line.MovementId == null);
        run.Counts.Should().OnlyContain(count => count.Status == 2);
    }

    [Fact]
    public async Task Lehnt_der_Buchungsweg_schon_den_ersten_Teil_ab_kommen_die_Fehler_je_Zeile_als_Ergebnis()
    {
        var bin = _fixture.Bin();
        var box = _fixture.Item("Karton");
        var gone = _fixture.Item("Aus dem Artikelstamm entfernt");
        var run = await _fixture.Compressed(_user, (bin, box, 3m), (bin, gone, 5m));
        _fixture.Structure.Items.Items.RemoveAll(item => item.Id == gone);

        var result = await _fixture.Book(_user, run, Correction(bin, box, 3m), Correction(bin, gone, 5m));

        // Beide Korrekturen sind Einlagerungen und stehen in einer Buchung: Nichts war angewendet.
        result.IsSuccess.Should().BeTrue();
        var issue = result.Value.Issues.Should().ContainSingle().Subject;
        issue.LineNumber.Should().Be(2, "die Zeile ist die Stelle in der Anfrage");
        issue.Rule.Should().Be(WarehouseRuleNames.BookingItemUnavailable);
        result.Value.MovementCount.Should().Be(0);
        result.Value.MovementIds.Should().BeEmpty();
        run.Status.Should().Be(InventoryStatus.Compressed);
        run.Lines.Should().OnlyContain(line => !line.IsBooked && line.MovementId == null);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Stock.QuantityAt(bin, box).Should().Be(0m);
    }

    [Fact]
    public async Task Mehr_als_200_Korrekturen_werden_in_Teilen_gebucht_und_jede_Zeile_erhaelt_ihre_Bewegung()
    {
        var bin = _fixture.Bin();
        var items = Enumerable.Range(1, 201).Select(index => _fixture.Item($"Artikel {index:000}")).ToList();
        var run = await _fixture.NewRun(_user);
        foreach (var item in items)
        {
            _fixture.Stock.Put(bin, item, 2m);
            run.AddCount(bin.Id, item, 1m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        }

        (await _fixture.Compress(_user, run)).ShouldSucceed();

        var booked = (await _fixture.Book(_user, run, items.Select(item => Correction(bin, item, 1m)).ToArray())).ShouldBeBooked();

        booked.MovementCount.Should().Be(201);
        _fixture.Stock.Movements.GroupBy(movement => movement.BookingId).Select(group => group.Count())
            .Should().BeEquivalentTo([200, 1], "der Buchungsweg nimmt höchstens 200 Zeilen je Buchung");
        booked.MovementIds.Should().Equal(items.Select(item => _fixture.Stock.Movements.Single(movement => movement.ItemId == item).Id.Value));
        run.Lines.Should().HaveCount(201).And.OnlyContain(line =>
            line.IsBooked
            && line.MovementId != null
            && _fixture.Stock.Movements.Single(movement => movement.Id == line.MovementId).ItemId == line.ItemId);
        _fixture.Stock.Balances.Should().OnlyContain(balance => balance.Quantity == 1m);
    }

    [Fact]
    public async Task Ein_Ort_der_nicht_mehr_im_Lager_liegt_wird_nicht_korrigiert()
    {
        var bin = _fixture.Bin();
        var container = _fixture.Container(bin, "C-17");
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(container, tape, 5m);
        var run = await _fixture.Compressed(_user, (container, tape, 4m));

        // Der Container wird ausgecheckt («nicht im Lager»), bevor verbucht wird.
        container.MoveTo(null, []);
        var shown = (await _fixture.Get(_user, run)).Value;
        var result = await _fixture.Book(_user, run, Correction(container, tape, 4m));

        shown.Comparison.Should().ContainSingle().Which.CanCorrect.Should().BeFalse();
        shown.CanBook.Should().BeFalse();
        result.ShouldFailWithRule(InventoryRuleNames.LocationInvalid);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Stock.QuantityAt(container, tape).Should().Be(5m);
    }

    [Fact]
    public async Task Der_Administrator_verbucht_den_Lauf_eines_Bereichs_ohne_selbst_im_Bereich_zu_sein()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.Compressed(_user, (bin, tape, 12m));

        (await _fixture.Book(_fixture.Administrator(StructureFixture.DepartmentB), run, Correction(bin, tape, 12m))).ShouldBeBooked();

        _fixture.Stock.QuantityAt(bin, tape).Should().Be(12m);
    }
}
