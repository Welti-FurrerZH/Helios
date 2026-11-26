using FluentAssertions;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierSteps;

namespace Helios.Modules.Project.Tests.DossierSteps;

/// <summary>Schritte anlegen beim Zuweisen einer Checkliste (R-12 bis R-14).</summary>
public sealed class DossierStepPlannerTests
{
    private static readonly ProjectChecklistStepId PointA = ProjectChecklistStepId.New();
    private static readonly ProjectChecklistStepId PointB = ProjectChecklistStepId.New();
    private static readonly ProjectChecklistStepId PointC = ProjectChecklistStepId.New();
    private static readonly ProjectChecklistStepId OtherPoint = ProjectChecklistStepId.New();

    private static PlannedChecklistPoint Live(ProjectChecklistStepId id) => new(id, false);

    private static PlannedChecklistPoint Deleted(ProjectChecklistStepId id) => new(id, true);

    private static PlannedExistingStep Existing(ProjectChecklistStepId point, bool marked = false) =>
        new(DossierStepId.New(), point, marked);

    [Fact]
    public void Ohne_bestehende_Schritte_entsteht_je_nicht_geloeschtem_Punkt_einer()
    {
        var plan = DossierStepPlanner.Plan([], [Live(PointA), Deleted(PointB), Live(PointC)]);

        plan.StepsToRemove.Should().BeEmpty();
        plan.PointsToAdd.Should().Equal(PointA, PointC);
    }

    [Fact]
    public void Bestehende_Schritte_derselben_Checkliste_bleiben_und_werden_nicht_gedoppelt()
    {
        var a = Existing(PointA, marked: true);

        var plan = DossierStepPlanner.Plan([a], [Live(PointA), Live(PointB)]);

        plan.StepsToRemove.Should().BeEmpty();
        plan.PointsToAdd.Should().Equal(PointB);
    }

    [Fact]
    public void Dieselbe_Checkliste_ein_zweites_Mal_aendert_nichts()
    {
        var a = Existing(PointA);
        var b = Existing(PointB, marked: true);

        var plan = DossierStepPlanner.Plan([a, b], [Live(PointA), Live(PointB)]);

        plan.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Schritt_eines_inzwischen_geloeschten_Punktes_bleibt_bestehen()
    {
        var a = Existing(PointA, marked: true);

        var plan = DossierStepPlanner.Plan([a], [Deleted(PointA), Live(PointB)]);

        plan.StepsToRemove.Should().BeEmpty("R-14: ein gelöschter Punkt bleibt als Schritt bestehen");
        plan.PointsToAdd.Should().Equal(PointB);
    }

    [Fact]
    public void Wechsel_der_Checkliste_loescht_alle_bisherigen_und_legt_die_neuen_an()
    {
        var a = Existing(PointA, marked: true);
        var b = Existing(PointB);

        var plan = DossierStepPlanner.Plan([a, b], [Live(PointC), Live(OtherPoint)]);

        plan.StepsToRemove.Should().BeEquivalentTo([a.StepId, b.StepId]);
        plan.PointsToAdd.Should().Equal(PointC, OtherPoint);
    }

    [Fact]
    public void Keine_Checkliste_loescht_alle_Schritte()
    {
        var a = Existing(PointA, marked: true);
        var b = Existing(PointB);

        var plan = DossierStepPlanner.Plan([a, b], []);

        plan.StepsToRemove.Should().BeEquivalentTo([a.StepId, b.StepId]);
        plan.PointsToAdd.Should().BeEmpty();
    }

    [Fact]
    public void Doppelte_Schritte_eines_Punktes_werden_auf_einen_gekennzeichneten_bereinigt()
    {
        var unmarked = Existing(PointA);
        var marked = Existing(PointA, marked: true);
        var third = Existing(PointA);

        var plan = DossierStepPlanner.Plan([unmarked, marked, third], [Live(PointA)]);

        plan.StepsToRemove.Should().BeEquivalentTo([unmarked.StepId, third.StepId]);
        plan.PointsToAdd.Should().BeEmpty();
    }

    [Fact]
    public void Doppelt_genannter_Punkt_ergibt_nur_einen_neuen_Schritt()
    {
        var plan = DossierStepPlanner.Plan([], [Live(PointA), Live(PointA)]);

        plan.PointsToAdd.Should().Equal(PointA);
    }
}
