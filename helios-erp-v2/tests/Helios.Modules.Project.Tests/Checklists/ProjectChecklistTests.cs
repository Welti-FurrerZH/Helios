using FluentAssertions;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Tests.Checklists;

public sealed class ProjectChecklistTests
{
    private static readonly DateTimeOffset Now = FakeClock.Now;

    private static ProjectChecklist NewChecklist(params ProjectChecklistStepData[] steps) =>
        ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings("Umzug Inland", Sample.Department, Sample.Branch), steps);

    private static string RuleOf(Action action) =>
        action.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    [Fact]
    public void Create_uebernimmt_Angaben_und_Punkte()
    {
        var checklist = ProjectChecklist.Create(
            ProjectChecklistId.New(),
            new ProjectChecklistSettings("  Umzug   Inland ", Sample.Department, Sample.Branch, IsProject: true, IsSerialInvoice: true, IsPreliminaryPayment: true),
            [
                new ProjectChecklistStepData(null, 2, " Auftrag  bestätigen ", 30, ProjectChecklistStep.OrderContext, ProjectChecklistStep.QuotationContext, 12, true, true, true, 501),
                Sample.Step(1, "Offerte erstellen"),
            ],
            legacyId: 7);

        checklist.Name.Should().Be("Umzug Inland");
        checklist.DepartmentId.Should().Be(Sample.Department);
        checklist.BranchId.Should().Be(Sample.Branch);
        checklist.IsProject.Should().BeTrue();
        checklist.IsSerialInvoice.Should().BeTrue();
        checklist.IsPreliminaryPayment.Should().BeTrue();
        checklist.LegacyId.Should().Be(7);
        checklist.Revision.Should().Be(0);

        checklist.ActiveSteps.Select(step => step.Name).Should().Equal("Offerte erstellen", "Auftrag bestätigen");
        var second = checklist.ActiveSteps[1];
        second.SortOrder.Should().Be(2);
        second.OrderStatus.Should().Be(30);
        second.ContextType.Should().Be(15);
        second.ReferenceContextType.Should().Be(10);
        second.TextDocumentLegacyId.Should().Be(12);
        second.IsUserInput.Should().BeTrue();
        second.IsRequired.Should().BeTrue();
        second.IsMultipleUse.Should().BeTrue();
        second.LegacyId.Should().Be(501);
        second.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_laesst_leere_Bezeichnung_fuer_Altdaten_zu()
    {
        var checklist = ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings(null), [Sample.Step(0, null)]);

        checklist.Name.Should().BeEmpty();
        checklist.DepartmentId.Should().BeNull();
        checklist.BranchId.Should().BeNull();
        checklist.ActiveSteps.Should().ContainSingle().Which.Name.Should().BeEmpty();
    }

    [Fact]
    public void Create_lehnt_leere_Id_ab()
    {
        var action = () => ProjectChecklist.Create(ProjectChecklistId.Empty, new ProjectChecklistSettings("Umzug"));

        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_prueft_die_Angaben_der_Checkliste()
    {
        RuleOf(() => ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings(new string('n', ProjectChecklist.NameMaxLength + 1))))
            .Should().Be("project.checklist.name_too_long");
        RuleOf(() => ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings("Umzug", Guid.Empty)))
            .Should().Be("project.checklist.department_invalid");
        RuleOf(() => ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings("Umzug", Sample.Department, Guid.Empty)))
            .Should().Be("project.checklist.branch_invalid");
    }

    [Fact]
    public void Create_prueft_die_Punkte()
    {
        RuleOf(() => NewChecklist(Sample.Step(-1, "Punkt"))).Should().Be("project.checklist.step_sort_order_negative");
        RuleOf(() => NewChecklist(Sample.Step(1, new string('n', ProjectChecklistStep.NameMaxLength + 1)))).Should().Be("project.checklist.step_name_too_long");
        RuleOf(() => NewChecklist(new ProjectChecklistStepData(null, 1, "Punkt", OrderStatus: -1))).Should().Be("project.checklist.step_order_status_negative");
        RuleOf(() => NewChecklist(new ProjectChecklistStepData(null, 1, "Punkt", ContextType: -1))).Should().Be("project.checklist.step_context_negative");
        RuleOf(() => NewChecklist(new ProjectChecklistStepData(null, 1, "Punkt", ReferenceContextType: -1))).Should().Be("project.checklist.step_context_negative");
        RuleOf(() => NewChecklist(new ProjectChecklistStepData(null, 1, "Punkt", TextDocumentLegacyId: 0))).Should().Be("project.checklist.step_document_invalid");
        RuleOf(() => NewChecklist(new ProjectChecklistStepData(null, 1, "Punkt", TextDocumentId: Guid.Empty))).Should().Be("project.checklist.step_document_invalid");
    }

    [Fact]
    public void Punkt_fuehrt_das_Dokument_neben_der_alten_Nummer()
    {
        var document = Guid.NewGuid();
        var other = Guid.NewGuid();
        var checklist = NewChecklist(
            new ProjectChecklistStepData(null, 1, "Mit Dokument", TextDocumentLegacyId: 12, TextDocumentId: document),
            Sample.Step(2, "Ohne Dokument"));
        var first = checklist.ActiveSteps[0];
        var second = checklist.ActiveSteps[1];

        first.TextDocumentId.Should().Be(document);
        first.TextDocumentLegacyId.Should().Be(12);
        second.TextDocumentId.Should().BeNull();

        checklist.Change(
            new ProjectChecklistSettings("Umzug Inland", Sample.Department, Sample.Branch),
            [
                new ProjectChecklistStepData(first.Id, 1, "Mit Dokument", TextDocumentId: other),
                new ProjectChecklistStepData(second.Id, 2, "Ohne Dokument"),
            ],
            Now,
            "anna");

        first.TextDocumentId.Should().Be(other);
        first.TextDocumentLegacyId.Should().BeNull("die Maske leert die alte Nummer, wenn der Benutzer das Dokument ändert");
        second.TextDocumentId.Should().BeNull();
    }

    [Fact]
    public void LinkStepTextDocument_traegt_das_Dokument_nach_und_erhoeht_die_Revision()
    {
        var document = Guid.NewGuid();
        var checklist = NewChecklist(
            new ProjectChecklistStepData(null, 1, "Aktiv", TextDocumentLegacyId: 12),
            new ProjectChecklistStepData(null, 2, "Entfernt", TextDocumentLegacyId: 13));
        var active = checklist.ActiveSteps[0];
        var removed = checklist.ActiveSteps[1];
        checklist.RemoveStep(removed.Id, Now, "anna");
        var revision = checklist.Revision;

        var linked = checklist.LinkStepTextDocument(active.Id, document);
        var linkedRemoved = checklist.LinkStepTextDocument(removed.Id, document);

        linked.Should().BeTrue();
        linkedRemoved.Should().BeTrue("Schritte bestehender Dossiers verweisen auch auf gelöschte Punkte");
        active.TextDocumentId.Should().Be(document);
        active.TextDocumentLegacyId.Should().Be(12, "die alte Nummer bleibt daneben erhalten");
        removed.TextDocumentId.Should().Be(document);
        checklist.Revision.Should().Be(revision + 2);
    }

    [Fact]
    public void LinkStepTextDocument_laesst_ein_vorhandenes_Dokument_stehen_und_prueft_die_Angaben()
    {
        var document = Guid.NewGuid();
        var checklist = NewChecklist(new ProjectChecklistStepData(null, 1, "Punkt", TextDocumentId: document));
        var step = checklist.ActiveSteps[0];

        var linked = checklist.LinkStepTextDocument(step.Id, Guid.NewGuid());

        linked.Should().BeFalse();
        step.TextDocumentId.Should().Be(document);
        checklist.Revision.Should().Be(0);
        RuleOf(() => checklist.LinkStepTextDocument(step.Id, Guid.Empty)).Should().Be("project.checklist.step_document_invalid");
        RuleOf(() => checklist.LinkStepTextDocument(ProjectChecklistStepId.New(), Guid.NewGuid())).Should().Be("project.checklist.step_unknown");
    }

    [Fact]
    public void Create_lehnt_doppelte_Id_eines_Punktes_ab()
    {
        var stepId = ProjectChecklistStepId.New();

        RuleOf(() => NewChecklist(new ProjectChecklistStepData(stepId, 1, "Erster"), new ProjectChecklistStepData(stepId, 2, "Zweiter")))
            .Should().Be("project.checklist.step_duplicate");
        RuleOf(() => NewChecklist(new ProjectChecklistStepData(ProjectChecklistStepId.Empty, 1, "Erster")))
            .Should().Be("project.checklist.step_duplicate");
    }

    [Fact]
    public void Change_aendert_fuegt_hinzu_und_loescht_Punkte()
    {
        var checklist = NewChecklist(Sample.Step(1, "Erster"), Sample.Step(2, "Zweiter"), Sample.Step(3, "Dritter"));
        var first = checklist.ActiveSteps[0];
        var second = checklist.ActiveSteps[1];
        var third = checklist.ActiveSteps[2];

        checklist.Change(
            new ProjectChecklistSettings("Umzug Ausland", Sample.OtherDepartment, null, IsProject: true),
            [
                new ProjectChecklistStepData(third.Id, 1, "Dritter zuerst", IsRequired: true),
                new ProjectChecklistStepData(first.Id, 2, "Erster"),
                Sample.Step(3, "Neu"),
            ],
            Now,
            "anna");

        checklist.Name.Should().Be("Umzug Ausland");
        checklist.DepartmentId.Should().Be(Sample.OtherDepartment);
        checklist.BranchId.Should().BeNull();
        checklist.IsProject.Should().BeTrue();
        checklist.Revision.Should().Be(1);

        checklist.ActiveSteps.Select(step => step.Name).Should().Equal("Dritter zuerst", "Erster", "Neu");
        checklist.ActiveSteps[0].Id.Should().Be(third.Id, "ein geänderter Punkt behält seine Id; Schritte der Dossiers verweisen darauf");
        checklist.ActiveSteps[0].IsRequired.Should().BeTrue();

        checklist.Steps.Should().HaveCount(4, "ein entfernter Punkt bleibt als gelöschte Zeile erhalten");
        second.IsDeleted.Should().BeTrue();
        second.DeletedAt.Should().Be(Now);
        second.DeletedBy.Should().Be("anna");
        checklist.AllStepsInOrder.Should().Contain(second);
    }

    [Fact]
    public void Change_lehnt_unbekannten_geloeschten_und_doppelten_Punkt_ab()
    {
        var checklist = NewChecklist(Sample.Step(1, "Erster"), Sample.Step(2, "Zweiter"));
        var first = checklist.ActiveSteps[0];
        var second = checklist.ActiveSteps[1];
        checklist.RemoveStep(second.Id, Now, "anna");

        RuleOf(() => checklist.Change(new ProjectChecklistSettings("Umzug"), [new ProjectChecklistStepData(ProjectChecklistStepId.New(), 1, "Fremd")], Now, "anna"))
            .Should().Be("project.checklist.step_unknown");
        RuleOf(() => checklist.Change(new ProjectChecklistSettings("Umzug"), [new ProjectChecklistStepData(second.Id, 1, "Gelöscht")], Now, "anna"))
            .Should().Be("project.checklist.step_unknown");
        RuleOf(() => checklist.Change(
                new ProjectChecklistSettings("Umzug"),
                [new ProjectChecklistStepData(first.Id, 1, "Erster"), new ProjectChecklistStepData(first.Id, 2, "Nochmals")],
                Now,
                "anna"))
            .Should().Be("project.checklist.step_duplicate");
    }

    [Fact]
    public void Abgelehnte_Aenderung_laesst_die_Checkliste_unberuehrt()
    {
        var checklist = NewChecklist(Sample.Step(1, "Erster"));
        var first = checklist.ActiveSteps[0];

        var action = () => checklist.Change(
            new ProjectChecklistSettings("Anders", Sample.OtherDepartment),
            [new ProjectChecklistStepData(first.Id, 5, "Geändert"), Sample.Step(-1, "Ungültig")],
            Now,
            "anna");

        action.Should().Throw<BusinessRuleViolationException>();
        checklist.Name.Should().Be("Umzug Inland");
        checklist.DepartmentId.Should().Be(Sample.Department);
        checklist.Revision.Should().Be(0);
        checklist.Steps.Should().ContainSingle();
        first.Name.Should().Be("Erster");
        first.SortOrder.Should().Be(1);
    }

    [Fact]
    public void RemoveStep_markiert_den_Punkt_als_geloescht()
    {
        var checklist = NewChecklist(Sample.Step(1, "Erster"), Sample.Step(2, "Zweiter"));
        var first = checklist.ActiveSteps[0];

        checklist.RemoveStep(first.Id, Now, "anna");

        checklist.ActiveSteps.Select(step => step.Name).Should().Equal("Zweiter");
        checklist.Steps.Should().HaveCount(2);
        checklist.Revision.Should().Be(1);
        RuleOf(() => checklist.RemoveStep(first.Id, Now, "anna")).Should().Be("project.checklist.step_unknown");
    }

    [Fact]
    public void ActiveSteps_ordnet_nach_Sortierung_und_bei_Gleichstand_nach_Id()
    {
        var earlier = ProjectChecklistStepId.From(Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var later = ProjectChecklistStepId.From(Guid.Parse("00000000-0000-0000-0000-000000000002"));

        var checklist = NewChecklist(
            new ProjectChecklistStepData(later, 1, "B"),
            new ProjectChecklistStepData(earlier, 1, "A"),
            Sample.Step(0, "Zuerst"));

        checklist.ActiveSteps.Select(step => step.Name).Should().Equal("Zuerst", "A", "B");
    }
}
