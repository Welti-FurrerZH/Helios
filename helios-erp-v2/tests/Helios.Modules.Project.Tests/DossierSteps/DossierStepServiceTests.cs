using FluentAssertions;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Project.Tests.DossierSteps;

/// <summary>Der Dienst zum Anlegen, Umhängen und Entfernen von Schritten (Entwurf 8.3).</summary>
public sealed class DossierStepServiceTests
{
    private static readonly ProjectChecklistStepId A = ProjectChecklistStepId.New();
    private static readonly ProjectChecklistStepId B = ProjectChecklistStepId.New();
    private static readonly ProjectChecklistStepId C = ProjectChecklistStepId.New();
    private static readonly ProjectChecklistStepId X = ProjectChecklistStepId.New();
    private static readonly ProjectChecklistStepId Y = ProjectChecklistStepId.New();

    private readonly StepTestWorld _world = new();
    private readonly DossierId _dossier = DossierId.New();

    private ProjectChecklist OrderChecklist() =>
        _world.Add(StepSample.Checklist(
            "Umzug Auftrag",
            isProject: false,
            points: [StepSample.Point(A, 10, "Auftrag bestätigen"), StepSample.Point(B, 20, "Material"), StepSample.Point(C, 30, "Rapport")]));

    private ProjectChecklist OtherChecklist() =>
        _world.Add(StepSample.Checklist(
            "Lager Auftrag",
            isProject: false,
            points: [StepSample.Point(X, 10, "Einlagern"), StepSample.Point(Y, 20, "Auslagern")]));

    private IReadOnlyList<DossierStep> Level(DossierOrderId? link) =>
        _world.Steps.Live.Where(step => step.DossierId == _dossier && step.DossierOrderId == link).ToList();

    [Fact]
    public async Task ResetAsync_legt_je_nicht_geloeschtem_Punkt_einen_Schritt_an()
    {
        var checklist = OrderChecklist();
        checklist.RemoveStep(B, StepTestClock.Now, "anna");
        var link = DossierOrderId.New();

        var result = await _world.Service.ResetAsync(_dossier, link, checklist.Id.Value, default);

        result.IsSuccess.Should().BeTrue();
        Level(link).Select(step => step.ChecklistStepId).Should().BeEquivalentTo([A, C]);
        Level(link).Should().OnlyContain(step => !step.IsDone && !step.IsNotNeeded && step.DossierId == _dossier);
    }

    [Fact]
    public async Task ResetAsync_ein_zweites_Mal_doppelt_keine_Schritte_und_behaelt_die_Kennzeichen()
    {
        var checklist = OrderChecklist();
        var link = DossierOrderId.New();
        await _world.Service.ResetAsync(_dossier, link, checklist.Id.Value, default);
        var done = Level(link).Single(step => step.ChecklistStepId == A);
        done.SetDone(true, StepTestClock.Now, "anna");

        var result = await _world.Service.ResetAsync(_dossier, link, checklist.Id.Value, default);

        result.IsSuccess.Should().BeTrue();
        Level(link).Should().HaveCount(3);
        _world.Steps.All.Should().HaveCount(3, "keine Zeile wurde gelöscht oder neu angelegt");
        done.IsDone.Should().BeTrue();
    }

    [Fact]
    public async Task ResetAsync_mit_anderer_Checkliste_ersetzt_die_Schritte_der_Ebene()
    {
        var first = OrderChecklist();
        var second = OtherChecklist();
        var link = DossierOrderId.New();
        await _world.Service.ResetAsync(_dossier, link, first.Id.Value, default);
        var old = Level(link).ToList();

        var result = await _world.Service.ResetAsync(_dossier, link, second.Id.Value, default);

        result.IsSuccess.Should().BeTrue();
        old.Should().OnlyContain(step => step.IsDeleted);
        Level(link).Select(step => step.ChecklistStepId).Should().BeEquivalentTo([X, Y]);
    }

    [Fact]
    public async Task ResetAsync_einer_Ebene_beruehrt_die_anderen_Ebenen_nicht()
    {
        var checklist = OrderChecklist();
        var other = OtherChecklist();
        var link = DossierOrderId.New();
        var otherLink = DossierOrderId.New();
        await _world.Service.ResetAsync(_dossier, otherLink, checklist.Id.Value, default);
        await _world.Service.ResetAsync(_dossier, null, checklist.Id.Value, default);

        await _world.Service.ResetAsync(_dossier, link, other.Id.Value, default);
        await _world.Service.ResetAsync(_dossier, otherLink, null, default);

        Level(null).Should().HaveCount(3, "die Dossier-Ebene bleibt unberührt");
        Level(otherLink).Should().BeEmpty();
        Level(link).Should().HaveCount(2);
    }

    [Fact]
    public async Task ResetAsync_ohne_Checkliste_loescht_alle_Schritte_der_Ebene()
    {
        var checklist = OrderChecklist();
        await _world.Service.ResetAsync(_dossier, null, checklist.Id.Value, default);

        var result = await _world.Service.ResetAsync(_dossier, null, null, default);

        result.IsSuccess.Should().BeTrue();
        Level(null).Should().BeEmpty();
        _world.Steps.All.Should().HaveCount(3).And.OnlyContain(step => step.IsDeleted);
    }

    [Fact]
    public async Task ResetAsync_mit_unbekannter_Checkliste_aendert_nichts()
    {
        var checklist = OrderChecklist();
        await _world.Service.ResetAsync(_dossier, null, checklist.Id.Value, default);

        var result = await _world.Service.ResetAsync(_dossier, null, Guid.NewGuid(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        Level(null).Should().HaveCount(3);
    }

    [Fact]
    public async Task ResetAsync_mit_geloeschter_Checkliste_wird_abgelehnt()
    {
        var checklist = OrderChecklist();
        _world.Checklists.Remove(checklist);

        var result = await _world.Service.ResetAsync(_dossier, null, checklist.Id.Value, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("project.dossier_step.checklist_deleted");
        _world.Steps.All.Should().BeEmpty();
    }

    [Fact]
    public async Task MoveAsync_haengt_die_Schritte_der_Verknuepfungen_ins_Zieldossier_um()
    {
        var checklist = OrderChecklist();
        var moved = DossierOrderId.New();
        var stays = DossierOrderId.New();
        await _world.Service.ResetAsync(_dossier, moved, checklist.Id.Value, default);
        await _world.Service.ResetAsync(_dossier, stays, checklist.Id.Value, default);
        await _world.Service.ResetAsync(_dossier, null, checklist.Id.Value, default);
        var target = DossierId.New();

        await _world.Service.MoveAsync([moved], target, default);

        _world.Steps.Live.Where(step => step.DossierOrderId == moved).Should().HaveCount(3)
            .And.OnlyContain(step => step.DossierId == target);
        Level(stays).Should().HaveCount(3);
        Level(null).Should().HaveCount(3);
    }

    [Fact]
    public async Task RemoveAsync_loescht_nur_die_Schritte_der_Verknuepfungen()
    {
        var checklist = OrderChecklist();
        var removed = DossierOrderId.New();
        var stays = DossierOrderId.New();
        await _world.Service.ResetAsync(_dossier, removed, checklist.Id.Value, default);
        await _world.Service.ResetAsync(_dossier, stays, checklist.Id.Value, default);
        await _world.Service.ResetAsync(_dossier, null, checklist.Id.Value, default);

        await _world.Service.RemoveAsync([removed], default);

        Level(removed).Should().BeEmpty();
        _world.Steps.All.Where(step => step.DossierOrderId == removed).Should().OnlyContain(step => step.IsDeleted);
        Level(stays).Should().HaveCount(3);
        Level(null).Should().HaveCount(3);
    }

    [Fact]
    public async Task MoveAsync_und_RemoveAsync_ohne_Verknuepfungen_aendern_nichts()
    {
        var checklist = OrderChecklist();
        await _world.Service.ResetAsync(_dossier, null, checklist.Id.Value, default);

        await _world.Service.MoveAsync([], DossierId.New(), default);
        await _world.Service.RemoveAsync([], default);

        Level(null).Should().HaveCount(3);
    }
}
