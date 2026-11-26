using FluentAssertions;
using Helios.Modules.Project.Application.Checklists;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Project.Tests.Checklists;

public sealed class ProjectChecklistHandlerTests
{
    private readonly InMemoryProjectChecklistRepository _repository = new();
    private readonly FakeClock _clock = new();

    private async Task<ProjectChecklist> SeedAsync(
        string name,
        Guid? departmentId = null,
        Guid? branchId = null,
        bool isProject = false,
        params ProjectChecklistStepData[] steps)
    {
        var checklist = ProjectChecklist.Create(
            ProjectChecklistId.New(),
            new ProjectChecklistSettings(name, departmentId, branchId, isProject),
            steps);
        await _repository.AddAsync(checklist);
        return checklist;
    }

    private static CreateProjectChecklist NewCommand(
        string name = "Umzug Inland",
        Guid? departmentId = null,
        Guid? branchId = null,
        bool isProject = false,
        params ProjectChecklistStepInput[] steps) =>
        new(name, departmentId, branchId, isProject, false, false, steps);

    private static UpdateProjectChecklist ChangeCommand(
        ProjectChecklist checklist,
        string name,
        uint? version = null,
        Guid? departmentId = null,
        Guid? branchId = null,
        bool isProject = false,
        params ProjectChecklistStepInput[] steps) =>
        new(checklist.Id.Value, version ?? checklist.Version, name, departmentId, branchId, isProject, false, false, steps);

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateProjectChecklistHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(NewCommand(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Checkliste_mit_Punkten_an_und_gibt_die_Id_zurueck()
    {
        var handler = new CreateProjectChecklistHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new CreateProjectChecklist(
                " Umzug Inland ",
                Sample.Department,
                Sample.Branch,
                true,
                true,
                true,
                [
                    new ProjectChecklistStepInput(null, 2, "Auftrag bestätigen", 30, 15, 10, 12, true, true, true),
                    Sample.StepInput(null, 1, "Offerte erstellen"),
                ]),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Umzug Inland");
        created.DepartmentId.Should().Be(Sample.Department);
        created.BranchId.Should().Be(Sample.Branch);
        created.IsProject.Should().BeTrue();
        created.IsSerialInvoice.Should().BeTrue();
        created.IsPreliminaryPayment.Should().BeTrue();
        created.LegacyId.Should().BeNull();
        created.ActiveSteps.Select(step => step.Name).Should().Equal("Offerte erstellen", "Auftrag bestätigen");
        var second = created.ActiveSteps[1];
        second.OrderStatus.Should().Be(30);
        second.ContextType.Should().Be(15);
        second.ReferenceContextType.Should().Be(10);
        second.TextDocumentLegacyId.Should().Be(12);
        second.IsUserInput.Should().BeTrue();
        second.IsRequired.Should().BeTrue();
        second.IsMultipleUse.Should().BeTrue();
    }

    [Fact]
    public async Task Create_lehnt_gleiche_Bezeichnung_in_gleichem_Bereich_gleicher_Sparte_und_Art_ab()
    {
        await SeedAsync("Umzug Inland", Sample.Department, Sample.Branch);
        var handler = new CreateProjectChecklistHandler(_repository, FakeCurrentUser.Editor());

        var same = await handler.Handle(NewCommand("  UMZUG inland ", Sample.Department, Sample.Branch), default);
        var otherDepartment = await handler.Handle(NewCommand("Umzug Inland", Sample.OtherDepartment, Sample.Branch), default);
        var otherBranch = await handler.Handle(NewCommand("Umzug Inland", Sample.Department, Sample.OtherBranch), default);
        var otherKind = await handler.Handle(NewCommand("Umzug Inland", Sample.Department, Sample.Branch, isProject: true), default);

        same.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        otherDepartment.IsSuccess.Should().BeTrue("dieselbe Bezeichnung ist in einem anderen Bereich zulässig");
        otherBranch.IsSuccess.Should().BeTrue("dieselbe Bezeichnung ist in einer anderen Sparte zulässig");
        otherKind.IsSuccess.Should().BeTrue("Dossier-Checklisten und übrige stehen in getrennten Auswahllisten");
        _repository.All.Should().HaveCount(4);
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateProjectChecklistHandler(_repository, FakeCurrentUser.Editor());

        var tooLong = await handler.Handle(NewCommand(new string('n', ProjectChecklist.NameMaxLength + 1)), default);
        var negativeSort = await handler.Handle(NewCommand(steps: Sample.StepInput(null, -1, "Punkt")), default);

        var error = tooLong.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("project.checklist.name_too_long");
        negativeSort.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("project.checklist.step_sort_order_negative");
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var checklist = await SeedAsync("Umzug Inland");
        var handler = new UpdateProjectChecklistHandler(_repository, FakeCurrentUser.Reader(), _clock);

        var result = await handler.Handle(ChangeCommand(checklist, "Anders"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        checklist.Name.Should().Be("Umzug Inland");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_Angaben_und_Punkte()
    {
        var checklist = await SeedAsync("Umzug Inland", Sample.Department, Sample.Branch, false, Sample.Step(1, "Erster"), Sample.Step(2, "Zweiter"));
        var first = checklist.ActiveSteps[0];
        var second = checklist.ActiveSteps[1];
        var handler = new UpdateProjectChecklistHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            ChangeCommand(
                checklist,
                "Umzug Ausland",
                departmentId: Sample.OtherDepartment,
                isProject: true,
                steps:
                [
                    Sample.StepInput(first.Id.Value, 2, "Erster, geändert"),
                    Sample.StepInput(null, 1, "Neu"),
                ]),
            default);

        result.IsSuccess.Should().BeTrue();
        checklist.Name.Should().Be("Umzug Ausland");
        checklist.DepartmentId.Should().Be(Sample.OtherDepartment);
        checklist.BranchId.Should().BeNull();
        checklist.IsProject.Should().BeTrue();
        checklist.ActiveSteps.Select(step => step.Name).Should().Equal("Neu", "Erster, geändert");
        checklist.ActiveSteps[1].Id.Should().Be(first.Id);
        second.IsDeleted.Should().BeTrue("ein nicht genannter Punkt wird gelöscht, bleibt aber als Zeile erhalten");
        second.DeletedAt.Should().Be(FakeClock.Now);
        second.DeletedBy.Should().Be("anna");
        checklist.Steps.Should().HaveCount(3);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Create_und_Update_fuehren_das_Dokument_eines_Punktes()
    {
        var document = Guid.NewGuid();
        var other = Guid.NewGuid();
        var create = new CreateProjectChecklistHandler(_repository, FakeCurrentUser.Editor());
        var update = new UpdateProjectChecklistHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var created = await create.Handle(
            NewCommand(steps:
            [
                new ProjectChecklistStepInput(null, 1, "Offerte drucken", TextDocumentLegacyId: 12, TextDocumentId: document),
                Sample.StepInput(null, 2, "Ohne Dokument"),
            ]),
            default);
        var checklist = _repository.All.Should().ContainSingle().Subject;
        var first = checklist.ActiveSteps[0];
        var second = checklist.ActiveSteps[1];
        var documentAfterCreate = first.TextDocumentId;
        var legacyAfterCreate = first.TextDocumentLegacyId;

        // Die Maske sendet nach einer Änderung des Dokuments die alte Nummer nicht mehr mit.
        var changed = await update.Handle(
            ChangeCommand(
                checklist,
                "Umzug Inland",
                steps:
                [
                    new ProjectChecklistStepInput(first.Id.Value, 1, "Offerte drucken", TextDocumentId: other),
                    new ProjectChecklistStepInput(second.Id.Value, 2, "Ohne Dokument", TextDocumentId: document),
                ]),
            default);

        created.IsSuccess.Should().BeTrue();
        documentAfterCreate.Should().Be(document);
        legacyAfterCreate.Should().Be(12);
        changed.IsSuccess.Should().BeTrue();
        first.TextDocumentId.Should().Be(other);
        first.TextDocumentLegacyId.Should().BeNull();
        second.TextDocumentId.Should().Be(document);
    }

    [Fact]
    public async Task Get_und_Template_liefern_das_Dokument_eines_Punktes()
    {
        var document = Guid.NewGuid();
        var checklist = await SeedAsync(
            "Umzug Inland",
            steps: new ProjectChecklistStepData(null, 1, "Offerte drucken", TextDocumentLegacyId: 12, TextDocumentId: document));

        var forMask = await new GetProjectChecklistHandler(_repository, FakeCurrentUser.Reader())
            .Handle(new GetProjectChecklist(checklist.Id.Value), default);
        var forDossier = await new GetProjectChecklistTemplateHandler(_repository, FakeCurrentUser.WithoutPermissions())
            .Handle(new GetProjectChecklistTemplate(checklist.Id.Value), default);

        var shown = forMask.Value.Steps.Should().ContainSingle().Subject;
        shown.TextDocumentId.Should().Be(document);
        shown.TextDocumentLegacyId.Should().Be(12);
        var used = forDossier.Value.Steps.Should().ContainSingle().Subject;
        used.TextDocumentId.Should().Be(document);
        used.TextDocumentLegacyId.Should().Be(12);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var checklist = await SeedAsync("Umzug Inland");
        var handler = new UpdateProjectChecklistHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(ChangeCommand(checklist, "Anders", checklist.Version + 5), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        checklist.Name.Should().Be("Umzug Inland");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_einer_unbekannten_Checkliste_meldet_nicht_gefunden()
    {
        var checklist = await SeedAsync("Umzug Inland");
        var handler = new UpdateProjectChecklistHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(ChangeCommand(checklist, "Anders") with { Id = Guid.NewGuid() }, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_lehnt_Bezeichnung_einer_anderen_Checkliste_ab_die_eigene_bleibt_zulaessig()
    {
        await SeedAsync("Umzug Inland", Sample.Department);
        var checklist = await SeedAsync("Umzug Ausland", Sample.Department);
        var handler = new UpdateProjectChecklistHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var taken = await handler.Handle(ChangeCommand(checklist, "umzug inland", departmentId: Sample.Department), default);
        var own = await handler.Handle(ChangeCommand(checklist, "UMZUG AUSLAND", departmentId: Sample.Department), default);

        taken.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        own.IsSuccess.Should().BeTrue();
        checklist.Name.Should().Be("UMZUG AUSLAND");
    }

    [Fact]
    public async Task Update_mit_fremdem_Punkt_gibt_Regelverletzung_zurueck_und_aendert_nichts()
    {
        var checklist = await SeedAsync("Umzug Inland", steps: Sample.Step(1, "Erster"));
        var handler = new UpdateProjectChecklistHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            ChangeCommand(checklist, "Anders", steps: Sample.StepInput(Guid.NewGuid(), 1, "Fremd")),
            default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("project.checklist.step_unknown");
        checklist.Name.Should().Be("Umzug Inland");
        checklist.ActiveSteps.Should().ContainSingle();
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var checklist = await SeedAsync("Umzug Inland");
        var handler = new DeleteProjectChecklistHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new DeleteProjectChecklist(checklist.Id.Value, checklist.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_loescht_die_Checkliste()
    {
        var checklist = await SeedAsync("Umzug Inland", steps: Sample.Step(1, "Erster"));
        var handler = new DeleteProjectChecklistHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteProjectChecklist(checklist.Id.Value, checklist.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(checklist);
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_oder_unbekannter_Id_wird_abgelehnt()
    {
        var checklist = await SeedAsync("Umzug Inland");
        var handler = new DeleteProjectChecklistHandler(_repository, FakeCurrentUser.Editor());

        var outdated = await handler.Handle(new DeleteProjectChecklist(checklist.Id.Value, checklist.Version + 1), default);
        var unknown = await handler.Handle(new DeleteProjectChecklist(Guid.NewGuid(), 0), default);

        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.Removed.Should().BeEmpty();
    }

    // ---- Abfragen der Maske ------------------------------------------------

    [Fact]
    public async Task List_verlangt_das_Leserecht_und_ordnet_Dossier_Checklisten_zuerst_dann_nach_Bezeichnung()
    {
        await SeedAsync("Zügeln");
        await SeedAsync("Auftrag Lager");
        await SeedAsync("Dossier Umzug", isProject: true);

        var allowed = await new ListProjectChecklistsHandler(_repository, FakeCurrentUser.Reader()).Handle(new ListProjectChecklists(), default);
        var denied = await new ListProjectChecklistsHandler(_repository, FakeCurrentUser.WithoutPermissions()).Handle(new ListProjectChecklists(), default);

        allowed.Value.Select(checklist => checklist.Name).Should().Equal("Dossier Umzug", "Auftrag Lager", "Zügeln");
        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_liefert_die_Checkliste_mit_ihren_nicht_geloeschten_Punkten()
    {
        var checklist = await SeedAsync("Umzug Inland", Sample.Department, Sample.Branch, true, Sample.Step(2, "Zweiter"), Sample.Step(1, "Erster"), Sample.Step(3, "Dritter"));
        checklist.RemoveStep(checklist.ActiveSteps[2].Id, FakeClock.Now, "anna");
        var handler = new GetProjectChecklistHandler(_repository, FakeCurrentUser.Reader());

        var found = await handler.Handle(new GetProjectChecklist(checklist.Id.Value), default);
        var unknown = await handler.Handle(new GetProjectChecklist(Guid.NewGuid()), default);
        var denied = await new GetProjectChecklistHandler(_repository, FakeCurrentUser.WithoutPermissions())
            .Handle(new GetProjectChecklist(checklist.Id.Value), default);

        found.Value.Name.Should().Be("Umzug Inland");
        found.Value.DepartmentId.Should().Be(Sample.Department);
        found.Value.BranchId.Should().Be(Sample.Branch);
        found.Value.IsProject.Should().BeTrue();
        found.Value.Steps.Select(step => step.Name).Should().Equal("Erster", "Zweiter");
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Abfragen für andere Masken -----------------------------------------

    [Fact]
    public async Task Options_verlangt_nur_eine_Anmeldung()
    {
        await SeedAsync("Umzug Inland");

        var signedIn = await new ListProjectChecklistOptionsHandler(_repository, FakeCurrentUser.WithoutPermissions())
            .Handle(new ListProjectChecklistOptions(), default);
        var anonymous = await new ListProjectChecklistOptionsHandler(_repository, FakeCurrentUser.Anonymous())
            .Handle(new ListProjectChecklistOptions(), default);

        signedIn.IsSuccess.Should().BeTrue();
        signedIn.Value.Should().ContainSingle();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_filtert_nach_Bereich_Sparte_und_Art()
    {
        await SeedAsync("Ohne Bereich");
        await SeedAsync("Eigener Bereich", Sample.Department);
        await SeedAsync("Eigene Sparte", Sample.Department, Sample.Branch);
        await SeedAsync("Andere Sparte", Sample.Department, Sample.OtherBranch);
        await SeedAsync("Anderer Bereich", Sample.OtherDepartment);
        await SeedAsync("Dossier", Sample.Department, isProject: true);
        var handler = new ListProjectChecklistOptionsHandler(_repository, FakeCurrentUser.WithoutPermissions());

        var all = await handler.Handle(new ListProjectChecklistOptions(), default);
        var department = await handler.Handle(new ListProjectChecklistOptions(Sample.Department), default);
        var branch = await handler.Handle(new ListProjectChecklistOptions(Sample.Department, Sample.Branch), default);
        var dossier = await handler.Handle(new ListProjectChecklistOptions(Sample.Department, IsProject: true), default);
        var others = await handler.Handle(new ListProjectChecklistOptions(Sample.Department, Sample.Branch, false), default);

        all.Value.Should().HaveCount(6);
        department.Value.Select(option => option.Name).Should().BeEquivalentTo(
            "Ohne Bereich", "Eigener Bereich", "Eigene Sparte", "Andere Sparte", "Dossier");
        branch.Value.Select(option => option.Name).Should().BeEquivalentTo(
            "Ohne Bereich", "Eigener Bereich", "Eigene Sparte", "Dossier");
        dossier.Value.Select(option => option.Name).Should().Equal("Dossier");
        others.Value.Select(option => option.Name).Should().Equal("Eigene Sparte", "Eigener Bereich", "Ohne Bereich");
    }

    [Fact]
    public async Task Options_liefert_geloeschte_Checklisten_und_Punkte_nur_auf_Verlangen()
    {
        var active = await SeedAsync("Aktiv", steps: [Sample.Step(1, "Bleibt"), Sample.Step(2, "Entfernt")]);
        active.RemoveStep(active.ActiveSteps[1].Id, FakeClock.Now, "anna");
        var deleted = await SeedAsync("Gelöscht");
        _repository.Remove(deleted);
        var handler = new ListProjectChecklistOptionsHandler(_repository, FakeCurrentUser.WithoutPermissions());

        var current = await handler.Handle(new ListProjectChecklistOptions(), default);
        var withDeleted = await handler.Handle(new ListProjectChecklistOptions(IncludeDeleted: true), default);

        var only = current.Value.Should().ContainSingle().Subject;
        only.IsDeleted.Should().BeFalse();
        only.Steps.Select(step => step.Name).Should().Equal("Bleibt");

        withDeleted.Value.Select(option => (option.Name, option.IsDeleted)).Should().Equal(("Aktiv", false), ("Gelöscht", true));
        withDeleted.Value[0].Steps.Select(step => (step.Name, step.IsDeleted)).Should().Equal(("Bleibt", false), ("Entfernt", true));
    }

    [Fact]
    public async Task Template_liefert_auch_eine_geloeschte_Checkliste_mit_allen_Punkten()
    {
        var checklist = await SeedAsync(
            "Umzug Inland",
            Sample.Department,
            Sample.Branch,
            false,
            new ProjectChecklistStepData(null, 1, "Offerte", 0, 10, 10, 5, true, true, false, 900),
            Sample.Step(2, "Entfernt"));
        var removedStep = checklist.ActiveSteps[1];
        checklist.RemoveStep(removedStep.Id, FakeClock.Now, "anna");
        _repository.Remove(checklist);
        var handler = new GetProjectChecklistTemplateHandler(_repository, FakeCurrentUser.WithoutPermissions());

        var found = await handler.Handle(new GetProjectChecklistTemplate(checklist.Id.Value), default);
        var unknown = await handler.Handle(new GetProjectChecklistTemplate(Guid.NewGuid()), default);
        var anonymous = await new GetProjectChecklistTemplateHandler(_repository, FakeCurrentUser.Anonymous())
            .Handle(new GetProjectChecklistTemplate(checklist.Id.Value), default);

        found.Value.IsDeleted.Should().BeTrue();
        found.Value.Steps.Should().HaveCount(2);
        var first = found.Value.Steps[0];
        first.Name.Should().Be("Offerte");
        first.ContextType.Should().Be(10);
        first.ReferenceContextType.Should().Be(10);
        first.TextDocumentLegacyId.Should().Be(5);
        first.IsUserInput.Should().BeTrue();
        first.IsRequired.Should().BeTrue();
        first.LegacyId.Should().Be(900);
        first.IsDeleted.Should().BeFalse();
        found.Value.Steps[1].Id.Should().Be(removedStep.Id.Value);
        found.Value.Steps[1].IsDeleted.Should().BeTrue();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Prüfung vor dem Handler -------------------------------------------

    [Fact]
    public void Validatoren_verlangen_Bezeichnung_und_gueltigen_Bereich()
    {
        var validator = new CreateProjectChecklistValidator();

        validator.Validate(NewCommand()).IsValid.Should().BeTrue();
        validator.Validate(NewCommand(departmentId: Sample.Department, branchId: Sample.Branch)).IsValid.Should().BeTrue();
        validator.Validate(NewCommand(name: " ")).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Die Bezeichnung ist erforderlich.");
        validator.Validate(NewCommand(name: new string('n', ProjectChecklist.NameMaxLength + 1))).IsValid.Should().BeFalse();
        validator.Validate(NewCommand(departmentId: Guid.Empty)).Errors.Should().ContainSingle()
            .Which.PropertyName.Should().Be(nameof(CreateProjectChecklist.DepartmentId));
        validator.Validate(NewCommand(departmentId: Sample.Department, branchId: Guid.Empty)).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Die Sparte ist ungültig.");
        validator.Validate(NewCommand(branchId: Sample.Branch)).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Eine Sparte setzt einen Bereich voraus.");
    }

    [Fact]
    public void Validatoren_pruefen_die_Punkte()
    {
        var validator = new UpdateProjectChecklistValidator();
        var checklist = ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings("x"));

        var valid = validator.Validate(ChangeCommand(checklist, "x", steps: new ProjectChecklistStepInput(null, 0, "Punkt", 30, 15, 10, 7, true, true, true)));
        var withoutName = validator.Validate(ChangeCommand(checklist, "x", steps: Sample.StepInput(null, 1, " ")));
        var tooLong = validator.Validate(ChangeCommand(checklist, "x", steps: Sample.StepInput(null, 1, new string('n', ProjectChecklistStep.NameMaxLength + 1))));
        var negativeSort = validator.Validate(ChangeCommand(checklist, "x", steps: Sample.StepInput(null, -1, "Punkt")));
        var negativeStatus = validator.Validate(ChangeCommand(checklist, "x", steps: new ProjectChecklistStepInput(null, 1, "Punkt", OrderStatus: -1)));
        var negativeContext = validator.Validate(ChangeCommand(checklist, "x", steps: new ProjectChecklistStepInput(null, 1, "Punkt", ContextType: -1)));
        var negativeReference = validator.Validate(ChangeCommand(checklist, "x", steps: new ProjectChecklistStepInput(null, 1, "Punkt", ReferenceContextType: -1)));
        var invalidDocument = validator.Validate(ChangeCommand(checklist, "x", steps: new ProjectChecklistStepInput(null, 1, "Punkt", TextDocumentLegacyId: 0)));
        var emptyDocument = validator.Validate(ChangeCommand(checklist, "x", steps: new ProjectChecklistStepInput(null, 1, "Punkt", TextDocumentId: Guid.Empty)));
        var withDocument = validator.Validate(ChangeCommand(checklist, "x", steps: new ProjectChecklistStepInput(null, 1, "Punkt", TextDocumentId: Guid.NewGuid())));
        var withoutId = validator.Validate(ChangeCommand(checklist, "x") with { Id = Guid.Empty });

        valid.IsValid.Should().BeTrue();
        withDocument.IsValid.Should().BeTrue();
        emptyDocument.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Das Dokument eines Punktes ist ungültig.");
        withoutName.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Jeder Punkt braucht eine Bezeichnung.");
        tooLong.IsValid.Should().BeFalse();
        negativeSort.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Die Sortierung eines Punktes darf nicht negativ sein.");
        negativeStatus.IsValid.Should().BeFalse();
        negativeContext.IsValid.Should().BeFalse();
        negativeReference.IsValid.Should().BeFalse();
        invalidDocument.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Das Dokument eines Punktes ist ungültig.");
        withoutId.IsValid.Should().BeFalse();
    }
}
