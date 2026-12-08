using FluentAssertions;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Domain.Abstractions;
using static Helios.Modules.Warehouse.Tests.Inventory.InventoryFixture;

namespace Helios.Modules.Warehouse.Tests.Inventory;

/// <summary>
/// Übernommene Inventurläufe sind Historie (Paket LN; Reg. C-088): Alle sechs Läufe des Altsystems (2012 bis 2019)
/// kommen im Status 1 «erfasst» an, ihre Zählungen im Status 1 ohne Ort. Ohne eigene Regel liesse sich ein solcher
/// Lauf weiterzählen, komprimieren und mit der Valuta von damals verbuchen.
/// </summary>
public sealed class InventoryHistoryTests
{
    private static readonly DateTimeOffset CountedAt = new(2012, 8, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly InventoryFixture _fixture = new();
    private readonly ICurrentUser _user;

    public InventoryHistoryTests() => _user = _fixture.Editor(StructureFixture.DepartmentA);

    [Fact]
    public async Task Ein_uebernommener_Lauf_im_Status_1_laesst_sich_nur_ansehen_und_umbenennen_C_088()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = _fixture.Imported(1);
        var withItem = run.AddCount(null, tape, 4m, "A-77", null, InventoryCountOrigin.Migration, CountedAt, legacyId: 11, countedByName: "MK", status: 1);
        run.AddCount(null, null, 1m, string.Empty, null, InventoryCountOrigin.Migration, CountedAt, legacyId: 12, countedByName: "MK", status: 1);

        var shown = (await _fixture.Get(_user, run)).Value;
        var counts = (await _fixture.Counts(_user, run)).Value;

        shown.Status.Should().Be(1);
        shown.StatusText.Should().Be("erfasst");
        shown.Date.Should().Be(new DateOnly(2012, 8, 7));
        shown.IsHistory.Should().BeTrue();
        shown.CountTotal.Should().Be(2);
        shown.CanRename.Should().BeTrue("die Bezeichnung lässt sich jederzeit ändern (R-L45)");
        shown.CanAddCount.Should().BeFalse();
        shown.CanCompress.Should().BeFalse();
        shown.CanBook.Should().BeFalse();
        counts.Items.Should().HaveCount(2).And.OnlyContain(count => count.Status == 1 && !count.CanRemove);

        (await _fixture.Count(_user, run, bin, tape, 9m)).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
        (await _fixture.RemoveCount(_user, run, withItem.Id)).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
        (await _fixture.Compress(_user, run)).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
        (await _fixture.Book(_user, run, Correction(bin, tape, 9m))).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
        (await _fixture.Writer().AddAsync(run.Id.Value, [new InventoryCountInput(bin.Id.Value, tape, 9m, null)], null, CancellationToken.None))
            .ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);

        run.Status.Should().Be(InventoryStatus.Captured);
        run.Counts.Should().HaveCount(2).And.OnlyContain(count => count.Status == 1);
        run.Lines.Should().BeEmpty();
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(10m);

        (await _fixture.Rename(_user, run, "Inventur 2012 (Altsystem)")).ShouldSucceed();
        run.Name.Should().Be("Inventur 2012 (Altsystem)");
    }

    [Fact]
    public async Task Auch_mit_noch_vorhandenem_Ort_wird_ein_uebernommener_Lauf_nie_mit_der_Valuta_von_damals_verbucht()
    {
        // Wie die Übernahme es täte, wenn ein Ort von damals heute noch besteht: Die Zählung wäre komprimierbar.
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = _fixture.Imported(1);
        var count = run.AddCount(bin.Id, tape, 4m, string.Empty, null, InventoryCountOrigin.Migration, CountedAt, legacyId: 11, countedByName: "MK", status: 1);
        count.IsCompressible.Should().BeTrue();
        var administrator = _fixture.Administrator();

        var shown = (await _fixture.Get(administrator, run)).Value;

        shown.OpenCountTotal.Should().Be(1);
        shown.CanCompress.Should().BeFalse("auch der Administrator verändert die Historie nicht");
        shown.Comparison.Should().BeEmpty();
        (await _fixture.Counts(administrator, run)).Value.Items.Should().ContainSingle().Which.CanRemove.Should().BeFalse();
        (await _fixture.Compress(administrator, run)).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
        (await _fixture.Compress(_user, run)).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
        (await _fixture.RemoveCount(administrator, run, count.Id)).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);

        run.Status.Should().Be(InventoryStatus.Captured);
        run.Lines.Should().BeEmpty();
        run.Counts.Should().ContainSingle().Which.Status.Should().Be(1);
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_uebernommener_Lauf_im_Status_2_zeigt_seine_Zeilen_ohne_heutigen_Bestand_und_verbucht_nichts()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var blanket = _fixture.Item("Decke");
        _fixture.Stock.Put(bin, tape, 6m);
        _fixture.Stock.Put(bin, blanket, 3m);
        var run = _fixture.Imported(6, InventoryStatus.Compressed);
        run.ImportLine(bin.Id, tape, 4m, 2, null, null, null, null, 21);

        var shown = (await _fixture.Get(_user, run)).Value;

        shown.Status.Should().Be(2);
        shown.IsHistory.Should().BeTrue();
        var row = shown.Comparison.Should().ContainSingle("ein Bestand von heute ohne Zählung von damals ist keine Zeile der Historie").Subject;
        row.ItemId.Should().Be(tape);
        row.CountedQuantity.Should().Be(4m);
        row.SystemQuantity.Should().BeNull("der Bestand von heute sagt nichts über die Inventur von damals");
        row.CanCorrect.Should().BeFalse();
        shown.CanBook.Should().BeFalse();
        shown.CanAddCount.Should().BeFalse();
        shown.CanCompress.Should().BeFalse();

        (await _fixture.Book(_user, run, Correction(bin, tape, 4m))).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
        (await _fixture.Book(_user, run, Correction(bin, blanket, 0m))).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);

        run.Status.Should().Be(InventoryStatus.Compressed);
        run.Lines.Should().ContainSingle().Which.IsBooked.Should().BeFalse();
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Stock.QuantityAt(bin, tape).Should().Be(6m);
        _fixture.Stock.QuantityAt(bin, blanket).Should().Be(3m);
    }

    [Fact]
    public async Task Die_Sperre_der_Historie_kommt_vor_der_Versionsmarke_und_nur_mit_dem_Recht_edit()
    {
        var run = _fixture.Imported(2);

        // Wer ohnehin nichts ändern darf, erfährt nichts über die Art des Laufs; sonst gilt die Regel der Historie.
        (await _fixture.Compress(_fixture.Viewer(StructureFixture.DepartmentA), run)).ShouldFailWith<Helios.Shared.Application.Errors.ForbiddenError>();
        (await _fixture.Compress(_user, run, run.Version + 1)).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
        (await _fixture.BookWith(_user, run, run.Version + 1, [])).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
    }

    [Fact]
    public async Task Ein_neuer_Lauf_ist_keine_Historie()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var run = await _fixture.NewRun(_user);

        run.LegacyId.Should().BeNull();
        (await _fixture.Count(_user, run, bin, tape, 2m)).ShouldSucceed();
        var shown = (await _fixture.Get(_user, run)).Value;

        shown.IsHistory.Should().BeFalse();
        shown.CanAddCount.Should().BeTrue();
        shown.CanCompress.Should().BeTrue();
    }
}
