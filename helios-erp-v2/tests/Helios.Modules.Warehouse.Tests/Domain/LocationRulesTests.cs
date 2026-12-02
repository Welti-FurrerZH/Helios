using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;

namespace Helios.Modules.Warehouse.Tests.Domain;

/// <summary>Regeln der Lagerstruktur (Entwurf «Lager» R-L01 bis R-L04, R-L09, R-L10).</summary>
public sealed class LocationRulesTests
{
    [Theory]
    [InlineData(StorageLocationKind.Warehouse, StorageLocationKind.Floor, true)]
    [InlineData(StorageLocationKind.Floor, StorageLocationKind.Rack, true)]
    [InlineData(StorageLocationKind.Rack, StorageLocationKind.Bin, true)]
    [InlineData(StorageLocationKind.Bin, StorageLocationKind.Container, true)]
    [InlineData(StorageLocationKind.Bin, StorageLocationKind.Liftvan, true)]
    [InlineData(StorageLocationKind.Container, StorageLocationKind.Liftvan, true)]
    [InlineData(StorageLocationKind.Warehouse, StorageLocationKind.Rack, false)]
    [InlineData(StorageLocationKind.Floor, StorageLocationKind.Bin, false)]
    [InlineData(StorageLocationKind.Container, StorageLocationKind.Container, false)]
    [InlineData(StorageLocationKind.Liftvan, StorageLocationKind.Container, false)]
    [InlineData(StorageLocationKind.Liftvan, StorageLocationKind.Liftvan, false)]
    [InlineData(StorageLocationKind.Bin, StorageLocationKind.Bin, false)]
    public void Erlaubte_Kinder_nach_R_L01(StorageLocationKind parent, StorageLocationKind child, bool allowed) =>
        LocationRules.CanContain(parent, child).Should().Be(allowed);

    [Theory]
    [InlineData(StorageLocationKind.Warehouse, false)]
    [InlineData(StorageLocationKind.Floor, false)]
    [InlineData(StorageLocationKind.Rack, false)]
    [InlineData(StorageLocationKind.Bin, true)]
    [InlineData(StorageLocationKind.Container, true)]
    [InlineData(StorageLocationKind.Liftvan, true)]
    public void Bestandsorte_sind_Fach_Container_Liftvan(StorageLocationKind kind, bool expected) =>
        LocationRules.IsStockLocation(kind).Should().Be(expected);

    [Fact]
    public void Fach_traegt_nur_einen_Zusatz_OZL_hat_Vorrang()
    {
        LocationRules.Label(StorageLocationKind.Bin, "F1", "", isBonded: true, isFreeZone: true).Should().Be("F1 (OZL)");
        LocationRules.Label(StorageLocationKind.Bin, "F1", "", isBonded: false, isFreeZone: true).Should().Be("F1 (ZFL)");
        LocationRules.Label(StorageLocationKind.Bin, "F1", "", isBonded: false, isFreeZone: false).Should().Be("F1");
        LocationRules.Label(StorageLocationKind.Rack, "R1", "", isBonded: true, isFreeZone: false).Should().Be("R1", "nur ein Fach trägt OZL/ZFL");
    }

    [Fact]
    public void Container_und_Liftvan_heissen_nach_ihrer_Nummer_Liftvan_nie_leer_F_L25()
    {
        LocationRules.Label(StorageLocationKind.Container, "Blau", "C-17", false, false).Should().Be("C-17");
        LocationRules.Label(StorageLocationKind.Liftvan, "Holz", "LV-3", false, false).Should().Be("LV-3", "im Original hiessen Liftvans in Quell- und Zähllisten leer");
        LocationRules.Label(StorageLocationKind.Liftvan, "Holz", "", false, false).Should().Be("Holz", "ohne Nummer der Name");
        LocationRules.PathElement(StorageLocationKind.Liftvan, null, " LV-9 ").Should().Be("LV-9");
    }

    [Fact]
    public void Bestand_im_Baum_mit_V_oder_M()
    {
        LocationRules.StockLabel("Karton gross", 1).Should().Be("Karton gross (V)");
        LocationRules.StockLabel("Decke", 3).Should().Be("Decke (M)");
        LocationRules.StockLabel("Klebband", 9).Should().Be("Klebband");
    }

    [Fact]
    public void Pfad_und_Auswahlpfad_nach_R_L10()
    {
        var path = LocationRules.Path(["Lager Nord", "EG", " ", "R1", "F1"]);
        path.Should().Be("Lager Nord/EG/R1/F1");

        LocationRules.SelectionPath(path, isBonded: true, isFreeZone: true, quantity: 12.5m).Should().Be("Lager Nord/EG/R1/F1; (OZL) (12.5)");
        LocationRules.SelectionPath(path, isBonded: false, isFreeZone: true, quantity: null).Should().Be("Lager Nord/EG/R1/F1; (ZFL)");
        LocationRules.SelectionPath(path, isBonded: false, isFreeZone: false, quantity: 3m).Should().Be("Lager Nord/EG/R1/F1 (3)");
    }

    [Fact]
    public void Loeschsperre_nennt_den_ersten_Grund_R_L04()
    {
        LocationRules.CannotDeleteRule(false, false, false).Should().BeNull();
        LocationRules.CannotDeleteRule(true, true, true).Should().Be(WarehouseRuleNames.LocationHasChildren);
        LocationRules.CannotDeleteRule(false, true, true).Should().Be(WarehouseRuleNames.LocationHasStock);
        LocationRules.CannotDeleteRule(false, false, true).Should().Be(WarehouseRuleNames.LocationHasOccupancy);
    }
}
