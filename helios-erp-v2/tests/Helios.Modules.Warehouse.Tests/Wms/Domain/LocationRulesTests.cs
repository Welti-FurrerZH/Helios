using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Domain.Exceptions;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Domain;

/// <summary>Platzcode, Fachgenerator und die Felder des WMS am Lagerort (WR-31, WR-33, WR-34; 3.7, 4.11).</summary>
public sealed class LocationRulesTests
{
    private static readonly Guid Department = Guid.Parse("0a5e0000-0000-4000-8000-0000000000e1");

    [Fact]
    public void Platzcode_aus_vier_Kuerzeln()
    {
        WmsLocationCode.Format("H1", "00", " R01 ", "01-00").Should().Be("H1-00-R01-01-00");
    }

    [Fact]
    public void Fach_mit_Bindestrich_bleibt_vierter_Teil()
    {
        WmsLocationCode.TryParse("H1-00-R01-01-00", out var parts).Should().BeTrue();
        parts.Should().Be(new WmsLocationCodeParts("H1", "00", "R01", "01-00"));
    }

    [Fact]
    public void Fuenf_und_mehr_Teile_gehen_in_das_Fach()
    {
        WmsLocationCode.TryParse("A-B-C-D-E-F", out var parts).Should().BeTrue();
        parts.Bin.Should().Be("D-E-F");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("H1-00-R01")]
    [InlineData("H1--R01-01")]
    [InlineData("H1-00-R01-")]
    [InlineData("H1- -R01-01")]
    public void Zu_wenige_oder_leere_Teile_werden_abgelehnt(string? code)
    {
        WmsLocationCode.TryParse(code, out _).Should().BeFalse();
    }

    [Fact]
    public void Leerzeichen_am_Rand_von_Code_und_Teilen_fallen_weg()
    {
        WmsLocationCode.TryParse("  H1 - 00 -R01-  01-00 ", out var parts).Should().BeTrue();
        parts.Should().Be(new WmsLocationCodeParts("H1", "00", "R01", "01-00"));
    }

    [Fact]
    public void Fachgenerator_Vorgabe_ergibt_118_Faecher()
    {
        var result = RackBinGenerator.Plan(new RackBinPlan(), new HashSet<string>());

        result.NewBins.Should().HaveCount(118);
        result.NewBins.Take(3).Should().Equal("01-00", "01-10", "02-00");
        result.NewBins[^1].Should().Be("59-10");
        result.Skipped.Should().BeEmpty();
    }

    [Fact]
    public void Fachgenerator_ueberspringt_vorhandene_Namen()
    {
        var result = RackBinGenerator.Plan(new RackBinPlan(BinTo: 2), new HashSet<string>(StringComparer.Ordinal) { "01-10", "02-00" });

        result.NewBins.Should().Equal("01-00", "02-10");
        result.Skipped.Should().Equal("01-10", "02-00");
    }

    [Fact]
    public void Fachgenerator_hoechstens_2000_Faecher()
    {
        var limit = RackBinGenerator.Plan(new RackBinPlan(BinFrom: 0, BinTo: 99, LevelFrom: 0, LevelTo: 19, LevelStep: 1), new HashSet<string>());
        limit.NewBins.Should().HaveCount(2000);

        var act = () => RackBinGenerator.Plan(new RackBinPlan(BinFrom: 0, BinTo: 99, LevelFrom: 0, LevelTo: 20, LevelStep: 1), new HashSet<string>());
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WmsRuleNames.RackBinPlanTooLarge);
    }

    [Theory]
    [InlineData(5, 4, 0, 10, 10)]
    [InlineData(1, 100, 0, 10, 10)]
    [InlineData(1, 59, 0, 10, 0)]
    [InlineData(-1, 59, 0, 10, 10)]
    public void Fachgenerator_lehnt_ungueltige_Bereiche_ab(int binFrom, int binTo, int levelFrom, int levelTo, int levelStep)
    {
        var act = () => RackBinGenerator.Plan(new RackBinPlan(binFrom, binTo, levelFrom, levelTo, levelStep), new HashSet<string>());

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WmsRuleNames.RackBinPlanInvalid);
    }

    [Fact]
    public void Felder_des_WMS_an_Lagerhaus_Gestell_und_Fach()
    {
        var (warehouse, floor, rack, bin) = Chain();

        warehouse.SetWmsAttributes("H1", null, null, null, null, isWmsWarehouse: true);
        floor.SetWmsAttributes(" 00 ", null, null, null, null);
        rack.SetWmsAttributes("R01", null, null, null, 12);
        bin.SetWmsAttributes("01-00", 120m, 80m, 180m, null);

        warehouse.IsWmsWarehouse.Should().BeTrue();
        floor.Abbreviation.Should().Be("00");
        rack.PalletCapacity.Should().Be(12);
        bin.Abbreviation.Should().Be("01-00");
        bin.BinLengthCm.Should().Be(120m);
        bin.BinWidthCm.Should().Be(80m);
        bin.BinHeightCm.Should().Be(180m);
        WmsLocationCode.Format(warehouse.Abbreviation, floor.Abbreviation, rack.Abbreviation, bin.Abbreviation).Should().Be("H1-00-R01-01-00");
    }

    [Fact]
    public void Kuerzel_leer_ist_erlaubt_und_setzt_zurueck()
    {
        var (warehouse, _, _, _) = Chain();
        warehouse.SetWmsAttributes("H1", null, null, null, null, true);

        warehouse.SetWmsAttributes(string.Empty, null, null, null, null);

        warehouse.Abbreviation.Should().BeEmpty();
        warehouse.IsWmsWarehouse.Should().BeFalse();
    }

    [Fact]
    public void Regeln_WR31_je_Art()
    {
        var (warehouse, floor, rack, bin) = Chain();
        var container = StorageLocation.Create(StorageLocationId.New(), StorageLocationKind.Container, null, new StorageLocationData { Number = "C-1" }, Department);

        Rule(() => container.SetWmsAttributes("C1", null, null, null, null)).Should().Be(WmsRuleNames.LocationAbbreviationNotAllowed);
        Rule(() => floor.SetWmsAttributes("0-1", null, null, null, null)).Should().Be(WmsRuleNames.LocationAbbreviationDash);
        Rule(() => rack.SetWmsAttributes("R01", 1m, null, null, null)).Should().Be(WmsRuleNames.LocationDimensionsNotAllowed);
        Rule(() => bin.SetWmsAttributes("01", null, null, null, 4)).Should().Be(WmsRuleNames.LocationPalletsNotAllowed);
        Rule(() => rack.SetWmsAttributes("R01", null, null, null, -1)).Should().Be(WmsRuleNames.ValueInvalid);
        Rule(() => bin.SetWmsAttributes("01", -1m, null, null, null)).Should().Be(WmsRuleNames.ValueInvalid);
        Rule(() => floor.SetWmsAttributes("00", null, null, null, null, true)).Should().Be(WmsRuleNames.LocationWmsFlagNotAllowed);
        Rule(() => warehouse.SetWmsAttributes(new string('H', 51), null, null, null, null)).Should().Be(WmsRuleNames.TextTooLong);
        container.SetWmsAttributes(string.Empty, null, null, null, null);
        container.Abbreviation.Should().BeEmpty();
    }

    private static string Rule(Action act) =>
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    private static (StorageLocation Warehouse, StorageLocation Floor, StorageLocation Rack, StorageLocation Bin) Chain()
    {
        var warehouse = StorageLocation.Create(StorageLocationId.New(), StorageLocationKind.Warehouse, null, new StorageLocationData { Name = "Lager 1", DepartmentId = Department }, Department);
        var floor = StorageLocation.Create(StorageLocationId.New(), StorageLocationKind.Floor, warehouse, new StorageLocationData { Name = "EG" }, Department);
        var rack = StorageLocation.Create(StorageLocationId.New(), StorageLocationKind.Rack, floor, new StorageLocationData { Name = "R01" }, Department);
        var bin = StorageLocation.Create(StorageLocationId.New(), StorageLocationKind.Bin, rack, new StorageLocationData { Name = "01-00" }, Department);
        return (warehouse, floor, rack, bin);
    }
}
