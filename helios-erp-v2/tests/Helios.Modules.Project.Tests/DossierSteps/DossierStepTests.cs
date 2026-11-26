using FluentAssertions;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Tests.DossierSteps;

/// <summary>Die Entität «Schritt» (Entwurf 3.4).</summary>
public sealed class DossierStepTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = At.AddMinutes(5);

    private static DossierStep NewStep(DossierOrderId? link = null) =>
        DossierStep.Create(DossierStepId.New(), DossierId.New(), link, ProjectChecklistStepId.New());

    [Fact]
    public void Create_legt_einen_unmarkierten_Schritt_an()
    {
        var dossierId = DossierId.New();
        var link = DossierOrderId.New();
        var point = ProjectChecklistStepId.New();

        var step = DossierStep.Create(DossierStepId.New(), dossierId, link, point);

        step.DossierId.Should().Be(dossierId);
        step.DossierOrderId.Should().Be(link);
        step.ChecklistStepId.Should().Be(point);
        step.IsOrderStep.Should().BeTrue();
        step.IsDone.Should().BeFalse();
        step.IsNotNeeded.Should().BeFalse();
        step.MarkedAt.Should().BeNull();
        step.MarkedBy.Should().BeNull();
        step.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Create_lehnt_leere_Ids_ab()
    {
        var create = () => DossierStep.Create(DossierStepId.New(), DossierId.Empty, null, ProjectChecklistStepId.New());
        var emptyLink = () => DossierStep.Create(DossierStepId.New(), DossierId.New(), DossierOrderId.Empty, ProjectChecklistStepId.New());
        var emptyPoint = () => DossierStep.Create(DossierStepId.New(), DossierId.New(), null, ProjectChecklistStepId.Empty);
        var emptyId = () => DossierStep.Create(DossierStepId.Empty, DossierId.New(), null, ProjectChecklistStepId.New());

        create.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier_step.dossier_invalid");
        emptyLink.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier_step.order_link_invalid");
        emptyPoint.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier_step.checklist_step_invalid");
        emptyId.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void SetDone_haelt_Benutzer_und_Zeit_fest()
    {
        var step = NewStep();

        step.SetDone(true, At, " anna ");

        step.IsDone.Should().BeTrue();
        step.MarkedAt.Should().Be(At);
        step.MarkedBy.Should().Be("anna");
    }

    [Fact]
    public void SetDone_mit_unveraendertem_Wert_aendert_nichts()
    {
        var step = NewStep();
        step.SetDone(true, At, "anna");

        step.SetDone(true, Later, "beat");

        step.MarkedAt.Should().Be(At);
        step.MarkedBy.Should().Be("anna");
    }

    [Fact]
    public void Zuruecknehmen_haelt_ebenfalls_Benutzer_und_Zeit_fest()
    {
        var step = NewStep();
        step.SetDone(true, At, "anna");

        step.SetDone(false, Later, "beat");

        step.IsDone.Should().BeFalse();
        step.MarkedAt.Should().Be(Later);
        step.MarkedBy.Should().Be("beat");
    }

    [Fact]
    public void SetNotNeeded_laesst_erledigt_unberuehrt()
    {
        var step = NewStep();
        step.SetDone(true, At, "anna");

        step.SetNotNeeded(true, Later, "beat");

        step.IsNotNeeded.Should().BeTrue();
        step.IsDone.Should().BeTrue();
        step.MarkedBy.Should().Be("beat");
    }

    [Fact]
    public void Kennzeichnen_verlangt_einen_Benutzer()
    {
        var step = NewStep();

        var done = () => step.SetDone(true, At, " ");
        var notNeeded = () => step.SetNotNeeded(true, At, string.Empty);

        done.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier_step.actor_required");
        notNeeded.Should().Throw<BusinessRuleViolationException>();
        step.IsDone.Should().BeFalse();
    }

    [Fact]
    public void Zu_langer_Benutzername_wird_auf_die_Spaltenlaenge_gekuerzt()
    {
        var step = NewStep();

        step.SetDone(true, At, new string('x', DossierStep.MarkedByMaxLength + 20));

        step.MarkedBy.Should().HaveLength(DossierStep.MarkedByMaxLength);
    }

    [Fact]
    public void MoveTo_wechselt_das_Dossier_eines_Auftragsschritts()
    {
        var step = NewStep(DossierOrderId.New());
        var target = DossierId.New();

        step.MoveTo(target);

        step.DossierId.Should().Be(target);
    }

    [Fact]
    public void Schritt_der_Dossier_Checkliste_wechselt_das_Dossier_nie()
    {
        var step = NewStep();

        var move = () => step.MoveTo(DossierId.New());

        move.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier_step.not_movable");
    }

    [Fact]
    public void Import_uebernimmt_Kennzeichen_und_Aenderer_nur_bei_gekennzeichneten_Schritten()
    {
        var dossierId = DossierId.New();
        var point = ProjectChecklistStepId.New();

        var marked = DossierStep.Import(
            DossierStepId.New(),
            new DossierStepImportData(dossierId, null, point, true, false, At, "MKO", 4711));
        var unmarked = DossierStep.Import(
            DossierStepId.New(),
            new DossierStepImportData(dossierId, null, point, false, false, At, "MKO", 4712));

        marked.IsDone.Should().BeTrue();
        marked.MarkedAt.Should().Be(At);
        marked.MarkedBy.Should().Be("MKO");
        marked.LegacyId.Should().Be(4711);
        unmarked.MarkedAt.Should().BeNull();
        unmarked.MarkedBy.Should().BeNull();
    }

    [Fact]
    public void Import_verlangt_den_Schluessel_des_Altsystems()
    {
        var import = () => DossierStep.Import(
            DossierStepId.New(),
            new DossierStepImportData(DossierId.New(), null, ProjectChecklistStepId.New(), false, false, null, null, 0));

        import.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier_step.legacy_id_invalid");
    }
}
