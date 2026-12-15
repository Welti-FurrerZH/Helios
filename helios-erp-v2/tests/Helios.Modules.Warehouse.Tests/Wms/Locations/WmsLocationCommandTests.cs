using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Locations;

/// <summary>Befehle und Abfragen an Lagerorten des WMS (WR-30 bis WR-35; Teil 2 WR-M70 bis WR-M73).</summary>
public sealed class WmsLocationCommandTests
{
    private readonly StructureFixture _structure = new();

    private ICurrentUser Binner => _structure.With(WarehousePermissions.StockView, WmsPermissions.LocationsEdit, WmsPermissions.LocationsDeleteBins);

    // ---- WMS-Angaben ------------------------------------------------------------------------------

    [Fact]
    public async Task Setzt_Kuerzel_Masse_und_Paletten_und_markiert_das_Lagerhaus()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);

        (await Set(chain.Warehouse, "H1", isWmsWarehouse: true)).IsSuccess.Should().BeTrue();
        (await Set(chain.Rack, "R01", pallets: 12)).IsSuccess.Should().BeTrue();
        (await Set(chain.Bin, "01-00", length: 120m, width: 80m, height: 180m)).IsSuccess.Should().BeTrue();

        chain.Warehouse.IsWmsWarehouse.Should().BeTrue();
        chain.Rack.PalletCapacity.Should().Be(12);
        chain.Bin.Abbreviation.Should().Be("01-00");
        chain.Bin.BinLengthCm.Should().Be(120m);
    }

    [Fact]
    public async Task Kuerzel_ist_unter_Geschwistern_eindeutig_ohne_Gross_Klein()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);
        var other = _structure.Child(chain.Rack, StorageLocationKind.Bin, "F2", shareDepartment: StructureFixture.DepartmentA);
        (await Set(chain.Bin, "01-00")).IsSuccess.Should().BeTrue();

        var result = await Set(other, "01-00".ToUpperInvariant());
        var lower = await Set(chain.Floor, "eg");
        var anotherRack = _structure.Child(chain.Floor, StorageLocationKind.Rack, "R2");
        var sameNameElsewhere = WmsChains.Bin(_structure, anotherRack, "x");

        result.ShouldFailWithRule(WmsRuleNames.LocationAbbreviationExists);
        lower.IsSuccess.Should().BeTrue();
        (await Set(sameNameElsewhere, "01-00")).IsSuccess.Should().BeTrue("im anderen Regal darf dasselbe Kürzel stehen");
    }

    [Fact]
    public async Task Regeln_je_Art_kommen_aus_dem_Ort()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);

        (await Set(chain.Rack, "R-1")).ShouldFailWithRule(WmsRuleNames.LocationAbbreviationDash);
        (await Set(chain.Rack, "R1", length: 1m)).ShouldFailWithRule(WmsRuleNames.LocationDimensionsNotAllowed);
        (await Set(chain.Bin, "01", pallets: 3)).ShouldFailWithRule(WmsRuleNames.LocationPalletsNotAllowed);
        (await Set(chain.Floor, "00", isWmsWarehouse: true)).ShouldFailWithRule(WmsRuleNames.LocationWmsFlagNotAllowed);
    }

    [Fact]
    public async Task WMS_Angaben_verlangen_das_Recht_wmsbins()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);

        var result = await Set(chain.Rack, "R01", user: _structure.Editor(StructureFixture.DepartmentA));

        result.ShouldFailWith<ForbiddenError>();
        chain.Rack.Abbreviation.Should().BeEmpty();
    }

    // ---- Fächer generieren ----------------------------------------------------------------------

    [Fact]
    public async Task Fachgenerator_legt_mit_den_Vorgaben_118_Faecher_mit_Massen_an()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);
        var before = _structure.Store.All.Count;

        var result = await Generate(chain.Rack, plan: null, dryRun: false);

        result.IsSuccess.Should().BeTrue();
        result.Value.Count.Should().Be(118);
        result.Value.SkippedCount.Should().Be(0);
        _structure.Store.All.Should().HaveCount(before + 118);
        var bin = _structure.Store.All.Single(location => location.Name == "07-10");
        bin.Kind.Should().Be(StorageLocationKind.Bin);
        bin.ParentId.Should().Be(chain.Rack.Id);
        bin.Abbreviation.Should().Be("07-10");
        (bin.BinLengthCm, bin.BinWidthCm, bin.BinHeightCm).Should().Be((120m, 80m, 180m));
        bin.Shares.Select(share => share.DepartmentId).Should().Contain(StructureFixture.DepartmentA, "R-L06: Freigabe für den Bereich des Benutzers");
    }

    [Fact]
    public async Task Fachgenerator_ueberspringt_vorhandene_Namen_und_die_Vorschau_aendert_nichts()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);
        _structure.Child(chain.Rack, StorageLocationKind.Bin, "01-00");
        var before = _structure.Store.All.Count;

        var preview = await Generate(chain.Rack, new RackBinPlanInput(BinFrom: 1, BinTo: 2), dryRun: true);

        preview.Value.DryRun.Should().BeTrue();
        preview.Value.Count.Should().Be(3);
        preview.Value.SkippedCount.Should().Be(1);
        preview.Value.Lines.Should().Contain(line => line.Name == "01-00" && !line.Done && line.Rule == WmsLocationRuleNames.BinNameExists);
        preview.Value.Lines.Where(line => line.Done).Should().OnlyContain(line => line.LocationId == null);
        _structure.Store.All.Should().HaveCount(before);
    }

    [Fact]
    public async Task Fachgenerator_ueberspringt_ein_vorhandenes_Kuerzel_unter_anderem_Namen()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);
        var named = _structure.Child(chain.Rack, StorageLocationKind.Bin, "Fach A", shareDepartment: StructureFixture.DepartmentA);
        named.SetWmsAttributes("01-00", null, null, null, null);
        var padded = _structure.Child(chain.Rack, StorageLocationKind.Bin, "Fach B", shareDepartment: StructureFixture.DepartmentA);
        padded.SetWmsAttributes(" 01-10 ", null, null, null, null);
        var before = _structure.Store.All.Count;

        var result = await Generate(chain.Rack, new RackBinPlanInput(BinFrom: 1, BinTo: 2), dryRun: false);

        result.IsSuccess.Should().BeTrue();
        result.Value.Count.Should().Be(2);
        result.Value.SkippedCount.Should().Be(2);
        result.Value.Lines.Should().Contain(line => line.Name == "01-00" && !line.Done && line.Rule == WmsRuleNames.LocationAbbreviationExists);
        result.Value.Lines.Should().Contain(line => line.Name == "01-10" && !line.Done && line.Rule == WmsRuleNames.LocationAbbreviationExists);
        _structure.Store.All.Should().HaveCount(before + 2);
        _structure.Store.All
            .Where(location => location.ParentId == chain.Rack.Id && !location.IsDeleted && location.Abbreviation.Length > 0)
            .GroupBy(location => location.Abbreviation, StringComparer.OrdinalIgnoreCase)
            .Should().OnlyContain(group => group.Count() == 1, "WR-32: ein Kürzel je Regal");
    }

    [Fact]
    public async Task Fachgenerator_nur_im_Regal_und_mit_Grenze()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);

        (await Generate(chain.Floor, null, false)).ShouldFailWithRule(WmsLocationRuleNames.NotRack);
        (await Generate(chain.Rack, new RackBinPlanInput(BinFrom: 0, BinTo: 99, LevelFrom: 0, LevelTo: 99, LevelStep: 1), false))
            .ShouldFailWithRule(WmsRuleNames.RackBinPlanTooLarge);
        (await Generate(chain.Rack, new RackBinPlanInput(BinFrom: 5, BinTo: 1), false)).ShouldFailWithRule(WmsRuleNames.RackBinPlanInvalid);
    }

    // ---- Fächer löschen -------------------------------------------------------------------------

    [Fact]
    public async Task Faecher_loeschen_nur_leere_die_uebrigen_mit_Grund()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);
        var empty = WmsChains.Bin(_structure, chain.Rack, "02-00");
        var withSerials = WmsChains.Bin(_structure, chain.Rack, "03-00");
        var occupied = WmsChains.Bin(_structure, chain.Rack, "04-00");
        var withChild = WmsChains.Bin(_structure, chain.Rack, "05-00");
        _structure.Child(withChild, StorageLocationKind.Container, "C1", number: "C1");
        _structure.Stock.Put(chain.Bin, Guid.NewGuid(), 3m);
        _structure.Occupancies.Put(occupied, Guid.NewGuid(), 15_000_001, 1m);
        var usage = new FakeLocationUsage();
        usage.WithSerials.Add(withSerials.Id);

        var result = await Delete(chain.Rack, dryRun: false, usage);

        result.IsSuccess.Should().BeTrue();
        result.Value.Count.Should().Be(1);
        result.Value.SkippedCount.Should().Be(4);
        empty.IsDeleted.Should().BeTrue();
        new[] { chain.Bin, withSerials, occupied, withChild }.Should().OnlyContain(bin => !bin.IsDeleted);
        result.Value.Lines.Single(line => line.LocationId == chain.Bin.Id.Value).Rule.Should().Be(WarehouseRuleNames.LocationHasStock);
        result.Value.Lines.Single(line => line.LocationId == withSerials.Id.Value).Rule.Should().Be(WmsLocationRuleNames.HasSerials);
        result.Value.Lines.Single(line => line.LocationId == occupied.Id.Value).Rule.Should().Be(WarehouseRuleNames.LocationHasOccupancy);
        result.Value.Lines.Single(line => line.LocationId == withChild.Id.Value).Rule.Should().Be(WarehouseRuleNames.LocationHasChildren);
    }

    [Fact]
    public async Task Faecher_loeschen_Vorschau_aendert_nichts_und_braucht_das_Recht()
    {
        var chain = _structure.Chain("Lager", StructureFixture.DepartmentA);

        var preview = await Delete(chain.Rack, dryRun: true, new FakeLocationUsage());
        var forbidden = await Delete(chain.Rack, dryRun: false, new FakeLocationUsage(), _structure.With(WmsPermissions.LocationsEdit));

        preview.Value.Count.Should().Be(1);
        chain.Bin.IsDeleted.Should().BeFalse();
        forbidden.ShouldFailWith<ForbiddenError>();
        chain.Bin.IsDeleted.Should().BeFalse();
    }

    // ---- Platzcode, Etiketten -------------------------------------------------------------------

    [Fact]
    public async Task Platzcode_nur_fuer_ein_Fach_unter_vollstaendigen_Kuerzeln()
    {
        var chain = WmsChains.Coded(_structure);
        var codes = new FakeLocationCodes(_structure.Store);
        var bare = _structure.Child(chain.Rack, StorageLocationKind.Bin, "ohne Kürzel");
        var container = _structure.Child(chain.Bin, StorageLocationKind.Container, "C1", number: "C1");

        var found = await codes.GetAsync([chain.Bin.Id.Value, bare.Id.Value, container.Id.Value, chain.Rack.Id.Value], CancellationToken.None);

        found[chain.Bin.Id.Value].Code.Should().Be("H1-00-R01-01-00");
        found[chain.Bin.Id.Value].IsWmsWarehouse.Should().BeTrue();
        found[chain.Bin.Id.Value].WarehouseId.Should().Be(chain.Warehouse.Id.Value);
        found[chain.Bin.Id.Value].Path.Should().Contain("Lager H1");
        found[bare.Id.Value].Code.Should().BeEmpty();
        found[bare.Id.Value].Display.Should().Be(found[bare.Id.Value].Path);
        found[container.Id.Value].Code.Should().BeEmpty();
        found[chain.Rack.Id.Value].Code.Should().BeEmpty();
        WmsLocationSupport.LevelOf("01-10").Should().Be("10");
        WmsLocationSupport.LevelOf("01-100").Should().Be("10");
        WmsLocationSupport.LevelOf("01").Should().BeNull();
    }

    [Fact]
    public async Task Lagerplatz_Etiketten_nach_Platzcode_ohne_Code_am_Schluss_mit_Lager_ansehen()
    {
        var chain = WmsChains.Coded(_structure);
        WmsChains.Bin(_structure, chain.Rack, "00-10");
        _structure.Child(chain.Rack, StorageLocationKind.Bin, "ohne", shareDepartment: StructureFixture.DepartmentA);
        var handler = new ListLocationLabelsHandler(_structure.Store, new FakeLocationCodes(_structure.Store), _structure.Names, _structure.With(WarehousePermissions.StockView));

        var result = await handler.Handle(new ListLocationLabels(chain.Warehouse.Id.Value), CancellationToken.None);
        var forbidden = await new ListLocationLabelsHandler(_structure.Store, new FakeLocationCodes(_structure.Store), _structure.Names, _structure.With())
            .Handle(new ListLocationLabels(chain.Warehouse.Id.Value), CancellationToken.None);

        result.Value.Select(label => label.Code).Should().Equal("H1-00-R01-00-10", "H1-00-R01-01-00", string.Empty);
        result.Value[1].Level.Should().Be("00");
        result.Value[2].Name.Should().Be("ohne");
        forbidden.ShouldFailWith<ForbiddenError>();
    }

    [Fact]
    public async Task Platzcode_aufloesen_scheitert_mit_Regelname_und_verlangt_nur_Anmeldung()
    {
        var lookup = Substitute.For<IWmsScanLookup>();
        lookup.ResolveLocationCodeAsync("H1-00-R01-09-00", Arg.Any<CancellationToken>())
            .Returns(new WmsBinRefDto("H1-00-R01-09-00", null, string.Empty, WmsRuleNames.LocationUnknown, "Den Platzcode gibt es nicht."));
        var id = Guid.NewGuid();
        lookup.ResolveLocationCodeAsync("H1-00-R01-01-00", Arg.Any<CancellationToken>())
            .Returns(new WmsBinRefDto("H1-00-R01-01-00", id, "Lager H1/00/R01/01-00", null, string.Empty));

        var unknown = await new ResolveLocationCodeHandler(lookup, _structure.With()).Handle(new ResolveLocationCode("H1-00-R01-09-00"), CancellationToken.None);
        var found = await new ResolveLocationCodeHandler(lookup, _structure.With()).Handle(new ResolveLocationCode("H1-00-R01-01-00"), CancellationToken.None);
        var anonymous = await new ResolveLocationCodeHandler(lookup, StructureUsers.Anonymous()).Handle(new ResolveLocationCode("H1-00-R01-01-00"), CancellationToken.None);

        unknown.ShouldFailWithRule(WmsRuleNames.LocationUnknown);
        found.Value.LocationId.Should().Be(id);
        anonymous.ShouldFailWith<UnauthorizedError>();
    }

    // ---- Hilfen ---------------------------------------------------------------------------------

    private Task<Result> Set(
        StorageLocation location,
        string abbreviation,
        decimal? length = null,
        decimal? width = null,
        decimal? height = null,
        int? pallets = null,
        bool isWmsWarehouse = false,
        ICurrentUser? user = null) =>
        new SetLocationWmsAttributesHandler(_structure.Store, _structure.Store, _structure.Names, user ?? Binner)
            .Handle(new SetLocationWmsAttributes(location.Id.Value, location.Version, abbreviation, length, width, height, pallets, isWmsWarehouse), CancellationToken.None);

    private Task<Result<RackBinResultDto>> Generate(StorageLocation rack, RackBinPlanInput? plan, bool dryRun) =>
        new GenerateRackBinsHandler(_structure.Store, _structure.Store, _structure.Names, Binner)
            .Handle(new GenerateRackBins(rack.Id.Value, plan, dryRun), CancellationToken.None);

    private Task<Result<RackBinResultDto>> Delete(StorageLocation rack, bool dryRun, FakeLocationUsage usage, ICurrentUser? user = null) =>
        new DeleteRackBinsHandler(_structure.Store, _structure.Store, _structure.Stock, _structure.Occupancies, usage, _structure.Names, user ?? Binner)
            .Handle(new DeleteRackBins(rack.Id.Value, dryRun), CancellationToken.None);
}
