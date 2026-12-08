using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using static Helios.Modules.Warehouse.Tests.Inventory.InventoryFixture;

namespace Helios.Modules.Warehouse.Tests.Inventory;

/// <summary>
/// Abfragen der Maske «Lager Inventur» (Paket LN; Entwurf «Lager» R-L43, R-L46): Vorgaben, Suchen, der Lauf mit
/// Vergleich und Inventurzeilen, das Journal der Zählungen.
/// </summary>
public sealed class InventoryQueryTests
{
    private const string BinPath = "Zürich/EG/R1/F1";

    private readonly InventoryFixture _fixture = new();
    private readonly ICurrentUser _user;

    public InventoryQueryTests() => _user = _fixture.Editor(StructureFixture.DepartmentA);

    // ---- Vergleich (R-L43) -----------------------------------------------------------------------

    [Fact]
    public async Task Der_Vergleich_zeigt_Zaehlung_ohne_Bestand_und_Bestand_ohne_Zaehlung_F_L18()
    {
        var bin = _fixture.Bin();
        var elsewhere = _fixture.Bin("Oerlikon");
        var tape = _fixture.Item("Klebeband");
        var box = _fixture.Item("Karton");
        var blanket = _fixture.Item("Decke");
        var strap = _fixture.Item("Gurt");
        _fixture.Stock.Put(bin, tape, 10m);
        _fixture.Stock.Put(bin, blanket, 4m);
        _fixture.Stock.Put(elsewhere, strap, 7m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m), (bin, box, 3m));

        var shown = (await _fixture.Get(_user, run)).Value;

        shown.Number.Should().Be(7);
        shown.IsHistory.Should().BeFalse();
        shown.Name.Should().Be("Jahresinventur");
        shown.Date.Should().Be(_fixture.Clock.Today);
        shown.Status.Should().Be(2);
        shown.StatusText.Should().Be("komprimiert, vorbereitet für Verbuchung");
        shown.DepartmentId.Should().Be(StructureFixture.DepartmentA);
        shown.DepartmentName.Should().Be("Zürich");
        shown.CountTotal.Should().Be(2);
        shown.OpenCountTotal.Should().Be(0);
        shown.Version.Should().Be(run.Version);

        // Im Original fehlten «Karton» (gezählt, kein Bestand) und «Decke» (Bestand, nicht gezählt).
        shown.Comparison.Select(row => row.ItemName).Should().Equal("Decke", "Karton", "Klebeband");
        shown.Comparison.Should().OnlyContain(row =>
            row.LocationPath == BinPath && row.LocationId == bin.Id.Value && !row.IsBooked && row.CorrectedQuantity == null && row.CanCorrect);
        var uncounted = shown.Comparison[0];
        uncounted.IsUncounted.Should().BeTrue();
        uncounted.LineId.Should().BeNull();
        uncounted.ItemId.Should().Be(blanket);
        uncounted.CountedQuantity.Should().Be(0m);
        uncounted.SystemQuantity.Should().Be(4m);
        var withoutStock = shown.Comparison[1];
        withoutStock.IsUncounted.Should().BeFalse();
        withoutStock.LineId.Should().Be(run.Lines.Single(line => line.ItemId == box).Id);
        withoutStock.CountedQuantity.Should().Be(3m);
        withoutStock.SystemQuantity.Should().Be(0m);
        var counted = shown.Comparison[2];
        counted.CountedQuantity.Should().Be(8m);
        counted.SystemQuantity.Should().Be(10m);

        shown.Lines.Select(line => line.ItemName).Should().Equal("Karton", "Klebeband");
        shown.Lines.Should().OnlyContain(line =>
            line.LocationPath == BinPath && line.Status == 2 && line.MoveKind == null && line.MoveKindText.Length == 0
            && line.StatusText == "komprimiert, vorbereitet für Verbuchung");
        shown.Lines[0].Quantity.Should().Be(3m);

        shown.CanRename.Should().BeTrue();
        shown.CanAddCount.Should().BeTrue();
        shown.CanCompress.Should().BeFalse("alle Zählungen sind komprimiert");
        shown.CanBook.Should().BeTrue();
    }

    [Fact]
    public async Task Der_Vergleich_nimmt_Container_und_Liftvan_mit_ihrem_Pfad_F_L18_F_L25()
    {
        var bin = _fixture.Bin();
        var container = _fixture.Container(bin, "C-17");
        var liftvan = _fixture.Liftvan(container, "LV-3");
        var tape = _fixture.Item("Klebeband");
        var box = _fixture.Item("Karton");
        _fixture.Stock.Put(container, tape, 5m);
        _fixture.Stock.Put(liftvan, box, 2m);
        var run = await _fixture.Compressed(_user, (container, tape, 5m), (liftvan, box, 1m));

        var shown = (await _fixture.Get(_user, run)).Value;

        // Das Original verglich nur Fächer; der «Lagerort» der Zeilen an Containern war leer.
        shown.Comparison.Select(row => row.LocationPath).Should().Equal($"{BinPath}/C-17", $"{BinPath}/C-17/LV-3");
        shown.Comparison.Select(row => row.SystemQuantity).Should().Equal(5m, 2m);
        shown.Comparison.Should().OnlyContain(row => row.CanCorrect);
        shown.Lines.Select(line => line.LocationPath).Should().Equal($"{BinPath}/C-17", $"{BinPath}/C-17/LV-3");
    }

    [Fact]
    public async Task Aktualisieren_liest_den_heutigen_Bestand_neu_F_L22()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var balance = _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m));
        (await _fixture.Get(_user, run)).Value.Comparison.Single().SystemQuantity.Should().Be(10m);

        balance.Remove(3m);

        (await _fixture.Get(_user, run)).Value.Comparison.Single().SystemQuantity.Should().Be(7m);
    }

    [Fact]
    public async Task Ein_Lauf_im_Status_1_hat_keinen_Vergleich_und_laesst_sich_erst_mit_Zaehlungen_komprimieren()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.NewRun(_user);

        var empty = (await _fixture.Get(_user, run)).Value;
        (await _fixture.Count(_user, run, bin, tape, 9m)).ShouldSucceed();
        var shown = (await _fixture.Get(_user, run)).Value;

        empty.CanCompress.Should().BeFalse();
        empty.CountTotal.Should().Be(0);
        shown.Status.Should().Be(1);
        shown.StatusText.Should().Be("erfasst");
        shown.Comparison.Should().BeEmpty("verglichen werden die Inventurzeilen; sie entstehen beim Komprimieren");
        shown.Lines.Should().BeEmpty();
        shown.CountTotal.Should().Be(1);
        shown.OpenCountTotal.Should().Be(1);
        shown.CanAddCount.Should().BeTrue();
        shown.CanCompress.Should().BeTrue();
        shown.CanBook.Should().BeFalse();
    }

    [Fact]
    public async Task Neue_Zaehlungen_nach_dem_Komprimieren_sperren_das_Verbuchen_bis_zum_erneuten_Komprimieren_F_L23()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m));
        (await _fixture.Count(_user, run, bin, tape, 1m)).ShouldSucceed();

        var open = (await _fixture.Get(_user, run)).Value;
        (await _fixture.Compress(_user, run)).ShouldSucceed();
        var again = (await _fixture.Get(_user, run)).Value;

        open.OpenCountTotal.Should().Be(1);
        open.CanCompress.Should().BeTrue();
        open.CanBook.Should().BeFalse();
        open.Comparison.Single().CountedQuantity.Should().Be(8m);
        again.OpenCountTotal.Should().Be(0);
        again.CanBook.Should().BeTrue();
        again.Comparison.Single().CountedQuantity.Should().Be(9m);
    }

    [Fact]
    public async Task Ein_Artikel_ausserhalb_des_Artikelstamms_heisst_so_und_wird_nicht_korrigiert()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var gone = _fixture.Item("Entfernt");
        _fixture.Stock.Put(bin, gone, 2m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m));
        _fixture.Structure.Items.Items.RemoveAll(item => item.Id == gone);

        var shown = (await _fixture.Get(_user, run)).Value;

        var unknown = shown.Comparison.Single(row => row.ItemId == gone);
        unknown.ItemName.Should().Be(InventoryTexts.UnknownItem);
        unknown.CanCorrect.Should().BeFalse();
        shown.Comparison.Single(row => row.ItemId == tape).CanCorrect.Should().BeTrue();
        shown.CanBook.Should().BeTrue();
    }

    [Fact]
    public async Task Ein_verbuchter_Lauf_zeigt_die_festgehaltenen_Werte_und_keinen_heutigen_Bestand()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var box = _fixture.Item("Karton");
        var blanket = _fixture.Item("Decke");
        _fixture.Stock.Put(bin, tape, 10m);
        _fixture.Stock.Put(bin, box, 5m);
        _fixture.Stock.Put(bin, blanket, 4m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m), (bin, box, 5m));
        (await _fixture.Book(_user, run, Correction(bin, tape, 8m))).ShouldBeBooked();

        // Der Bestand ändert sich nach dem Verbuchen weiter; die Inventur zeigt, was damals galt.
        _fixture.Stock.Put(bin, tape, 3m);
        var shown = (await _fixture.Get(_user, run)).Value;

        shown.Status.Should().Be(3);
        shown.StatusText.Should().Be("verbucht");
        // «Nicht gezählt» («Decke») gibt es nur vor dem Verbuchen.
        shown.Comparison.Select(row => row.ItemName).Should().Equal("Karton", "Klebeband");
        var open = shown.Comparison[0];
        open.IsBooked.Should().BeFalse();
        open.SystemQuantity.Should().BeNull("für eine Zeile ohne Korrektur wurde nichts festgehalten");
        open.CorrectedQuantity.Should().BeNull();
        var booked = shown.Comparison[1];
        booked.IsBooked.Should().BeTrue();
        booked.CountedQuantity.Should().Be(8m);
        booked.SystemQuantity.Should().Be(10m);
        booked.CorrectedQuantity.Should().Be(8m);
        shown.Comparison.Should().OnlyContain(row => !row.CanCorrect);

        var line = shown.Lines.Single(row => row.ItemId == tape);
        line.MoveKind.Should().Be((int)StockMovementKind.Outbound);
        line.MoveKindText.Should().Be("Auslagerung");
        line.Status.Should().Be(3);
        line.StatusText.Should().Be("verbucht");
        shown.Lines.Single(row => row.ItemId == box).Status.Should().Be(2);

        shown.CanRename.Should().BeTrue("die Bezeichnung lässt sich jederzeit ändern (R-L45)");
        shown.CanAddCount.Should().BeFalse();
        shown.CanCompress.Should().BeFalse();
        shown.CanBook.Should().BeFalse();
    }

    // ---- Rechte und Bereich (R-L46) --------------------------------------------------------------

    [Fact]
    public async Task Wer_nur_ansehen_darf_liest_alles_und_aendert_nichts()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 10m);
        var run = await _fixture.Compressed(_user, (bin, tape, 8m));
        (await _fixture.Count(_user, run, bin, tape, 1m)).ShouldSucceed();
        var viewer = _fixture.Viewer(StructureFixture.DepartmentA);

        var shown = (await _fixture.Get(viewer, run)).Value;
        var counts = (await _fixture.Counts(viewer, run)).Value;

        shown.Comparison.Should().ContainSingle().Which.CanCorrect.Should().BeFalse();
        shown.CanRename.Should().BeFalse();
        shown.CanAddCount.Should().BeFalse();
        shown.CanCompress.Should().BeFalse();
        shown.CanBook.Should().BeFalse();
        counts.Items.Should().HaveCount(2).And.OnlyContain(count => !count.CanRemove);
        (await _fixture.Options(viewer)).Value.CanEdit.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_das_Recht_view_ist_jede_Abfrage_verboten()
    {
        var run = await _fixture.NewRun(_user);
        var stranger = _fixture.Stranger();

        (await _fixture.Get(stranger, run)).ShouldFailWith<ForbiddenError>();
        (await _fixture.Counts(stranger, run)).ShouldFailWith<ForbiddenError>();
        (await _fixture.Search(stranger)).ShouldFailWith<ForbiddenError>();
        (await _fixture.Options(stranger)).ShouldFailWith<ForbiddenError>();
    }

    [Fact]
    public async Task Der_Lauf_eines_anderen_Bereichs_ist_nicht_zu_sehen_ein_unbekannter_wird_nicht_gefunden()
    {
        var run = await _fixture.NewRun(_user);
        var other = _fixture.Viewer(StructureFixture.DepartmentB);
        var unsaved = InventoryRun.Create(InventoryRunId.New(), 99, "Nicht gespeichert", _fixture.Clock.Today, StructureFixture.DepartmentA, null);

        (await _fixture.Get(other, run)).ShouldFailWithRule(InventoryRuleNames.NotVisible);
        (await _fixture.Counts(other, run)).ShouldFailWithRule(InventoryRuleNames.NotVisible);
        (await _fixture.Counts(_user, unsaved)).ShouldFailWith<NotFoundError>();
        (await _fixture.Get(_fixture.Viewer(null), run)).ShouldSucceed();
    }

    // ---- Inventar Journal ------------------------------------------------------------------------

    [Fact]
    public async Task Das_Journal_zeigt_die_Seriennummer_und_blaettert_in_der_Reihenfolge_der_Erfassung_F_L31()
    {
        var bin = _fixture.Bin();
        var drill = _fixture.Item("Bohrmaschine");
        var run = await _fixture.NewRun(_user);
        for (var index = 1; index <= 5; index++)
        {
            _fixture.Clock.UtcNow = _fixture.Clock.UtcNow.AddMinutes(1);
            (await _fixture.Count(_user, run, bin, drill, 1m, $"SN-{index}")).ShouldSucceed();
        }

        var page = (await _fixture.Counts(_user, run, page: 2, pageSize: 2)).Value;

        page.TotalCount.Should().Be(5);
        page.Page.Should().Be(2);

        // Im Original zeigte die Spalte «Serien-Nr.» nichts.
        page.Items.Select(count => count.SerialNumber).Should().Equal("SN-3", "SN-4");
        page.Items.Should().OnlyContain(count =>
            count.ItemName == "Bohrmaschine"
            && count.ItemId == drill
            && count.LocationId == bin.Id.Value
            && count.LocationPath == BinPath
            && count.Quantity == 1m
            && count.Status == 1
            && count.StatusText == "erfasst"
            && count.CanRemove);
        (await _fixture.Counts(_user, run, page: 4, pageSize: 2)).Value.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Komprimierte_Zaehlungen_lassen_sich_im_Journal_nicht_mehr_loeschen()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var run = await _fixture.Compressed(_user, (bin, tape, 8m));
        _fixture.Clock.UtcNow = _fixture.Clock.UtcNow.AddMinutes(1);
        (await _fixture.Count(_user, run, bin, tape, 1m)).ShouldSucceed();

        var counts = (await _fixture.Counts(_user, run)).Value.Items;

        counts.Select(count => (count.Status, count.CanRemove)).Should().Equal((2, false), (1, true));
    }

    [Fact]
    public async Task Ein_uebernommener_Lauf_zeigt_Zaehlungen_ohne_Ort_als_Historie_C_088()
    {
        var tape = _fixture.Item("Klebeband");
        var at = new DateTimeOffset(2015, 12, 30, 9, 0, 0, TimeSpan.Zero);
        var run = InventoryRun.Import(InventoryRunId.New(), 3, "Inventur 2015", new DateOnly(2015, 12, 31), InventoryStatus.Booked, StructureFixture.DepartmentA, null, 3);
        run.AddCount(null, null, 1m, string.Empty, null, InventoryCountOrigin.Migration, at, legacyId: 12, countedByName: "MK", status: 3);
        run.AddCount(null, tape, 4m, "A-77", null, InventoryCountOrigin.Migration, at, legacyId: 11, countedByName: "MK", status: 3);
        _fixture.Runs.All.Add(run);

        var shown = (await _fixture.Get(_user, run)).Value;
        var counts = (await _fixture.Counts(_user, run)).Value;

        shown.Status.Should().Be(3);
        shown.IsHistory.Should().BeTrue();
        shown.CountTotal.Should().Be(2);
        shown.OpenCountTotal.Should().Be(0);
        shown.Comparison.Should().BeEmpty();
        shown.Lines.Should().BeEmpty();
        shown.CanAddCount.Should().BeFalse();
        shown.CanCompress.Should().BeFalse();
        shown.CanBook.Should().BeFalse();

        // Die Orte der Läufe 2012 bis 2019 gibt es nicht mehr; die Zählungen bleiben als Historie lesbar.
        counts.TotalCount.Should().Be(2);
        counts.Items.Should().OnlyContain(count =>
            count.LocationId == null && count.LocationPath == InventoryTexts.MissingLocation && count.Status == 3 && !count.CanRemove);
        counts.Items.Select(count => count.ItemName).Should().Equal("Klebeband", string.Empty);
        counts.Items[0].SerialNumber.Should().Be("A-77");
        counts.Items[1].ItemId.Should().BeNull();
    }

    [Fact]
    public async Task Ein_ohne_Verbuchung_abgeschlossener_Lauf_der_Altdaten_ist_nur_lesbar()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        _fixture.Stock.Put(bin, tape, 6m);
        var run = InventoryRun.Import(InventoryRunId.New(), 5, "Inventur 2018", new DateOnly(2018, 12, 31), InventoryStatus.ClosedWithoutBooking, StructureFixture.DepartmentA, null, 5);
        run.ImportLine(bin.Id, tape, 4m, 2, null, null, null, null, 21);
        _fixture.Runs.All.Add(run);

        var shown = (await _fixture.Get(_user, run)).Value;

        shown.Status.Should().Be(4);
        shown.StatusText.Should().Be("Abgeschlossen ohne Verbuchung");
        var row = shown.Comparison.Should().ContainSingle().Subject;
        row.CountedQuantity.Should().Be(4m);
        row.SystemQuantity.Should().BeNull();
        row.CanCorrect.Should().BeFalse();
        shown.CanBook.Should().BeFalse();
        shown.CanAddCount.Should().BeFalse();
        (await _fixture.Book(_user, run, Correction(bin, tape, 4m))).ShouldFailWithRule(InventoryRuleNames.HistoryReadOnly);
    }

    // ---- Suchen (R-L46) --------------------------------------------------------------------------

    [Fact]
    public async Task Der_Administrator_findet_ohne_Bereich_alle_Laeufe_nach_Bezeichnung_sortiert_F_L21()
    {
        await _fixture.NewRun(_user, "Jahresinventur");
        await _fixture.NewRun(_fixture.Editor(StructureFixture.DepartmentB), "basel Herbst");
        await _fixture.NewRun(_fixture.Administrator(), "Zentral");
        var administrator = _fixture.Administrator(StructureFixture.DepartmentB);

        var all = (await _fixture.Search(administrator)).Value;
        var one = (await _fixture.Search(administrator, department: StructureFixture.DepartmentA)).Value;

        // Im Original fand die Suche ohne Bereich nichts.
        all.TotalCount.Should().Be(3);
        all.Items.Select(row => row.Name).Should().Equal("basel Herbst", "Jahresinventur", "Zentral");
        all.Items.Select(row => row.DepartmentName).Should().Equal("Basel", "Zürich", string.Empty);
        all.Items.Select(row => row.Number).Should().Equal(8, 7, 9);
        all.Items.Should().OnlyContain(row => row.Status == 1 && row.StatusText == "erfasst" && row.Date == _fixture.Clock.Today);
        one.Items.Should().ContainSingle().Which.DepartmentId.Should().Be(StructureFixture.DepartmentA);
        (await _fixture.Search(_fixture.Viewer(null))).Value.TotalCount.Should().Be(3, "ohne Bereich entscheidet nur das Recht");
    }

    [Fact]
    public async Task Ein_Nicht_Administrator_sucht_immer_in_seinem_Bereich()
    {
        await _fixture.NewRun(_user, "Jahresinventur");
        await _fixture.NewRun(_fixture.Editor(StructureFixture.DepartmentB), "Basel Herbst");

        var own = (await _fixture.Search(_user)).Value;
        var foreign = (await _fixture.Search(_user, department: StructureFixture.DepartmentB)).Value;

        own.Items.Should().ContainSingle().Which.Name.Should().Be("Jahresinventur");
        foreign.Items.Should().ContainSingle().Which.Name.Should().Be("Jahresinventur", "der gewünschte fremde Bereich wird übergangen");
        _fixture.Runs.LastSearch!.DepartmentId.Should().Be(StructureFixture.DepartmentA);
    }

    [Fact]
    public async Task Die_Suche_filtert_nach_Bezeichnung_mit_Apostroph_Datum_und_Status_F_L21_F_L30()
    {
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var first = await _fixture.NewRun(_user, "Inventur d'été");
        _fixture.Clock.UtcNow = _fixture.Clock.UtcNow.AddDays(3);
        var second = await _fixture.NewRun(_user, "Jahresinventur 2026");
        (await _fixture.Count(_user, second, bin, tape, 1m)).ShouldSucceed();
        (await _fixture.Compress(_user, second)).ShouldSucceed();

        // Ein Apostroph brach im Original die Abfrage ab.
        (await _fixture.Search(_user, name: "d'é")).Value.Items.Should().ContainSingle().Which.Id.Should().Be(first.Id.Value);
        (await _fixture.Search(_user, name: "  INVENTUR ")).Value.TotalCount.Should().Be(2);
        _fixture.Runs.LastSearch!.Name.Should().Be("INVENTUR");
        (await _fixture.Search(_user, name: "   ")).Value.TotalCount.Should().Be(2);
        _fixture.Runs.LastSearch!.Name.Should().BeNull();

        // Das Datum filtert nur, wenn es gesetzt ist (im Original filterte es immer, auch ohne Häkchen).
        (await _fixture.Search(_user, date: second.InventoryDate)).Value.Items.Should().ContainSingle().Which.Id.Should().Be(second.Id.Value);
        (await _fixture.Search(_user, date: second.InventoryDate.AddDays(1))).Value.Items.Should().BeEmpty();
        (await _fixture.Search(_user)).Value.TotalCount.Should().Be(2);

        var compressed = (await _fixture.Search(_user, status: 2)).Value.Items.Should().ContainSingle().Subject;
        compressed.Id.Should().Be(second.Id.Value);
        compressed.StatusText.Should().Be("komprimiert, vorbereitet für Verbuchung");
        (await _fixture.Search(_user, status: 3)).Value.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Suche_blaettert()
    {
        foreach (var name in new[] { "C", "A", "B" })
        {
            await _fixture.NewRun(_user, name);
        }

        var second = (await _fixture.Search(_user, page: 2, pageSize: 2)).Value;

        second.TotalCount.Should().Be(3);
        second.Page.Should().Be(2);
        second.Items.Should().ContainSingle().Which.Name.Should().Be("C");
    }

    // ---- Vorgaben --------------------------------------------------------------------------------

    [Fact]
    public async Task Der_Administrator_waehlt_den_Bereich_alle_anderen_haben_ihren()
    {
        _fixture.Structure.Names.Departments.Add(new WarehouseDepartment(Guid.NewGuid(), null, 3, "Aufgehoben", true, []));

        var administrator = (await _fixture.Options(_fixture.Administrator(StructureFixture.DepartmentB))).Value;
        var editor = (await _fixture.Options(_user)).Value;

        administrator.CanEdit.Should().BeTrue();
        administrator.CanChooseDepartment.Should().BeTrue();
        administrator.DepartmentId.Should().Be(StructureFixture.DepartmentB, "vorbelegt ist der eigene Bereich");
        administrator.Departments.Select(department => department.Name).Should().Equal("Basel", "Zürich");
        editor.CanEdit.Should().BeTrue();
        editor.CanChooseDepartment.Should().BeFalse();
        editor.DepartmentId.Should().Be(StructureFixture.DepartmentA);
        editor.Departments.Should().ContainSingle().Which.Should().Be(new InventoryDepartmentDto(StructureFixture.DepartmentA, "Zürich"));
    }

    // ---- Prüfung der Anfragen --------------------------------------------------------------------

    [Fact]
    public void Die_Abfragen_pruefen_Seite_Seitengroesse_Status_und_Ids()
    {
        var search = new SearchInventoryRunsValidator();
        search.Validate(new SearchInventoryRuns(null, null, null, null)).IsValid.Should().BeTrue();
        search.Validate(new SearchInventoryRuns(StructureFixture.DepartmentA, "Jahr", new DateOnly(2026, 12, 8), 4, 100_000, 200)).IsValid.Should().BeTrue();
        search.Validate(new SearchInventoryRuns(Guid.Empty, null, null, null)).IsValid.Should().BeFalse();
        search.Validate(new SearchInventoryRuns(null, new string('x', 201), null, null)).IsValid.Should().BeFalse();
        search.Validate(new SearchInventoryRuns(null, null, null, 0)).IsValid.Should().BeFalse();
        search.Validate(new SearchInventoryRuns(null, null, null, 5)).IsValid.Should().BeFalse();
        search.Validate(new SearchInventoryRuns(null, null, null, null, 0)).IsValid.Should().BeFalse();
        search.Validate(new SearchInventoryRuns(null, null, null, null, 100_001)).IsValid.Should().BeFalse();
        search.Validate(new SearchInventoryRuns(null, null, null, null, 1, 0)).IsValid.Should().BeFalse();
        search.Validate(new SearchInventoryRuns(null, null, null, null, 1, 201)).IsValid.Should().BeFalse();

        new GetInventoryRunValidator().Validate(new GetInventoryRun(Guid.Empty)).IsValid.Should().BeFalse();
        new GetInventoryRunValidator().Validate(new GetInventoryRun(Guid.NewGuid())).IsValid.Should().BeTrue();

        var counts = new ListInventoryCountsValidator();
        counts.Validate(new ListInventoryCounts(Guid.NewGuid())).IsValid.Should().BeTrue();
        counts.Validate(new ListInventoryCounts(Guid.Empty)).IsValid.Should().BeFalse();
        counts.Validate(new ListInventoryCounts(Guid.NewGuid(), 0)).IsValid.Should().BeFalse();
        counts.Validate(new ListInventoryCounts(Guid.NewGuid(), 1, 201)).IsValid.Should().BeFalse();
    }
}
