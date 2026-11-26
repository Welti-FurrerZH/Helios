using FluentAssertions;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Tests.DossierOrders;

/// <summary>Die Verknüpfung «Auftrag im Dossier» (Entwurf 3.3, 8.2).</summary>
public sealed class DossierOrderTests
{
    private static readonly DossierId Dossier = DossierId.New();
    private static readonly Guid Order = Guid.Parse("15000000-0000-0000-0000-000000000001");
    private static readonly Guid Checklist = Guid.Parse("60000000-0000-0000-0000-000000000001");

    [Fact]
    public void Create_verknuepft_Auftrag_Dossier_und_Checkliste()
    {
        var id = DossierOrderId.New();

        var link = DossierOrder.Create(id, Dossier, Order, Checklist);

        link.Id.Should().Be(id);
        link.DossierId.Should().Be(Dossier);
        link.OrderId.Should().Be(Order);
        link.ChecklistId.Should().Be(Checklist);
        link.OrderLegacyId.Should().BeNull();
        link.LegacyId.Should().BeNull();
        link.IsOrderMissing.Should().BeFalse();
    }

    [Fact]
    public void Create_ohne_Checkliste_ist_zulaessig()
    {
        DossierOrder.Create(DossierOrderId.New(), Dossier, Order, null).ChecklistId.Should().BeNull();
    }

    [Fact]
    public void Create_lehnt_leere_Angaben_ab()
    {
        FluentActions.Invoking(() => DossierOrder.Create(DossierOrderId.Empty, Dossier, Order, null))
            .Should().Throw<ArgumentException>();
        Rule(() => DossierOrder.Create(DossierOrderId.New(), DossierId.Empty, Order, null)).Should().Be("project.dossier_order.dossier_invalid");
        Rule(() => DossierOrder.Create(DossierOrderId.New(), Dossier, Guid.Empty, null)).Should().Be("project.dossier_order.order_invalid");
        Rule(() => DossierOrder.Create(DossierOrderId.New(), Dossier, Order, Guid.Empty)).Should().Be("project.dossier_order.checklist_invalid");
    }

    [Fact]
    public void AssignChecklist_setzt_und_entfernt_die_Checkliste()
    {
        var link = DossierOrder.Create(DossierOrderId.New(), Dossier, Order, null);

        link.AssignChecklist(Checklist);
        link.ChecklistId.Should().Be(Checklist);

        link.AssignChecklist(null);
        link.ChecklistId.Should().BeNull();

        Rule(() => link.AssignChecklist(Guid.Empty)).Should().Be("project.dossier_order.checklist_invalid");
    }

    [Fact]
    public void MoveTo_wechselt_das_Dossier()
    {
        var link = DossierOrder.Create(DossierOrderId.New(), Dossier, Order, Checklist);
        var target = DossierId.New();

        link.MoveTo(target);

        link.DossierId.Should().Be(target);
        Rule(() => link.MoveTo(DossierId.Empty)).Should().Be("project.dossier_order.dossier_invalid");
    }

    [Fact]
    public void Import_uebernimmt_eine_Verknuepfung_ohne_Auftrag_mit_alter_Nummer()
    {
        var link = DossierOrder.Import(DossierOrderId.New(), new DossierOrderImportData(Dossier, null, 4711, Checklist, 99));

        link.IsOrderMissing.Should().BeTrue();
        link.OrderLegacyId.Should().Be(4711);
        link.LegacyId.Should().Be(99);
        link.ChecklistId.Should().Be(Checklist);
    }

    [Fact]
    public void Import_verlangt_Auftrag_oder_alte_Nummer_und_einen_gueltigen_Schluessel()
    {
        Rule(() => DossierOrder.Import(DossierOrderId.New(), new DossierOrderImportData(Dossier, null, null, null, 1)))
            .Should().Be("project.dossier_order.order_required");
        Rule(() => DossierOrder.Import(DossierOrderId.New(), new DossierOrderImportData(Dossier, null, 0, null, 1)))
            .Should().Be("project.dossier_order.order_legacy_id_invalid");
        Rule(() => DossierOrder.Import(DossierOrderId.New(), new DossierOrderImportData(Dossier, Order, null, null, 0)))
            .Should().Be("project.dossier_order.legacy_id_invalid");
    }

    [Fact]
    public void LinkOrder_traegt_den_Auftrag_nach_und_ist_wiederholbar()
    {
        var link = DossierOrder.Import(DossierOrderId.New(), new DossierOrderImportData(Dossier, null, 4711, null, 99));

        link.LinkOrder(Order);
        link.LinkOrder(Order);

        link.OrderId.Should().Be(Order);
        link.IsOrderMissing.Should().BeFalse();
        Rule(() => link.LinkOrder(Guid.NewGuid())).Should().Be("project.dossier_order.order_already_linked");
    }

    private static string? Rule(Action action)
    {
        var exception = FluentActions.Invoking(action).Should().Throw<BusinessRuleViolationException>().Which;
        return exception.Rule;
    }
}
