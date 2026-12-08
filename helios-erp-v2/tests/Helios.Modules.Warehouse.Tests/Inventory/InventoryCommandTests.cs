using FluentAssertions;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Tests.Inventory;

/// <summary>
/// Befehle der Maske «Lager Inventur» ohne das Verbuchen (Paket LN; Entwurf «Lager» R-L40 bis R-L42, R-L45):
/// anlegen, umbenennen, Zählung von Hand, löschen, komprimieren, <see cref="IInventoryCountWriter"/>.
/// </summary>
public sealed class InventoryCommandTests
{
    private readonly InventoryFixture _fixture = new();

    // ---- Neu (R-L40) -----------------------------------------------------------------------------

    [Fact]
    public async Task Neuer_Lauf_beginnt_im_Status_1_mit_heute_und_dem_Bereich_des_Benutzers_F_L20()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);

        var run = await _fixture.NewRun(user, "  Jahresinventur 2026 ");

        run.Status.Should().Be(InventoryStatus.Captured, "im Original Status 0");
        run.InventoryDate.Should().Be(_fixture.Clock.Today, "im Original 1.1.1900");
        run.DepartmentId.Should().Be(StructureFixture.DepartmentA);
        run.Name.Should().Be("Jahresinventur 2026");
        run.Number.Should().Be(7, "der Zähler inventory-number steht nach der Übernahme auf 7");
        run.CreatedByUserId.Should().Be(user.Id!.Value.Value);
        _fixture.Runs.NumbersTaken.Should().Be(1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Ohne_Bezeichnung_entsteht_kein_Lauf_und_keine_Nummer_wird_verbraucht(string name)
    {
        var result = await _fixture.Create(_fixture.Editor(StructureFixture.DepartmentA), name);

        result.ShouldFailWithRule(WarehouseRuleNames.InventoryNameRequired);
        _fixture.Runs.All.Should().BeEmpty();
        _fixture.Runs.NumbersTaken.Should().Be(0);
    }

    [Fact]
    public async Task Bezeichnung_ueber_200_Zeichen_wird_abgelehnt()
    {
        var result = await _fixture.Create(_fixture.Editor(StructureFixture.DepartmentA), new string('x', 201));

        result.ShouldFailWithRule(WarehouseRuleNames.InventoryNameRequired);
        new CreateInventoryRunValidator().Validate(new CreateInventoryRun(new string('x', 201))).IsValid.Should().BeFalse();
        new CreateInventoryRunValidator().Validate(new CreateInventoryRun(new string('x', 200))).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_das_Recht_edit_ist_jeder_Befehl_verboten()
    {
        var editor = _fixture.Editor(StructureFixture.DepartmentA);
        var viewer = _fixture.Viewer(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(editor);
        var countId = (await _fixture.Count(editor, run, bin, item, 2m)).Value;

        (await _fixture.Create(viewer, "Zweite")).ShouldFailWith<ForbiddenError>();
        (await _fixture.Rename(viewer, run, "Neu")).ShouldFailWith<ForbiddenError>();
        (await _fixture.Count(viewer, run, bin, item, 1m)).ShouldFailWith<ForbiddenError>();
        (await _fixture.RemoveCount(viewer, run, countId)).ShouldFailWith<ForbiddenError>();
        (await _fixture.Compress(viewer, run)).ShouldFailWith<ForbiddenError>();
        (await _fixture.Book(viewer, run, InventoryFixture.Correction(bin, item, 1m))).ShouldFailWith<ForbiddenError>();

        run.Name.Should().Be("Jahresinventur");
        run.Counts.Should().ContainSingle();
        run.Status.Should().Be(InventoryStatus.Captured);
    }

    [Fact]
    public async Task Ein_Lauf_eines_anderen_Bereichs_laesst_sich_nicht_aendern_R_L46()
    {
        var run = await _fixture.NewRun(_fixture.Editor(StructureFixture.DepartmentA));
        var other = _fixture.Editor(StructureFixture.DepartmentB);

        (await _fixture.Rename(other, run, "Fremd")).ShouldFailWithRule(InventoryRuleNames.NotVisible);
        (await _fixture.Compress(other, run)).ShouldFailWithRule(InventoryRuleNames.NotVisible);
        (await _fixture.Get(other, run)).ShouldFailWithRule(InventoryRuleNames.NotVisible);

        // Der Administrator sieht und ändert jeden Lauf.
        (await _fixture.Rename(_fixture.Administrator(), run, "Vom Administrator")).ShouldSucceed();
        run.Name.Should().Be("Vom Administrator");
    }

    [Fact]
    public async Task Unbekannter_Lauf_wird_nicht_gefunden()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var run = InventoryRun.Create(InventoryRunId.New(), 99, "Nicht gespeichert", _fixture.Clock.Today, StructureFixture.DepartmentA, null);

        (await _fixture.Rename(user, run, "Neu")).ShouldFailWith<NotFoundError>();
        (await _fixture.Get(user, run)).ShouldFailWith<NotFoundError>();
    }

    // ---- Bezeichnung ändern (R-L45) --------------------------------------------------------------

    [Fact]
    public async Task Bezeichnung_laesst_sich_jederzeit_aendern_auch_nach_dem_Verbuchen_R_L45()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, item, 5m);
        var run = await _fixture.Compressed(user, (bin, item, 4m));
        (await _fixture.Book(user, run, InventoryFixture.Correction(bin, item, 4m))).ShouldBeBooked();
        run.Status.Should().Be(InventoryStatus.Booked);

        (await _fixture.Rename(user, run, " Inventur Dezember ")).ShouldSucceed();

        run.Name.Should().Be("Inventur Dezember");
        run.Status.Should().Be(InventoryStatus.Booked);
    }

    [Fact]
    public async Task Bezeichnung_aendern_mit_alter_Versionsmarke_ist_ein_Konflikt()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var run = await _fixture.NewRun(user);

        (await _fixture.Rename(user, run, "Neu", version: run.Version + 1)).ShouldFailWith<ConflictError>();
        (await _fixture.Rename(user, run, " ")).ShouldFailWithRule(WarehouseRuleNames.InventoryNameRequired);

        run.Name.Should().Be("Jahresinventur");
    }

    // ---- Zählung von Hand (R-L41, A-L12) -----------------------------------------------------------

    [Fact]
    public async Task Zaehlung_von_Hand_haelt_Ort_Artikel_Menge_Benutzer_und_Zeit_fest()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(user);

        var added = await _fixture.Count(user, run, bin, item, 12.5m, " SN-1 ");

        added.ShouldSucceed();
        var count = run.Counts.Should().ContainSingle().Subject;
        count.Id.Should().Be(added.Value);
        count.LocationId.Should().Be(bin.Id);
        count.ItemId.Should().Be(item);
        count.Quantity.Should().Be(12.5m);
        count.SerialNumber.Should().Be("SN-1");
        count.Status.Should().Be(1);
        count.Origin.Should().Be(InventoryCountOrigin.Hand);
        count.CountedByUserId.Should().Be(user.Id!.Value.Value);
        count.CountedAt.Should().Be(_fixture.Clock.UtcNow);
        run.Status.Should().Be(InventoryStatus.Captured);
    }

    [Fact]
    public async Task Gezaehlt_wird_auch_an_Container_und_Liftvan_und_mit_Menge_0_F_L18()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var container = _fixture.Container(bin, "C-17");
        var liftvan = _fixture.Liftvan(container, "LV-3");
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(user);

        (await _fixture.Count(user, run, container, item, 3m)).ShouldSucceed();
        (await _fixture.Count(user, run, liftvan, item, 0m)).ShouldSucceed();

        run.Counts.Select(count => count.LocationId).Should().Equal(container.Id, liftvan.Id);
    }

    [Fact]
    public async Task Gezaehlt_wird_nur_an_Fach_Container_oder_Liftvan_im_Lager_des_Bereichs_der_Inventur()
    {
        var user = _fixture.Administrator(StructureFixture.DepartmentA);
        var chain = _fixture.Structure.Chain("Zürich", StructureFixture.DepartmentA);
        var foreignBin = _fixture.Bin("Basel", StructureFixture.DepartmentB);
        var checkedOut = _fixture.Structure.Child(null, StorageLocationKind.Container, "Container", "C-99");
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(user);

        (await _fixture.Count(user, run, chain.Rack, item, 1m)).ShouldFailWithRule(InventoryRuleNames.LocationInvalid);
        (await _fixture.Count(user, run, chain.Warehouse, item, 1m)).ShouldFailWithRule(InventoryRuleNames.LocationInvalid);
        (await _fixture.Count(user, run, foreignBin, item, 1m)).ShouldFailWithRule(InventoryRuleNames.LocationInvalid);
        (await _fixture.Count(user, run, checkedOut, item, 1m)).ShouldFailWithRule(InventoryRuleNames.LocationInvalid);
        (await _fixture.CountAt(user, run, Guid.NewGuid(), item, 1m)).ShouldFailWith<NotFoundError>();

        run.Counts.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_Lauf_ohne_Bereich_zaehlt_in_jedem_Lagerhaus()
    {
        var administrator = _fixture.Administrator();
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(administrator);
        run.DepartmentId.Should().BeNull();

        (await _fixture.Count(administrator, run, _fixture.Bin("Zürich"), item, 1m)).ShouldSucceed();
        (await _fixture.Count(administrator, run, _fixture.Bin("Basel", StructureFixture.DepartmentB), item, 1m)).ShouldSucceed();
    }

    [Fact]
    public async Task Zaehlung_mit_unbekanntem_Artikel_oder_ungueltiger_Menge_wird_abgelehnt()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(user);

        (await _fixture.Count(user, run, bin, Guid.NewGuid(), 1m)).ShouldFailWithRule(WarehouseRuleNames.BookingItemUnavailable);
        (await _fixture.Count(user, run, bin, item, -1m)).ShouldFailWithRule(WarehouseRuleNames.InventoryCountInvalid);
        (await _fixture.Count(user, run, bin, item, 1.005m)).ShouldFailWithRule(WarehouseRuleNames.InventoryCountInvalid);

        run.Counts.Should().BeEmpty();
        var validator = new AddInventoryCountValidator();
        validator.Validate(new AddInventoryCount(run.Id.Value, bin.Id.Value, item, -1m, null)).IsValid.Should().BeFalse();
        validator.Validate(new AddInventoryCount(run.Id.Value, bin.Id.Value, item, 1.005m, null)).IsValid.Should().BeFalse();
        validator.Validate(new AddInventoryCount(run.Id.Value, Guid.Empty, item, 1m, null)).IsValid.Should().BeFalse();
        validator.Validate(new AddInventoryCount(run.Id.Value, bin.Id.Value, item, 0m, new string('s', 101))).IsValid.Should().BeFalse();
        validator.Validate(new AddInventoryCount(run.Id.Value, bin.Id.Value, item, 0m, "SN")).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Eine_Seriennummer_zaehlt_je_Lauf_einmal_R_L41()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var item = _fixture.Item("Hubwagen");
        var run = await _fixture.NewRun(user);
        var second = await _fixture.NewRun(user, "Zweiter Lauf");
        (await _fixture.Count(user, run, bin, item, 1m, "SN-1")).ShouldSucceed();

        (await _fixture.Count(user, run, bin, item, 1m, "sn-1")).ShouldFailWithRule(WarehouseRuleNames.InventorySerialDuplicate);
        (await _fixture.Count(user, second, bin, item, 1m, "SN-1")).ShouldSucceed();

        run.Counts.Should().ContainSingle();
    }

    [Fact]
    public async Task Nur_erfasste_Zaehlungen_lassen_sich_loeschen_R_L41()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(user);
        var first = (await _fixture.Count(user, run, bin, item, 2m)).Value;
        var second = (await _fixture.Count(user, run, bin, item, 3m)).Value;

        (await _fixture.RemoveCount(user, run, first)).ShouldSucceed();
        run.Counts.Should().ContainSingle().Which.Id.Should().Be(second);

        (await _fixture.Compress(user, run)).ShouldSucceed();
        (await _fixture.RemoveCount(user, run, second)).ShouldFailWithRule(WarehouseRuleNames.InventoryCountNotRemovable);
        (await _fixture.RemoveCount(user, run, Guid.NewGuid())).ShouldFailWithRule(WarehouseRuleNames.InventoryCountNotFound);
        run.Lines.Should().ContainSingle().Which.CountedQuantity.Should().Be(3m);
    }

    [Fact]
    public async Task Nach_dem_Verbuchen_wird_nicht_mehr_gezaehlt()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var item = _fixture.Item("Karton");
        var run = await _fixture.Compressed(user, (bin, item, 4m));
        (await _fixture.Book(user, run, InventoryFixture.Correction(bin, item, 4m))).ShouldBeBooked();

        (await _fixture.Count(user, run, bin, item, 1m)).ShouldFailWithRule(WarehouseRuleNames.InventoryClosed);
        (await _fixture.Compress(user, run)).ShouldFailWithRule(WarehouseRuleNames.InventoryClosed);

        run.Counts.Should().ContainSingle();
    }

    // ---- Komprimieren (R-L42) ----------------------------------------------------------------------

    [Fact]
    public async Task Komprimieren_summiert_je_Ort_und_Artikel_und_ist_wiederholbar_F_L23()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var other = _fixture.Bin("Oerlikon");
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(user);
        (await _fixture.Count(user, run, bin, item, 2m)).ShouldSucceed();
        (await _fixture.Count(user, run, bin, item, 3m)).ShouldSucceed();
        (await _fixture.Count(user, run, other, item, 1m)).ShouldSucceed();

        (await _fixture.Compress(user, run)).ShouldSucceed();

        run.Status.Should().Be(InventoryStatus.Compressed);
        run.Lines.Should().HaveCount(2);
        run.Lines.Single(line => line.LocationId == bin.Id).CountedQuantity.Should().Be(5m);
        run.Counts.Should().OnlyContain(count => count.Status == 2 && count.LineId != null);

        // Im Original war «Inventardaten komprimieren» nach dem ersten Mal gesperrt: Nachzählungen blieben liegen.
        (await _fixture.Count(user, run, bin, item, 4m)).ShouldSucceed();
        (await _fixture.Compress(user, run)).ShouldSucceed();

        run.Status.Should().Be(InventoryStatus.Compressed);
        run.Lines.Should().HaveCount(2);
        run.Lines.Single(line => line.LocationId == bin.Id).CountedQuantity.Should().Be(9m);
        run.Counts.Should().OnlyContain(count => count.Status == 2);
    }

    [Fact]
    public async Task Komprimieren_ohne_erfasste_Zaehlung_oder_mit_alter_Versionsmarke_scheitert()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(user);

        (await _fixture.Compress(user, run)).ShouldFailWithRule(WarehouseRuleNames.InventoryNothingToCompress);

        (await _fixture.Count(user, run, bin, item, 2m)).ShouldSucceed();
        (await _fixture.Compress(user, run, version: run.Version + 1)).ShouldFailWith<ConflictError>();
        run.Status.Should().Be(InventoryStatus.Captured);

        (await _fixture.Compress(user, run)).ShouldSucceed();
        (await _fixture.Compress(user, run)).ShouldFailWithRule(WarehouseRuleNames.InventoryNothingToCompress);
    }

    // ---- IInventoryCountWriter (Entwurf «Lager» 6.6) -------------------------------------------------

    [Fact]
    public async Task Der_Writer_fuegt_Zaehlungen_mit_Herkunft_Scanner_an()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(user);
        var scannerUser = Guid.NewGuid();

        var added = await _fixture.Writer().AddAsync(
            run.Id.Value,
            [new InventoryCountInput(bin.Id.Value, item, 2m, "SN-1"), new InventoryCountInput(bin.Id.Value, item, 5m, null)],
            scannerUser,
            CancellationToken.None);

        added.ShouldSucceed();
        added.Value.Should().Equal(run.Counts.Select(count => count.Id));
        run.Counts.Should().HaveCount(2).And.OnlyContain(count => count.Origin == InventoryCountOrigin.Scanner && count.CountedByUserId == scannerUser);
    }

    [Fact]
    public async Task Der_Writer_fuegt_alle_Zaehlungen_an_oder_keine()
    {
        var user = _fixture.Editor(StructureFixture.DepartmentA);
        var bin = _fixture.Bin();
        var rack = _fixture.Structure.Chain("Oerlikon", StructureFixture.DepartmentA).Rack;
        var item = _fixture.Item("Karton");
        var run = await _fixture.NewRun(user);
        var writer = _fixture.Writer();

        var duplicate = await writer.AddAsync(
            run.Id.Value,
            [new InventoryCountInput(bin.Id.Value, item, 1m, "SN-1"), new InventoryCountInput(bin.Id.Value, item, 1m, "SN-1")],
            null,
            CancellationToken.None);
        var wrongPlace = await writer.AddAsync(
            run.Id.Value,
            [new InventoryCountInput(bin.Id.Value, item, 1m, null), new InventoryCountInput(rack.Id.Value, item, 1m, null)],
            null,
            CancellationToken.None);
        var unknownItem = await writer.AddAsync(
            run.Id.Value,
            [new InventoryCountInput(bin.Id.Value, item, 1m, null), new InventoryCountInput(bin.Id.Value, Guid.NewGuid(), 1m, null)],
            null,
            CancellationToken.None);
        var nothing = await writer.AddAsync(run.Id.Value, [], null, CancellationToken.None);
        var unknownRun = await writer.AddAsync(Guid.NewGuid(), [new InventoryCountInput(bin.Id.Value, item, 1m, null)], null, CancellationToken.None);

        duplicate.ShouldFailWithRule(WarehouseRuleNames.InventorySerialDuplicate);
        wrongPlace.ShouldFailWithRule(InventoryRuleNames.LocationInvalid);
        unknownItem.ShouldFailWithRule(WarehouseRuleNames.BookingItemUnavailable);
        nothing.ShouldFailWithRule(InventoryRuleNames.TooManyRows);
        unknownRun.ShouldFailWith<NotFoundError>();
        run.Counts.Should().BeEmpty();
    }
}
