using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;

/// <summary>Lagerorte für das Kundenlager (Entwurf Kundenlager R-KL-01 bis R-KL-03): Pfad, Wählbarkeit, Bereich.</summary>
public sealed class StorageLocationViewTests
{
    private static readonly Guid DepartmentA = Guid.Parse("6b000000-0000-4000-8000-0000000000d1");

    private static readonly Guid DepartmentB = Guid.Parse("6b000000-0000-4000-8000-0000000000d2");

    private static readonly StorageLocationId HouseA = Id(1);
    private static readonly StorageLocationId FloorA = Id(2);
    private static readonly StorageLocationId RackA = Id(3);
    private static readonly StorageLocationId BinA = Id(4);
    private static readonly StorageLocationId ContainerA = Id(5);
    private static readonly StorageLocationId HouseB = Id(11);
    private static readonly StorageLocationId FloorB = Id(12);
    private static readonly StorageLocationId RackB = Id(13);
    private static readonly StorageLocationId BinB = Id(14);
    private static readonly StorageLocationId OutsideContainer = Id(21);

    private static StorageLocationId Id(int number) => StorageLocationId.From(Guid.Parse($"6b000000-0000-4000-8000-{number:D12}"));

    private static LocationNode Node(
        StorageLocationId id,
        StorageLocationId? parent,
        StorageLocationKind kind,
        string name,
        string number = "",
        bool bonded = false,
        Guid? department = null) =>
        new(id, parent, kind, name, number, bonded, false, parent is not null || kind == StorageLocationKind.Warehouse, department, [], 1);

    private static LocationTree Tree() => new(
    [
        Node(HouseA, null, StorageLocationKind.Warehouse, "Zürich", department: DepartmentA),
        Node(FloorA, HouseA, StorageLocationKind.Floor, "EG"),
        Node(RackA, FloorA, StorageLocationKind.Rack, "R1"),
        Node(BinA, RackA, StorageLocationKind.Bin, "F01", bonded: true),
        Node(ContainerA, BinA, StorageLocationKind.Container, "Container", "C-7"),
        Node(HouseB, null, StorageLocationKind.Warehouse, "Basel", department: DepartmentB),
        Node(FloorB, HouseB, StorageLocationKind.Floor, "OG"),
        Node(RackB, FloorB, StorageLocationKind.Rack, "R9"),
        Node(BinB, RackB, StorageLocationKind.Bin, "F99"),
        Node(OutsideContainer, null, StorageLocationKind.Container, "Unterwegs", "C-8"),
    ]);

    [Fact]
    public void Pfad_mit_Zusatz_leer_ohne_Ort_und_geloescht_fuer_unbekannte_Orte_R_KL_02()
    {
        var view = new StorageLocationView(Tree());

        view.PathOf(BinA).Should().Be("Zürich/EG/R1/F01; (OZL)");
        view.PathOf(ContainerA).Should().Be("Zürich/EG/R1/F01/C-7");
        view.PathOf(BinB).Should().Be("Basel/OG/R9/F99");
        view.PathOf(null).Should().BeEmpty();
        view.PathOf(StorageLocationId.Empty).Should().BeEmpty();
        view.PathOf(Id(99)).Should().Be(StorageLocationView.DeletedPath);
    }

    [Fact]
    public void Waehlbar_sind_Faecher_Container_und_Liftvans_im_Lager_und_im_Sichtbereich_R_KL_01_R_KL_03()
    {
        var view = new StorageLocationView(Tree());
        var administrator = new WarehouseScope(true, null);
        var departmentA = new WarehouseScope(false, DepartmentA);

        view.IsSelectable(BinA, administrator).Should().BeTrue();
        view.IsSelectable(ContainerA, administrator).Should().BeTrue();
        view.IsSelectable(RackA, administrator).Should().BeFalse("Gestelle tragen keine Güter");
        view.IsSelectable(HouseA, administrator).Should().BeFalse();
        view.IsSelectable(OutsideContainer, administrator).Should().BeFalse("nicht eingelagert");
        view.IsSelectable(Id(99), administrator).Should().BeFalse("gelöscht oder unbekannt");

        view.IsSelectable(BinA, departmentA).Should().BeTrue();
        view.IsSelectable(BinB, departmentA).Should().BeFalse("Lagerhaus eines anderen Bereichs");
        view.IsSelectable(BinB, new WarehouseScope(false, null)).Should().BeTrue("ohne bekannten Bereich entscheidet nur das Recht");
    }

    [Fact]
    public void Bereich_des_Lagerhauses_ueber_dem_Ort()
    {
        var view = new StorageLocationView(Tree());

        view.WarehouseDepartmentOf(ContainerA).Should().Be(DepartmentA);
        view.WarehouseDepartmentOf(BinB).Should().Be(DepartmentB);
        view.WarehouseDepartmentOf(OutsideContainer).Should().BeNull();
    }

    [Fact]
    public async Task Der_Baum_wird_je_Anfrage_einmal_geladen()
    {
        var reader = Substitute.For<IWarehouseTreeReader>();
        reader.LoadAsync(Arg.Any<CancellationToken>()).Returns(Tree());
        var locations = new StorageLocations(reader);

        var first = await locations.GetAsync();
        var second = await locations.GetAsync();

        second.Should().BeSameAs(first);
        await reader.Received(1).LoadAsync(Arg.Any<CancellationToken>());
    }
}
