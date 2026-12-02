using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Domain.Exceptions;
using static Helios.Modules.Warehouse.Tests.Domain.WarehouseSamples;

namespace Helios.Modules.Warehouse.Tests.Domain;

/// <summary>Aggregat Lagerort (Entwurf «Lager» 3.1, R-L01 bis R-L07).</summary>
public sealed class StorageLocationTests
{
    [Fact]
    public void Neues_Lagerhaus_eines_Benutzers_erhaelt_seinen_Bereich_F_L28()
    {
        var warehouse = StorageLocation.Create(
            StorageLocationId.New(),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = "Lager Süd" },
            DepartmentB);

        warehouse.DepartmentId.Should().Be(DepartmentB, "im Original blieb das Lagerhaus eines Nicht-Administrators ohne Bereich");
        warehouse.ParentId.Should().BeNull();
        warehouse.IsCheckedIn.Should().BeTrue();
        warehouse.Shares.Should().BeEmpty("Freigaben nur an Fach, Container, Liftvan (R-L06)");
    }

    [Fact]
    public void Lagerhaus_ohne_Bereich_wird_abgelehnt_ausser_aus_der_Uebernahme()
    {
        var create = () => StorageLocation.Create(StorageLocationId.New(), StorageLocationKind.Warehouse, null, new StorageLocationData { Name = "X" }, null);
        create.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.LocationDepartmentRequired);

        var imported = StorageLocation.Create(StorageLocationId.New(), StorageLocationKind.Warehouse, null, new StorageLocationData(), null, legacyMappingId: 7);
        imported.DepartmentId.Should().BeNull();
        imported.LegacyMappingId.Should().Be(7);
    }

    [Fact]
    public void Fach_Container_Liftvan_erhalten_Freigabe_fuer_den_Bereich_des_Anlegenden_R_L06()
    {
        var (_, _, rack, _) = Chain();
        var bin = Child(rack, StorageLocationKind.Bin, "F9", creatorDepartmentId: DepartmentB);
        var floorUnderWarehouse = Child(NewWarehouse(), StorageLocationKind.Floor, "1. OG", creatorDepartmentId: DepartmentB);

        bin.Shares.Select(share => share.DepartmentId).Should().Equal(DepartmentB);
        bin.Shares.Single().LocationId.Should().Be(bin.Id);
        floorUnderWarehouse.Shares.Should().BeEmpty();
    }

    [Theory]
    [InlineData(StorageLocationKind.Floor)]
    [InlineData(StorageLocationKind.Rack)]
    [InlineData(StorageLocationKind.Bin)]
    public void Stockwerk_Gestell_Fach_brauchen_einen_Ort_R_L02(StorageLocationKind kind)
    {
        var create = () => Child(null, kind, "ohne Ort");
        create.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.LocationParentRequired);
    }

    [Fact]
    public void Falsche_Ebene_wird_auf_dem_Server_abgelehnt_R_L01()
    {
        var warehouse = NewWarehouse();
        var create = () => Child(warehouse, StorageLocationKind.Bin, "F1");
        create.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.LocationKindNotAllowed);

        var otherWarehouse = NewWarehouse("Lager West");
        var move = () => otherWarehouse.MoveTo(warehouse, []);
        move.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.LocationParentNotAllowed);
    }

    [Fact]
    public void Kein_Ort_unter_sich_selbst_oder_einem_Nachkommen_R_L03()
    {
        var (_, _, rack, bin) = Chain();
        var container = Child(bin, StorageLocationKind.Container, "", "C-1");
        var liftvan = Child(container, StorageLocationKind.Liftvan, "", "LV-1");

        var underItself = () => container.MoveTo(container, [liftvan.Id]);
        underItself.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.LocationCycle);

        var anotherBin = Child(rack, StorageLocationKind.Bin, "F2");
        container.MoveTo(anotherBin, [liftvan.Id]);
        container.ParentId.Should().Be(anotherBin.Id);
    }

    [Fact]
    public void Container_auschecken_und_einchecken_R_L07()
    {
        var (_, _, _, bin) = Chain();
        var container = Child(bin, StorageLocationKind.Container, "Blau", "C-2");

        container.MoveTo(null, []);
        container.ParentId.Should().BeNull();
        container.IsCheckedIn.Should().BeFalse();

        container.MoveTo(bin, []);
        container.ParentId.Should().Be(bin.Id);
        container.IsCheckedIn.Should().BeTrue();

        var checkOutBin = () => bin.MoveTo(null, []);
        checkOutBin.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.LocationParentRequired);
    }

    [Fact]
    public void Container_braucht_eine_Nummer_Umbenennen_aendert_sie()
    {
        var (_, _, _, bin) = Chain();
        var create = () => Child(bin, StorageLocationKind.Container, "ohne Nummer");
        create.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.LocationNumberRequired);

        var container = Child(bin, StorageLocationKind.Container, "Blau", "C-3");
        container.Rename("C-30");
        container.Number.Should().Be("C-30");
        container.Name.Should().Be("Blau");
        container.Label.Should().Be("C-30");

        bin.Rename("F1a");
        bin.Name.Should().Be("F1a");
    }

    [Fact]
    public void Freigaben_nur_an_Bestandsorten_ohne_Doppel()
    {
        var (warehouse, _, _, bin) = Chain();
        bin.SetShares([DepartmentA, DepartmentA, Guid.Empty, DepartmentB]);
        bin.Shares.Select(share => share.DepartmentId).Should().BeEquivalentTo(new[] { DepartmentA, DepartmentB });

        bin.SetShares([DepartmentB]);
        bin.Shares.Select(share => share.DepartmentId).Should().Equal(DepartmentB);

        var onWarehouse = () => warehouse.SetShares([DepartmentA]);
        onWarehouse.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.LocationSharesNotAllowed);
    }

    [Fact]
    public void Felder_die_zur_Art_nicht_passen_bleiben_leer()
    {
        var (_, _, rack, _) = Chain();
        var bin = StorageLocation.Create(
            StorageLocationId.New(),
            StorageLocationKind.Bin,
            rack,
            new StorageLocationData { Name = "F5", Number = "999", City = "Zürich", IsBonded = true, LengthM = 3m, VolumeM3 = 1.25m },
            null);

        bin.Number.Should().BeEmpty();
        bin.City.Should().BeEmpty();
        bin.LengthM.Should().Be(0m);
        bin.IsBonded.Should().BeTrue();
        bin.VolumeM3.Should().Be(1.25m);
        bin.Label.Should().Be("F5 (OZL)");
    }
}

/// <summary>Baum der Lagerorte als Wert (R-L03, R-L05, R-L09, R-L10).</summary>
public sealed class LocationTreeTests
{
    private static readonly StorageLocationId WarehouseId = StorageLocationId.New();
    private static readonly StorageLocationId FloorId = StorageLocationId.New();
    private static readonly StorageLocationId RackId = StorageLocationId.New();
    private static readonly StorageLocationId BinB = StorageLocationId.New();
    private static readonly StorageLocationId BinA = StorageLocationId.New();
    private static readonly StorageLocationId ContainerId = StorageLocationId.New();
    private static readonly StorageLocationId LooseContainer = StorageLocationId.New();

    private static LocationTree Tree() => new(
    [
        WarehouseSamples.Node(WarehouseId, null, StorageLocationKind.Warehouse, "Lager Nord", departmentId: WarehouseSamples.DepartmentA),
        WarehouseSamples.Node(FloorId, WarehouseId, StorageLocationKind.Floor, "EG"),
        WarehouseSamples.Node(RackId, FloorId, StorageLocationKind.Rack, "R1"),
        WarehouseSamples.Node(BinB, RackId, StorageLocationKind.Bin, "fach b"),
        WarehouseSamples.Node(BinA, RackId, StorageLocationKind.Bin, "Fach A", isBonded: true),
        WarehouseSamples.Node(ContainerId, BinA, StorageLocationKind.Container, "Blau", "C-1"),
        WarehouseSamples.Node(LooseContainer, null, StorageLocationKind.Container, "Rot", "C-9"),
    ]);

    [Fact]
    public void Kinder_je_Ebene_nach_Bezeichnung_ohne_Gross_Kleinschreibung_R_L09()
    {
        var tree = Tree();
        tree.ChildrenOf(null).Select(node => node.Id).Should().Equal(WarehouseId);
        tree.ChildrenOf(RackId).Select(node => node.Label).Should().Equal("Fach A (OZL)", "fach b");
        tree.Unplaced.Select(node => node.Id).Should().Equal(LooseContainer);
    }

    [Fact]
    public void Nachkommen_Lagerhaus_und_Pfad()
    {
        var tree = Tree();
        tree.DescendantsOf(FloorId).Should().BeEquivalentTo(new[] { RackId, BinA, BinB, ContainerId });
        tree.WarehouseOf(ContainerId)!.Id.Should().Be(WarehouseId);
        tree.WarehouseOf(LooseContainer).Should().BeNull();
        tree.IsInWarehouse(ContainerId).Should().BeTrue();
        tree.PathOf(ContainerId).Should().Be("Lager Nord/EG/R1/Fach A/C-1", "Pfad ohne Zusätze (R-L10)");
        tree.PathOf(StorageLocationId.New()).Should().BeEmpty();
    }

    [Fact]
    public void Fehlerhafte_Daten_mit_Kreis_brechen_nichts()
    {
        var first = StorageLocationId.New();
        var second = StorageLocationId.New();
        var tree = new LocationTree(
        [
            WarehouseSamples.Node(first, second, StorageLocationKind.Rack, "A"),
            WarehouseSamples.Node(second, first, StorageLocationKind.Floor, "B"),
        ]);

        tree.WarehouseOf(first).Should().BeNull();
        tree.PathOf(first).Should().Be("B/A");
        tree.DescendantsOf(first).Should().BeEquivalentTo(new[] { second });
    }
}
