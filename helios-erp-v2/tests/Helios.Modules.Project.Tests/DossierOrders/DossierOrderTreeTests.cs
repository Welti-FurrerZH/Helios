using FluentAssertions;
using Helios.Modules.Project.Domain.DossierOrders;

namespace Helios.Modules.Project.Tests.DossierOrders;

/// <summary>Der Baum der Auftragsliste (usp_PROJ_GetProjectDetail.sql:169-263; Vertrag 2.5).</summary>
public sealed class DossierOrderTreeTests
{
    private static readonly Guid A = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid B = Guid.Parse("a0000000-0000-0000-0000-000000000002");
    private static readonly Guid C = Guid.Parse("a0000000-0000-0000-0000-000000000003");
    private static readonly Guid D = Guid.Parse("a0000000-0000-0000-0000-000000000004");
    private static readonly Guid E = Guid.Parse("a0000000-0000-0000-0000-000000000005");

    [Fact]
    public void Hauptauftraege_nach_Nummer_Unterauftraege_darunter()
    {
        var tree = DossierOrderTree.Arrange(
        [
            new DossierOrderTreeNode(C, 300, null),
            new DossierOrderTreeNode(B, 210, A),
            new DossierOrderTreeNode(A, 100, null),
            new DossierOrderTreeNode(D, 205, A),
        ]);

        tree.Should().Equal(
            new DossierOrderTreeEntry(A, 0),
            new DossierOrderTreeEntry(D, 1),
            new DossierOrderTreeEntry(B, 1),
            new DossierOrderTreeEntry(C, 0));
    }

    [Fact]
    public void Unterauftraege_ueber_mehrere_Ebenen()
    {
        var tree = DossierOrderTree.Arrange(
        [
            new DossierOrderTreeNode(C, 3, B),
            new DossierOrderTreeNode(B, 2, A),
            new DossierOrderTreeNode(A, 1, null),
        ]);

        tree.Should().Equal(new DossierOrderTreeEntry(A, 0), new DossierOrderTreeEntry(B, 1), new DossierOrderTreeEntry(C, 2));
    }

    [Fact]
    public void Unterauftrag_ohne_seinen_Hauptauftrag_steht_auf_oberster_Ebene()
    {
        var tree = DossierOrderTree.Arrange(
        [
            new DossierOrderTreeNode(B, 20, Guid.NewGuid()),
            new DossierOrderTreeNode(A, 10, null),
        ]);

        tree.Should().Equal(new DossierOrderTreeEntry(A, 0), new DossierOrderTreeEntry(B, 0));
    }

    [Fact]
    public void Gleiche_Nummer_entscheidet_die_Id_und_doppelte_Auftraege_zaehlen_einmal()
    {
        var tree = DossierOrderTree.Arrange(
        [
            new DossierOrderTreeNode(B, 10, null),
            new DossierOrderTreeNode(A, 10, null),
            new DossierOrderTreeNode(A, 10, null),
        ]);

        tree.Should().Equal(new DossierOrderTreeEntry(A, 0), new DossierOrderTreeEntry(B, 0));
    }

    [Fact]
    public void Ein_Ring_erscheint_trotzdem_mit_jedem_Auftrag_genau_einmal()
    {
        var tree = DossierOrderTree.Arrange(
        [
            new DossierOrderTreeNode(A, 1, B),
            new DossierOrderTreeNode(B, 2, A),
            new DossierOrderTreeNode(E, 5, E),
        ]);

        tree.Select(entry => entry.OrderId).Should().BeEquivalentTo([A, B, E]);
        tree.Should().HaveCount(3);
        tree.Single(entry => entry.OrderId == E).Level.Should().Be(0, "ein Auftrag unter sich selbst steht oben");
    }

    [Fact]
    public void Leere_Liste_ergibt_leeren_Baum()
    {
        DossierOrderTree.Arrange([]).Should().BeEmpty();
    }
}
