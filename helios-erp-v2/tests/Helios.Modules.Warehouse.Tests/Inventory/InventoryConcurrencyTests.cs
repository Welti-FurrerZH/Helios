using FluentAssertions;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using static Helios.Modules.Warehouse.Tests.Inventory.InventoryFixture;

namespace Helios.Modules.Warehouse.Tests.Inventory;

/// <summary>
/// «Speichern» der Maske «Lager Inventur», während jemand anderes am selben Lauf arbeitet (Paket LN). Zählen und
/// erneutes Komprimieren ändern nur Zählungen und Zeilen; die Versionsmarke des Laufs deckt das nicht sicher ab.
/// Darum sendet die Maske je Korrektur die angezeigte «Menge Inventar» und «Menge an Lager» mit; weicht eine ab,
/// lehnt der Server mit einem Konflikt (409) ab, der Stelle, Artikel und Lagerort nennt.
/// </summary>
public sealed class InventoryConcurrencyTests
{
    private const string BinPath = "Zürich/EG/R1/F1";

    private readonly InventoryFixture _fixture = new();
    private readonly ICurrentUser _user;
    private readonly ICurrentUser _other;

    public InventoryConcurrencyTests()
    {
        _user = _fixture.Editor(StructureFixture.DepartmentA);
        _other = _fixture.Editor(StructureFixture.DepartmentA);
    }

    [Fact]
    public async Task Wird_nach_der_Anzeige_nachgezaehlt_und_erneut_komprimiert_lehnt_das_Verbuchen_die_alte_Menge_Inventar_ab()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m));
        var shown = (await _fixture.Get(_user, run)).Value;
        var row = shown.Comparison.Should().ContainSingle().Subject;

        // Jemand zählt nach und komprimiert erneut (Status 2 bleibt 2): Die Zeile steht jetzt auf 9.
        (await _fixture.Count(_other, run, bin, tape, 1m)).ShouldSucceed();
        (await _fixture.Compress(_other, run)).ShouldSucceed();

        // Die Maske des ersten Benutzers zeigt noch 8 und sendet die Marke und die Mengen von vorher.
        var conflict = await _fixture.BookWith(_user, run, shown.Version, [Correction(row, 8m)]);

        conflict.ShouldFailWith<ConflictError>();
        conflict.Errors[0].Message.Should().StartWith($"Zeile 1 («Klebeband», {BinPath}): ").And.Contain("«Menge Inventar»");
        run.Status.Should().Be(InventoryStatus.Compressed);
        run.Lines.Should().ContainSingle().Which.IsBooked.Should().BeFalse();
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(10m);
        _fixture.Session.Discards.Should().Be(0, "vor der ersten Bewegung gibt es nichts zu verwerfen");

        // Nach «Aktualisieren» zeigt die Maske 9; mit diesem Stand wird verbucht.
        var refreshed = (await _fixture.Get(_user, run)).Value;
        var current = refreshed.Comparison.Should().ContainSingle().Subject;
        current.CountedQuantity.Should().Be(9m);
        (await _fixture.BookWith(_user, run, refreshed.Version, [Correction(current, 9m)])).ShouldBeBooked();
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(9m);
        run.Status.Should().Be(InventoryStatus.Booked);
    }

    [Fact]
    public async Task Wird_ein_nicht_gezaehlter_Bestand_inzwischen_gezaehlt_gilt_die_Korrektur_von_vorher_nicht_mehr()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var blanket = _fixture.Item("Decke");
        _fixture.Stock.Put(bin, tape, 10m);
        _fixture.Stock.Put(bin, blanket, 4m);
        var run = await _fixture.Compressed(_user, (bin, tape, 10m));
        var shown = (await _fixture.Get(_user, run)).Value;
        var counted = shown.Comparison.Single(row => !row.IsUncounted);
        var uncounted = shown.Comparison.Single(row => row.IsUncounted);
        uncounted.CountedQuantity.Should().Be(0m);

        // Der erste Benutzer will die «nicht gezählten» Decken auf 0 korrigieren; inzwischen wurden 4 gezählt.
        (await _fixture.Count(_other, run, bin, blanket, 4m)).ShouldSucceed();
        (await _fixture.Compress(_other, run)).ShouldSucceed();

        var conflict = await _fixture.BookWith(_user, run, shown.Version, [Correction(counted, 10m), Correction(uncounted, 0m)]);

        conflict.ShouldFailWith<ConflictError>();
        conflict.Errors[0].Message.Should().StartWith($"Zeile 2 («Decke», {BinPath}): ").And.Contain("«Menge Inventar»");
        run.Status.Should().Be(InventoryStatus.Compressed);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Stock.QuantityAt(bin, blanket).Should().Be(4m, "die gezählten Decken werden nicht ausgebucht");
    }

    [Fact]
    public async Task Stimmen_die_angezeigten_Mengen_noch_wird_wie_angezeigt_verbucht()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var blanket = _fixture.Item("Decke");
        _fixture.Stock.Put(bin, tape, 10m);
        _fixture.Stock.Put(bin, blanket, 4m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m));
        var shown = (await _fixture.Get(_user, run)).Value;

        var booked = (await _fixture.BookWith(
            _user,
            run,
            shown.Version,
            shown.Comparison.Select(row => Correction(row, row.IsUncounted ? 0m : row.CountedQuantity)).ToList())).ShouldBeBooked();

        booked.MovementCount.Should().Be(2);
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(8m);
        _fixture.Stock.QuantityAt(bin, blanket).Should().Be(0m);
    }

    [Fact]
    public async Task Bestand_und_Zaehlung_werden_je_Zeile_geprueft_die_Zaehlung_zuerst()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var balance = _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m));
        var row = (await _fixture.Get(_user, run)).Value.Comparison.Single();

        balance.Remove(1m);
        var stockChanged = await _fixture.Book(_user, run, Correction(row, 8m));
        (await _fixture.Count(_other, run, bin, tape, 1m)).ShouldSucceed();
        (await _fixture.Compress(_other, run)).ShouldSucceed();
        var bothChanged = await _fixture.Book(_user, run, Correction(row, 8m));

        stockChanged.ShouldFailWith<ConflictError>();
        stockChanged.Errors[0].Message.Should().StartWith($"Zeile 1 («Klebeband», {BinPath}): ").And.Contain("«Menge an Lager»");
        bothChanged.ShouldFailWith<ConflictError>();
        bothChanged.Errors[0].Message.Should().Contain("«Menge Inventar»");
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    // ---- Meldungen je Zeile ----------------------------------------------------------------------

    [Fact]
    public async Task Jede_Ablehnung_einer_Korrektur_nennt_Stelle_Artikel_und_Lagerort()
    {
        var bin = _fixture.Bin();
        var elsewhere = _fixture.Bin("Oerlikon");
        var container = _fixture.Container(bin, "C-17");
        var tape = _fixture.Item("Klebeband");
        var box = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, tape, 10m);
        _fixture.Stock.Put(elsewhere, tape, 3m);
        _fixture.Stock.Put(container, box, 5m);
        var run = await _fixture.Compressed(_user, (bin, tape, 9m), (container, box, 4m));

        var notFound = await _fixture.Book(_user, run, Correction(bin, tape, 9m), Correction(elsewhere, tape, 0m));
        var duplicate = await _fixture.Book(_user, run, Correction(bin, tape, 9m), Correction(container, box, 4m), Correction(bin, tape, 8m));
        var negative = await _fixture.Book(_user, run, Correction(bin, tape, 9m), Correction(container, box, -1m));
        var unknownPlace = await _fixture.Book(_user, run, new InventoryCorrectionInput(Guid.NewGuid(), tape, 1m));
        var unknownItem = await _fixture.Book(_user, run, new InventoryCorrectionInput(bin.Id.Value, Guid.NewGuid(), 1m));

        notFound.ShouldFailWithRule(WarehouseRuleNames.InventoryLineNotFound);
        notFound.Errors[0].Message.Should().StartWith("Zeile 2 («Klebeband», Oerlikon/EG/R1/F1): ");
        duplicate.ShouldFailWithRule(InventoryRuleNames.CorrectionDuplicate);
        duplicate.Errors[0].Message.Should().StartWith($"Zeile 3 («Klebeband», {BinPath}): ");
        negative.ShouldFailWithRule(WarehouseRuleNames.InventoryCorrectionNegative);
        negative.Errors[0].Message.Should().StartWith($"Zeile 2 («Karton», {BinPath}/C-17): ");
        unknownPlace.ShouldFailWithRule(WarehouseRuleNames.InventoryLineNotFound);
        unknownPlace.Errors[0].Message.Should().StartWith($"Zeile 1 («Klebeband», {InventoryTexts.MissingLocation}): ");
        unknownItem.ShouldFailWithRule(WarehouseRuleNames.InventoryLineNotFound);
        unknownItem.Errors[0].Message.Should().StartWith($"Zeile 1 («{InventoryTexts.UnknownItem}», {BinPath}): ");

        // Der Container wird ausgecheckt: Auch diese Ablehnung nennt Artikel und Behälter.
        container.MoveTo(null, []);
        var checkedOut = await _fixture.Book(_user, run, Correction(bin, tape, 9m), Correction(container, box, 4m));

        checkedOut.ShouldFailWithRule(InventoryRuleNames.LocationInvalid);
        checkedOut.Errors[0].Message.Should().StartWith("Zeile 2 («Karton», ").And.Contain("C-17");
        run.Status.Should().Be(InventoryStatus.Compressed);
        _fixture.Stock.Movements.Should().BeEmpty();
    }
}
