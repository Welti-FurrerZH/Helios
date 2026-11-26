using FluentAssertions;
using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Project.Tests.DossierSteps;

/// <summary>Zuweisen, Abhaken und Anzeigen der Schritte (Entwurf 4.2, 5, 8.4).</summary>
public sealed class DossierStepHandlerTests
{
    private static readonly Guid Template = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private readonly ProjectChecklistStepId _offer = ProjectChecklistStepId.New();
    private readonly ProjectChecklistStepId _confirm = ProjectChecklistStepId.New();
    private readonly ProjectChecklistStepId _dispatch = ProjectChecklistStepId.New();
    private readonly ProjectChecklistStepId _survey = ProjectChecklistStepId.New();
    private readonly ProjectChecklistStepId _close = ProjectChecklistStepId.New();
    private readonly StepTestWorld _world = new();
    private readonly Dossier _dossier;
    private readonly ProjectChecklist _checklist;

    public DossierStepHandlerTests()
    {
        _dossier = _world.Add(StepSample.NewDossier(StepSample.Quotation, "O-2026-0815"));
        _checklist = _world.Add(StepSample.Checklist(
            "Umzug Dossier",
            points:
            [
                StepSample.Point(_offer, 10, "Offerte prüfen", contextType: 10, referenceContextType: 10),
                StepSample.Point(_confirm, 20, "Auftrag bestätigen", required: true),
                StepSample.Point(_dispatch, 30, "Disposition", required: true, userInput: true),
                StepSample.Point(_survey, 40, "Umfrage senden", contextType: 1000, referenceContextType: 15, textDocumentId: Template),
                StepSample.Point(_close, 50, "Abschluss", required: true),
            ]));
    }

    private static string? RuleOf(FluentResults.IResultBase result) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey] as string;

    private async Task AssignAsync(Guid? checklistId = null)
    {
        var result = await _world.Assign().Handle(new AssignDossierChecklist(_dossier.Id.Value, _dossier.Version, checklistId ?? _checklist.Id.Value), default);
        result.IsSuccess.Should().BeTrue();
    }

    private Task<FluentResults.Result> DoneAsync(ProjectChecklistStepId point, bool value, DossierOrderId? link = null)
    {
        var step = _world.StepFor(_dossier, point, link);
        return _world.Done().Handle(new SetDossierStepDone(_dossier.Id.Value, step.Id.Value, step.Version, value), default);
    }

    private async Task<DossierChecklistDto> ListAsync(DossierOrderId? link = null)
    {
        var result = await _world.List().Handle(new ListDossierSteps(_dossier.Id.Value, link?.Value), default);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    // ---- Checkliste zuweisen ------------------------------------------------

    [Fact]
    public async Task Zuweisen_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var result = await _world.Assign(StepTestUser.Reader())
            .Handle(new AssignDossierChecklist(_dossier.Id.Value, 0, _checklist.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Steps.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Zuweisen_an_ein_unbekanntes_Dossier_wird_abgelehnt()
    {
        var result = await _world.Assign().Handle(new AssignDossierChecklist(Guid.NewGuid(), 0, _checklist.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Zuweisen_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var result = await _world.Assign().Handle(new AssignDossierChecklist(_dossier.Id.Value, 42, _checklist.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _dossier.ChecklistId.Should().BeNull();
    }

    [Fact]
    public async Task Zuweisen_an_ein_inaktives_Dossier_wird_abgelehnt()
    {
        _dossier.SetActive(false);

        var result = await _world.Assign().Handle(new AssignDossierChecklist(_dossier.Id.Value, 0, _checklist.Id.Value), default);

        RuleOf(result).Should().Be("project.dossier_step.dossier_inactive");
        _world.Steps.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Zuweisen_verlangt_eine_Checkliste_mit_Projekt()
    {
        var orderChecklist = _world.Add(StepSample.Checklist("Auftrag", isProject: false, points: [StepSample.Point(ProjectChecklistStepId.New(), 1, "A")]));

        var result = await _world.Assign().Handle(new AssignDossierChecklist(_dossier.Id.Value, 0, orderChecklist.Id.Value), default);

        RuleOf(result).Should().Be("project.dossier_step.checklist_not_for_dossier");
        _dossier.ChecklistId.Should().BeNull();
    }

    [Fact]
    public async Task Zuweisen_verlangt_die_Sparte_des_Dossiers()
    {
        var other = _world.Add(StepSample.Checklist("Andere Sparte", branchId: StepSample.OtherBranch, points: [StepSample.Point(ProjectChecklistStepId.New(), 1, "A")]));

        var result = await _world.Assign().Handle(new AssignDossierChecklist(_dossier.Id.Value, 0, other.Id.Value), default);

        RuleOf(result).Should().Be("project.dossier_step.checklist_branch_mismatch");
    }

    [Fact]
    public async Task Zuweisen_einer_geloeschten_oder_unbekannten_Checkliste_wird_abgelehnt()
    {
        var deleted = _world.Add(StepSample.Checklist("Alt", points: [StepSample.Point(ProjectChecklistStepId.New(), 1, "A")]));
        _world.Checklists.Remove(deleted);

        var deletedResult = await _world.Assign().Handle(new AssignDossierChecklist(_dossier.Id.Value, 0, deleted.Id.Value), default);
        var unknownResult = await _world.Assign().Handle(new AssignDossierChecklist(_dossier.Id.Value, 0, Guid.NewGuid()), default);

        RuleOf(deletedResult).Should().Be("project.dossier_step.checklist_deleted");
        unknownResult.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _world.Steps.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Zuweisen_setzt_die_Checkliste_und_legt_je_nicht_geloeschtem_Punkt_einen_Schritt_an()
    {
        _checklist.RemoveStep(_close, StepTestClock.Now, "anna");

        await AssignAsync();

        _dossier.ChecklistId.Should().Be(_checklist.Id.Value);
        _world.Dossiers.Received(1).Update(_dossier);
        _world.LevelOf(_dossier).Select(step => step.ChecklistStepId).Should().BeEquivalentTo([_offer, _confirm, _dispatch, _survey]);
        _world.LevelOf(_dossier).Should().OnlyContain(step => !step.IsDone && !step.IsNotNeeded && !step.IsOrderStep);
    }

    [Fact]
    public async Task Dieselbe_Checkliste_erneut_zuweisen_aendert_nichts()
    {
        await AssignAsync();
        (await DoneAsync(_offer, true)).IsSuccess.Should().BeTrue();

        await AssignAsync();

        _world.Steps.All.Should().HaveCount(5, "es entstehen keine Doppel");
        _world.StepFor(_dossier, _offer).IsDone.Should().BeTrue();
    }

    [Fact]
    public async Task Wechsel_der_Checkliste_ersetzt_nur_die_Schritte_des_Dossiers_und_belebt_keinen_Auftrag_wieder()
    {
        await AssignAsync();
        var oldSteps = _world.LevelOf(_dossier).ToList();

        // Schritte zweier Aufträge: einer lebt, einer gehört zu einem gelöschten Auftrag (F-04).
        var orderChecklist = _world.Add(StepSample.Checklist("Auftrag", isProject: false, points: [StepSample.Point(ProjectChecklistStepId.New(), 1, "Rapport")]));
        var liveLink = DossierOrderId.New();
        var deletedLink = DossierOrderId.New();
        await _world.Service.ResetAsync(_dossier.Id, liveLink, orderChecklist.Id.Value, default);
        await _world.Service.ResetAsync(_dossier.Id, deletedLink, orderChecklist.Id.Value, default);
        await _world.Service.RemoveAsync([deletedLink], default);
        var liveOrderStep = _world.LevelOf(_dossier, liveLink).Single();
        liveOrderStep.SetDone(true, StepTestClock.Now, "anna");

        var replacementPoint = ProjectChecklistStepId.New();
        var replacement = _world.Add(StepSample.Checklist("Umzug Dossier neu", points: [StepSample.Point(replacementPoint, 1, "Neu")]));
        await AssignAsync(replacement.Id.Value);

        _dossier.ChecklistId.Should().Be(replacement.Id.Value);
        oldSteps.Should().OnlyContain(step => step.IsDeleted);
        _world.LevelOf(_dossier).Should().ContainSingle().Which.ChecklistStepId.Should().Be(replacementPoint);
        liveOrderStep.IsDeleted.Should().BeFalse();
        liveOrderStep.IsDone.Should().BeTrue();
        _world.Steps.All.Where(step => step.DossierOrderId == deletedLink).Should().OnlyContain(
            step => step.IsDeleted,
            "der Wechsel der Dossier-Checkliste belebt die Schritte eines gelöschten Auftrags nicht wieder");
    }

    [Fact]
    public async Task Keine_Checkliste_entfernt_die_Schritte_des_Dossiers()
    {
        await AssignAsync();

        var result = await _world.Assign().Handle(new AssignDossierChecklist(_dossier.Id.Value, 0, null), default);

        result.IsSuccess.Should().BeTrue();
        _dossier.ChecklistId.Should().BeNull();
        _world.LevelOf(_dossier).Should().BeEmpty();
    }

    [Fact]
    public void Leere_Id_der_Checkliste_ist_ein_Eingabefehler()
    {
        var validation = new AssignDossierChecklistValidator().Validate(new AssignDossierChecklist(Guid.NewGuid(), 0, Guid.Empty));

        validation.IsValid.Should().BeFalse();
    }

    // ---- erledigt -----------------------------------------------------------

    [Fact]
    public async Task Erledigt_setzen_haelt_Benutzer_und_Zeit_fest()
    {
        await AssignAsync();

        var result = await DoneAsync(_offer, true);

        result.IsSuccess.Should().BeTrue();
        var step = _world.StepFor(_dossier, _offer);
        step.IsDone.Should().BeTrue();
        step.MarkedBy.Should().Be("anna");
        step.MarkedAt.Should().Be(StepTestClock.Now);
    }

    [Fact]
    public async Task Erledigt_an_einem_gesperrten_zwingenden_Schritt_lehnt_der_Server_ab()
    {
        await AssignAsync();

        var result = await DoneAsync(_dispatch, true);

        RuleOf(result).Should().Be("project.dossier_step.locked");
        _world.StepFor(_dossier, _dispatch).IsDone.Should().BeFalse();
    }

    [Fact]
    public async Task Zwingende_Schritte_lassen_sich_der_Reihe_nach_erledigen()
    {
        await AssignAsync();

        (await DoneAsync(_confirm, true)).IsSuccess.Should().BeTrue();
        (await DoneAsync(_dispatch, true)).IsSuccess.Should().BeTrue();
        (await DoneAsync(_close, true)).IsSuccess.Should().BeTrue();

        _world.LevelOf(_dossier).Where(step => step.ChecklistStepId != _offer && step.ChecklistStepId != _survey)
            .Should().OnlyContain(step => step.IsDone);
    }

    [Fact]
    public async Task Zuruecknehmen_eines_zwingenden_Schritts_setzt_die_folgenden_zwingenden_zurueck()
    {
        await AssignAsync();
        await DoneAsync(_offer, true);
        await DoneAsync(_confirm, true);
        await DoneAsync(_dispatch, true);
        await DoneAsync(_close, true);

        var result = await DoneAsync(_confirm, false);

        result.IsSuccess.Should().BeTrue();
        _world.StepFor(_dossier, _confirm).IsDone.Should().BeFalse();
        _world.StepFor(_dossier, _dispatch).IsDone.Should().BeFalse();
        _world.StepFor(_dossier, _close).IsDone.Should().BeFalse();
        _world.StepFor(_dossier, _offer).IsDone.Should().BeTrue("nicht zwingende Schritte bleiben");
    }

    [Fact]
    public async Task Erledigt_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        await AssignAsync();
        var step = _world.StepFor(_dossier, _offer);

        var result = await _world.Done().Handle(new SetDossierStepDone(_dossier.Id.Value, step.Id.Value, 7, true), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        step.IsDone.Should().BeFalse();
    }

    [Fact]
    public async Task Schritt_eines_anderen_Dossiers_wird_nicht_gefunden()
    {
        await AssignAsync();
        var other = _world.Add(StepSample.NewDossier());
        var step = _world.StepFor(_dossier, _offer);

        var result = await _world.Done().Handle(new SetDossierStepDone(other.Id.Value, step.Id.Value, 0, true), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Inaktives_Dossier_ist_nur_lesbar()
    {
        await AssignAsync();
        _dossier.SetActive(false);

        var done = await DoneAsync(_offer, true);
        var notNeeded = await _world.NotNeeded().Handle(
            new SetDossierStepNotNeeded(_dossier.Id.Value, _world.StepFor(_dossier, _offer).Id.Value, 0, true), default);

        RuleOf(done).Should().Be("project.dossier_step.dossier_inactive");
        RuleOf(notNeeded).Should().Be("project.dossier_step.dossier_inactive");
    }

    [Fact]
    public async Task Abgeschlossenes_Dossier_bleibt_fuer_Schritte_bearbeitbar()
    {
        await AssignAsync();
        _dossier.SetClosingDate(new DateOnly(2026, 11, 1));

        var result = await DoneAsync(_offer, true);

        result.IsSuccess.Should().BeTrue("R-25: gesperrt werden nur Auftrags- und Rechnungsleiste");
    }

    [Fact]
    public async Task Erledigt_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        await AssignAsync();
        var step = _world.StepFor(_dossier, _offer);

        var result = await _world.Done(StepTestUser.Reader()).Handle(new SetDossierStepDone(_dossier.Id.Value, step.Id.Value, 0, true), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Die_Kette_eines_Auftrags_haengt_nicht_an_den_Schritten_des_Dossiers()
    {
        await AssignAsync();
        var orderFirst = ProjectChecklistStepId.New();
        var orderSecond = ProjectChecklistStepId.New();
        var orderChecklist = _world.Add(StepSample.Checklist(
            "Auftrag",
            isProject: false,
            points: [StepSample.Point(orderFirst, 1, "Bestätigen", required: true), StepSample.Point(orderSecond, 2, "Rapport", required: true)]));
        var link = DossierOrderId.New();
        await _world.Service.ResetAsync(_dossier.Id, link, orderChecklist.Id.Value, default);

        var first = await DoneAsync(orderFirst, true, link);
        var second = await DoneAsync(orderSecond, true, link);

        first.IsSuccess.Should().BeTrue("der erste zwingende Schritt des Auftrags ist frei, auch wenn die Dossier-Kette offen ist");
        second.IsSuccess.Should().BeTrue();
    }

    // ---- nicht benötigt -----------------------------------------------------

    [Fact]
    public async Task Nicht_benoetigt_nimmt_den_Schritt_aus_der_Kette_und_gibt_den_naechsten_frei()
    {
        await AssignAsync();
        var confirm = _world.StepFor(_dossier, _confirm);

        var result = await _world.NotNeeded().Handle(
            new SetDossierStepNotNeeded(_dossier.Id.Value, confirm.Id.Value, confirm.Version, true), default);
        var dispatch = await DoneAsync(_dispatch, true);

        result.IsSuccess.Should().BeTrue();
        confirm.IsNotNeeded.Should().BeTrue();
        confirm.IsDone.Should().BeFalse();
        confirm.MarkedBy.Should().Be("anna");
        dispatch.IsSuccess.Should().BeTrue("der erste Schritt der Kette ist jetzt «Disposition»");
    }

    [Fact]
    public async Task Nicht_benoetigt_zuruecknehmen_bringt_den_Schritt_in_die_Kette_zurueck()
    {
        await AssignAsync();
        var confirm = _world.StepFor(_dossier, _confirm);
        await _world.NotNeeded().Handle(new SetDossierStepNotNeeded(_dossier.Id.Value, confirm.Id.Value, 0, true), default);

        var result = await _world.NotNeeded().Handle(new SetDossierStepNotNeeded(_dossier.Id.Value, confirm.Id.Value, 0, false), default);
        var dispatch = await DoneAsync(_dispatch, true);

        result.IsSuccess.Should().BeTrue();
        confirm.IsNotNeeded.Should().BeFalse();
        RuleOf(dispatch).Should().Be("project.dossier_step.locked");
    }

    // ---- Anzeige -------------------------------------------------------------

    [Fact]
    public async Task Anzeige_ohne_Leserecht_wird_abgelehnt()
    {
        var result = await _world.List(StepTestUser.Nobody()).Handle(new ListDossierSteps(_dossier.Id.Value, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Anzeige_liefert_die_Schritte_in_ihrer_Reihenfolge_mit_der_Entscheidungstabelle()
    {
        await AssignAsync();
        await DoneAsync(_confirm, true);

        var list = await ListAsync();

        list.DossierId.Should().Be(_dossier.Id.Value);
        list.DossierOrderId.Should().BeNull();
        list.ChecklistId.Should().Be(_checklist.Id.Value);
        list.ChecklistName.Should().Be("Umzug Dossier");
        list.IsChecklistDeleted.Should().BeFalse();
        list.IsReadOnly.Should().BeFalse();
        list.Steps.Select(step => step.Name).Should().Equal("Offerte prüfen", "Auftrag bestätigen", "Disposition", "Umfrage senden", "Abschluss");

        var confirm = list.Steps[1];
        confirm.IsDone.Should().BeTrue();
        confirm.CanSetDone.Should().BeTrue();
        confirm.IsRequired.Should().BeTrue();
        confirm.MarkedBy.Should().Be("anna");
        confirm.MarkedAt.Should().Be(StepTestClock.Now);

        var dispatch = list.Steps[2];
        dispatch.CanSetDone.Should().BeTrue("der vorherige Schritt der Kette ist erledigt");
        dispatch.IsUserInput.Should().BeTrue();
        dispatch.MarkedBy.Should().BeNull();
        dispatch.MarkedAt.Should().BeNull();

        list.Steps[4].CanSetDone.Should().BeFalse("«Disposition» ist nicht erledigt");
    }

    [Fact]
    public async Task Anzeige_bildet_Aktion_und_Bezug_nach_Anwendung_und_Referenz()
    {
        await AssignAsync();

        var list = await ListAsync();

        var offer = list.Steps.Single(step => step.ChecklistStepId == _offer.Value);
        offer.Action.Should().Be(ChecklistStepActionKind.OpenQuotation);
        offer.ContextType.Should().Be(10);
        offer.ReferenceContextType.Should().Be(10);
        offer.ReferenceId.Should().Be(StepSample.Quotation);
        offer.ReferenceNumber.Should().Be("O-2026-0815");
        offer.IsActionEnabled.Should().BeTrue();

        var survey = list.Steps.Single(step => step.ChecklistStepId == _survey.Value);
        survey.Action.Should().Be(ChecklistStepActionKind.CreateDocument);
        survey.ReferenceId.Should().BeNull("Referenz 15 gilt nur in einer Auftrags-Checkliste");
        survey.TextDocumentId.Should().Be(Template);
        survey.IsActionEnabled.Should().BeFalse("Papiere folgen erst mit C-045");

        var confirm = list.Steps.Single(step => step.ChecklistStepId == _confirm.Value);
        confirm.Action.Should().Be(ChecklistStepActionKind.None);
        confirm.IsActionEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_Offerte_ist_Offerte_oeffnen_gesperrt()
    {
        var dossier = _world.Add(StepSample.NewDossier());
        await _world.Assign().Handle(new AssignDossierChecklist(dossier.Id.Value, 0, _checklist.Id.Value), default);

        var result = await _world.List().Handle(new ListDossierSteps(dossier.Id.Value, null), default);

        var offer = result.Value.Steps.Single(step => step.ChecklistStepId == _offer.Value);
        offer.ReferenceId.Should().BeNull();
        offer.ReferenceNumber.Should().BeNull();
        offer.IsActionEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Leser_und_inaktives_Dossier_sehen_die_Checkliste_nur_lesend()
    {
        await AssignAsync();

        var reader = await _world.List(StepTestUser.Reader()).Handle(new ListDossierSteps(_dossier.Id.Value, null), default);
        _dossier.SetActive(false);
        var inactive = await ListAsync();

        reader.Value.IsReadOnly.Should().BeTrue();
        inactive.IsReadOnly.Should().BeTrue();
        inactive.Steps.Should().HaveCount(5);
    }

    [Fact]
    public async Task Geloeschte_Punkte_und_Checklisten_beschriften_ihre_Schritte_weiter()
    {
        await AssignAsync();
        _checklist.RemoveStep(_survey, StepTestClock.Now, "anna");
        _world.Checklists.Remove(_checklist);

        var list = await ListAsync();

        list.IsChecklistDeleted.Should().BeTrue();
        list.ChecklistName.Should().Be("Umzug Dossier");
        var survey = list.Steps.Single(step => step.ChecklistStepId == _survey.Value);
        survey.IsChecklistStepDeleted.Should().BeTrue();
        survey.Name.Should().Be("Umfrage senden");
    }

    [Fact]
    public async Task Gleiche_Sortierung_ordnet_nach_der_Id_des_Punktes()
    {
        var low = ProjectChecklistStepId.From(Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var high = ProjectChecklistStepId.From(Guid.Parse("00000000-0000-0000-0000-000000000002"));
        var tie = _world.Add(StepSample.Checklist("Gleichstand", points: [StepSample.Point(high, 5, "Zwei"), StepSample.Point(low, 5, "Eins")]));
        await AssignAsync(tie.Id.Value);

        var list = await ListAsync();

        list.Steps.Select(step => step.Name).Should().Equal("Eins", "Zwei");
    }

    [Fact]
    public async Task Auftrags_Checkliste_ohne_bekannte_Verknuepfung_wird_nicht_gefunden()
    {
        var result = await _world.List(links: new UnavailableDossierOrderLinkLookup())
            .Handle(new ListDossierSteps(_dossier.Id.Value, Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Auftrags_Checkliste_zeigt_die_Schritte_des_Auftrags_mit_dem_Auftrag_als_Bezug()
    {
        await AssignAsync();
        var open = ProjectChecklistStepId.New();
        var paper = ProjectChecklistStepId.New();
        var orderChecklist = _world.Add(StepSample.Checklist(
            "Auftrag",
            isProject: false,
            points: [StepSample.Point(open, 1, "Auftrag öffnen", contextType: 15, referenceContextType: 15), StepSample.Point(paper, 2, "Auftragsschein", contextType: 1001, referenceContextType: 15)]));
        var link = DossierOrderId.New();
        _world.OrderLinks.Add(new DossierOrderLinkInfo(link, _dossier.Id, StepSample.Order, orderChecklist.Id.Value));
        await _world.Service.ResetAsync(_dossier.Id, link, orderChecklist.Id.Value, default);

        var list = await ListAsync(link);

        list.DossierOrderId.Should().Be(link.Value);
        list.ChecklistId.Should().Be(orderChecklist.Id.Value);
        list.ChecklistName.Should().Be("Auftrag");
        list.Steps.Should().HaveCount(2);
        list.Steps[0].Action.Should().Be(ChecklistStepActionKind.OpenOrder);
        list.Steps[0].ReferenceId.Should().Be(StepSample.Order);
        list.Steps[0].ReferenceNumber.Should().BeNull();
        list.Steps[0].IsActionEnabled.Should().BeTrue();
        list.Steps[1].Action.Should().Be(ChecklistStepActionKind.PrintWorkingPaper);
        list.Steps[1].IsActionEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Verknuepfung_eines_anderen_Dossiers_wird_nicht_gefunden()
    {
        var link = DossierOrderId.New();
        _world.OrderLinks.Add(new DossierOrderLinkInfo(link, DossierId.New(), StepSample.Order, null));

        var result = await _world.List().Handle(new ListDossierSteps(_dossier.Id.Value, link.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Schritt_ohne_bekannten_Punkt_wird_ausgelassen()
    {
        await AssignAsync();
        _world.Steps.Seed(DossierStep.Create(DossierStepId.New(), _dossier.Id, null, ProjectChecklistStepId.New()));

        var list = await ListAsync();

        list.Steps.Should().HaveCount(5);
    }
}
