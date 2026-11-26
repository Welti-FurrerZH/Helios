using FluentAssertions;
using Helios.Modules.Employee.Application.Functions;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.Functions;

public sealed class ResourceFunctionHandlerTests
{
    private const int Function = ResourceFunctionKinds.Function;
    private const int Skill = ResourceFunctionKinds.Skill;
    private const int VehicleType = ResourceFunctionKinds.VehicleType;

    private readonly InMemoryResourceFunctionRepository _repository = new();

    private async Task<ResourceFunction> SeedAsync(
        string name, int kind = Function, int sortOrder = 0, bool isActive = true, ResourceFunctionId? substitute = null)
    {
        var function = ResourceFunction.Create(ResourceFunctionId.New(), name, null, kind, null, sortOrder, isActive, substitute);
        await _repository.AddAsync(function);
        return function;
    }

    private static CreateResourceFunction NewCommand(
        string name = "Chauffeur", int kind = Function, Guid? substitute = null) =>
        new(name, "Beschreibung", kind, ResourceFunctionSpecifications.Driver, 10, true, substitute);

    private static UpdateResourceFunction ChangeCommand(
        ResourceFunction function, string? name = null, int? kind = null, Guid? substitute = null, uint? version = null) =>
        new(
            function.Id.Value,
            version ?? function.Version,
            name ?? function.Name,
            function.Description,
            kind ?? function.Kind,
            function.Specification,
            function.SortOrder,
            function.IsActive,
            substitute);

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(NewCommand(), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Funktion_an_und_gibt_ihre_Id_zurueck()
    {
        var handler = new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new CreateResourceFunction(" Chauffeur ", " C/E ", Function, ResourceFunctionSpecifications.Driver, 10, true, null), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Chauffeur");
        created.Description.Should().Be("C/E");
        created.Kind.Should().Be(Function);
        created.Specification.Should().Be(ResourceFunctionSpecifications.Driver);
        created.SortOrder.Should().Be(10);
        created.IsActive.Should().BeTrue();
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_lehnt_gleichen_Namen_in_derselben_Art_ab()
    {
        await SeedAsync("Chauffeur");
        var handler = new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(NewCommand(" CHAUFFEUR "), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_gleichen_Namen_in_einer_anderen_Art()
    {
        await SeedAsync("Stapler", Function);
        var handler = new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(NewCommand("Stapler", VehicleType), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_uebernimmt_eine_Funktion_als_Ersatzfunktion()
    {
        var driver = await SeedAsync("Chauffeur");
        var handler = new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(NewCommand("Kranführer", Skill, driver.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single(function => function.Kind == Skill).SubstituteFunctionId.Should().Be(driver.Id);
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_Ersatzfunktion_ab()
    {
        var handler = new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(NewCommand("Kranführer", Skill, Guid.NewGuid()), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.function.substitute_not_found");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_lehnt_Ersatzfunktion_ab_die_keine_Funktion_ist()
    {
        var truck = await SeedAsync("Lastwagen", VehicleType);
        var handler = new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(NewCommand("Kranführer", Skill, truck.Id.Value), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.function.substitute_not_a_function");
        _repository.All.Should().ContainSingle();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_die_Funktion()
    {
        var function = await SeedAsync("Chauffeur");

        // «Aktiv» ändert nur ein Administrator.
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Administrator());

        var result = await handler.Handle(
            new UpdateResourceFunction(function.Id.Value, function.Version, "Fahrer", "neu", Function, null, 7, false, null), default);

        result.IsSuccess.Should().BeTrue();
        function.Name.Should().Be("Fahrer");
        function.Description.Should().Be("neu");
        function.SortOrder.Should().Be(7);
        function.IsActive.Should().BeFalse();
        _repository.Updates.Should().Be(1);
    }

    // ---- «Aktiv» schaltet nur der Administrator (C-020) -------------------

    [Fact]
    public async Task Create_ohne_Administrator_legt_immer_aktiv_an()
    {
        var handler = new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new CreateResourceFunction("Chauffeur", null, Function, null, 0, false, null), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().IsActive.Should().BeTrue("für Nicht-Administratoren gilt der Vorgabewert");
    }

    [Fact]
    public async Task Create_als_Administrator_kann_nicht_aktiv_anlegen()
    {
        var handler = new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Administrator());

        var result = await handler.Handle(new CreateResourceFunction("Chauffeur", null, Function, null, 0, false, null), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_ohne_Administrator_darf_Aktiv_nicht_aendern()
    {
        var function = await SeedAsync("Chauffeur");
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new UpdateResourceFunction(function.Id.Value, function.Version, "Fahrer", null, Function, null, 0, false, null), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Contain("Administrator");
        function.IsActive.Should().BeTrue();
        function.Name.Should().Be("Chauffeur", "die Anfrage wird als Ganzes abgelehnt");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_ohne_Administrator_aendert_die_uebrigen_Angaben_wenn_Aktiv_gleich_bleibt()
    {
        var function = await SeedAsync("Chauffeur", isActive: false);
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(ChangeCommand(function, "Fahrer"), default);

        result.IsSuccess.Should().BeTrue();
        function.Name.Should().Be("Fahrer");
        function.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_als_Administrator_schaltet_wieder_aktiv()
    {
        var function = await SeedAsync("Chauffeur", isActive: false);
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Administrator());

        var result = await handler.Handle(
            new UpdateResourceFunction(function.Id.Value, function.Version, "Chauffeur", null, Function, null, 0, true, null), default);

        result.IsSuccess.Should().BeTrue();
        function.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var function = await SeedAsync("Chauffeur");
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(ChangeCommand(function, "Fahrer"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        function.Name.Should().Be("Chauffeur");
    }

    [Fact]
    public async Task Update_prueft_Version_und_Existenz()
    {
        var function = await SeedAsync("Chauffeur");
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var stale = await handler.Handle(ChangeCommand(function, "Fahrer", version: function.Version + 1), default);
        var missing = await handler.Handle(
            new UpdateResourceFunction(Guid.NewGuid(), 0, "Fahrer", null, Function, null, 0, true, null), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        function.Name.Should().Be("Chauffeur");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_erlaubt_den_eigenen_Namen_und_lehnt_den_einer_anderen_Funktion_ab()
    {
        var driver = await SeedAsync("Chauffeur");
        await SeedAsync("Packer");
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var same = await handler.Handle(ChangeCommand(driver, "chauffeur"), default);
        var foreign = await handler.Handle(ChangeCommand(driver, "PACKER"), default);

        same.IsSuccess.Should().BeTrue();
        driver.Name.Should().Be("chauffeur");
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
    }

    [Fact]
    public async Task Update_lehnt_sich_selbst_als_Ersatzfunktion_ab()
    {
        var driver = await SeedAsync("Chauffeur");
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(ChangeCommand(driver, substitute: driver.Id.Value), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.function.substitute_is_self");
        driver.SubstituteFunctionId.Should().BeNull();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_laesst_die_Art_einer_verwendeten_Ersatzfunktion_nicht_aendern()
    {
        var driver = await SeedAsync("Chauffeur");
        await SeedAsync("Kranführer", Skill, substitute: driver.Id);
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(ChangeCommand(driver, kind: Skill), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.function.used_as_substitute");
        driver.Kind.Should().Be(Function);
    }

    [Fact]
    public async Task Update_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var function = await SeedAsync("Chauffeur");
        var handler = new UpdateResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            ChangeCommand(function, new string('x', ResourceFunction.NameMaxLength + 1)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.function.name_too_long");
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_die_Funktion()
    {
        var function = await SeedAsync("Chauffeur");
        var handler = new DeleteResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteResourceFunction(function.Id.Value, function.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(function);
    }

    [Fact]
    public async Task Delete_braucht_das_Loeschrecht()
    {
        var function = await SeedAsync("Chauffeur");
        var onlyEdit = new FakeCurrentUser(ResourceFunctionPermissions.View, ResourceFunctionPermissions.Edit);
        var handler = new DeleteResourceFunctionHandler(_repository, onlyEdit);

        var result = await handler.Handle(new DeleteResourceFunction(function.Id.Value, function.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_prueft_Version_und_Existenz()
    {
        var function = await SeedAsync("Chauffeur");
        var handler = new DeleteResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var stale = await handler.Handle(new DeleteResourceFunction(function.Id.Value, function.Version + 1), default);
        var missing = await handler.Handle(new DeleteResourceFunction(Guid.NewGuid(), 0), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_lehnt_eine_verwendete_Ersatzfunktion_ab()
    {
        var driver = await SeedAsync("Chauffeur");
        var skill = await SeedAsync("Kranführer", Skill, substitute: driver.Id);
        var handler = new DeleteResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var blocked = await handler.Handle(new DeleteResourceFunction(driver.Id.Value, driver.Version), default);

        var error = blocked.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.function.used_as_substitute");
        _repository.All.Should().HaveCount(2);

        // Ist die Fähigkeit gelöscht, ist auch die Funktion frei.
        (await handler.Handle(new DeleteResourceFunction(skill.Id.Value, skill.Version), default)).IsSuccess.Should().BeTrue();
        (await handler.Handle(new DeleteResourceFunction(driver.Id.Value, driver.Version), default)).IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_lehnt_einen_Fahrzeugtyp_ab_den_ein_Fahrzeug_fuehrt()
    {
        var truck = await SeedAsync("Lastwagen", VehicleType);
        _repository.UseCounts[truck.Id] = 1;
        var handler = new DeleteResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteResourceFunction(truck.Id.Value, truck.Version), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        error.Code.Should().Be(ErrorCodes.Resource.Conflict);
        error.Message.Should().Contain("einem Fahrzeug zugeordnet").And.Contain("in der Maske «Fahrzeug»");
        _repository.All.Should().ContainSingle();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_lehnt_einen_Fahrzeugtyp_ab_den_ein_Agenturfahrzeug_fuehrt()
    {
        var truck = await SeedAsync("Lastwagen", VehicleType);
        _repository.AgencyVehicleUseCounts[truck.Id] = 2;
        var handler = new DeleteResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteResourceFunction(truck.Id.Value, truck.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().Contain("2 Agenturfahrzeugen zugeordnet").And.Contain("in der Maske «Agenturfahrzeug»");
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_lehnt_eine_Faehigkeit_ab_die_ein_Agenturmitarbeiter_fuehrt()
    {
        var skill = await SeedAsync("Kranführer", Skill);
        _repository.AgencyEmployeeUseCounts[skill.Id] = 1;
        var handler = new DeleteResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteResourceFunction(skill.Id.Value, skill.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().Contain("einem Agenturmitarbeiter (Fähigkeit) zugeordnet").And.Contain("in der Maske «Agenturmitarbeiter»");
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_lehnt_eine_Funktion_ab_die_Mitarbeiter_als_Qualifikation_fuehren()
    {
        var driver = await SeedAsync("Chauffeur");
        _repository.StaffMemberUseCounts[driver.Id] = 4;
        var handler = new DeleteResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteResourceFunction(driver.Id.Value, driver.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().Contain("4 Mitarbeitern (Qualifikation) zugeordnet").And.Contain("in der Maske «Mitarbeiter»");
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_nennt_alle_Stellen_an_denen_die_Funktion_verwendet_wird()
    {
        var function = await SeedAsync("Stapler", VehicleType);
        _repository.UseCounts[function.Id] = 2;
        _repository.AgencyVehicleUseCounts[function.Id] = 1;
        _repository.AgencyEmployeeUseCounts[function.Id] = 3;
        _repository.StaffMemberUseCounts[function.Id] = 1;
        var handler = new DeleteResourceFunctionHandler(_repository, FakeCurrentUser.Editor());

        var blocked = await handler.Handle(new DeleteResourceFunction(function.Id.Value, function.Version), default);

        blocked.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Which.Message.Should().Be(
            "Die Funktion ist noch 2 Fahrzeugen, einem Agenturfahrzeug, 3 Agenturmitarbeitern (Fähigkeit) und einem Mitarbeiter (Qualifikation) "
            + "zugeordnet und kann nicht gelöscht werden. Bitte zuerst in den Masken «Fahrzeug», «Agenturfahrzeug», «Agenturmitarbeiter» und "
            + "«Mitarbeiter» eine andere Funktion zuweisen oder die Zuordnung entfernen.");

        // Verweist niemand mehr auf die Funktion, ist sie frei.
        _repository.UseCounts.Clear();
        _repository.AgencyVehicleUseCounts.Clear();
        _repository.AgencyEmployeeUseCounts.Clear();
        _repository.StaffMemberUseCounts.Clear();
        (await handler.Handle(new DeleteResourceFunction(function.Id.Value, function.Version), default)).IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Nach_dem_Loeschen_ist_der_Name_wieder_frei()
    {
        var function = await SeedAsync("Chauffeur");
        await new DeleteResourceFunctionHandler(_repository, FakeCurrentUser.Editor())
            .Handle(new DeleteResourceFunction(function.Id.Value, function.Version), default);

        var result = await new CreateResourceFunctionHandler(_repository, FakeCurrentUser.Editor())
            .Handle(NewCommand("Chauffeur"), default);

        result.IsSuccess.Should().BeTrue();
    }

    // ---- Lesen -----------------------------------------------------------

    [Fact]
    public async Task List_sortiert_nach_Art_dann_Sortierung_dann_Name_und_zeigt_auch_inaktive()
    {
        await SeedAsync("Lastwagen", VehicleType, 1);
        await SeedAsync("Packer", Function, 20);
        await SeedAsync("Chauffeur", Function, 10, isActive: false);
        await SeedAsync("Monteur", Function, 20);
        await SeedAsync("Kranführer", Skill, 0);
        var handler = new ListResourceFunctionsHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new ListResourceFunctions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(function => function.Name)
            .Should().Equal("Chauffeur", "Monteur", "Packer", "Kranführer", "Lastwagen");
        result.Value[0].IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Abfragen_der_Maske_brauchen_Leserecht()
    {
        var function = await SeedAsync("Chauffeur");
        var nobody = FakeCurrentUser.SignedInOnly();

        var list = await new ListResourceFunctionsHandler(_repository, nobody).Handle(new ListResourceFunctions(), default);
        var get = await new GetResourceFunctionHandler(_repository, nobody).Handle(new GetResourceFunction(function.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        get.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_liefert_Funktion_oder_nicht_gefunden()
    {
        var driver = await SeedAsync("Chauffeur");
        var skill = ResourceFunction.Create(
            ResourceFunctionId.New(), "Kranführer", "Kran", Skill, ResourceFunctionSpecifications.General, 3, true, driver.Id);
        await _repository.AddAsync(skill);
        var handler = new GetResourceFunctionHandler(_repository, FakeCurrentUser.Reader());

        var found = await handler.Handle(new GetResourceFunction(skill.Id.Value), default);
        var missing = await handler.Handle(new GetResourceFunction(Guid.NewGuid()), default);

        found.Value.Should().Be(new ResourceFunctionDto(
            skill.Id.Value, "Kranführer", "Kran", Skill, ResourceFunctionSpecifications.General, 3, true, driver.Id.Value, skill.Version));
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Auswahlliste für andere Masken ----------------------------------

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung()
    {
        await SeedAsync("Chauffeur");

        var signedIn = await new ListResourceFunctionOptionsHandler(_repository, FakeCurrentUser.SignedInOnly())
            .Handle(new ListResourceFunctionOptions(), default);
        var anonymous = await new ListResourceFunctionOptionsHandler(_repository, FakeCurrentUser.Anonymous())
            .Handle(new ListResourceFunctionOptions(), default);

        signedIn.IsSuccess.Should().BeTrue();
        signedIn.Value.Should().ContainSingle();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_liefern_ohne_Angabe_nur_aktive_Funktionen()
    {
        await SeedAsync("Chauffeur", Function, 10);
        await SeedAsync("Packer", Function, 20, isActive: false);
        var handler = new ListResourceFunctionOptionsHandler(_repository, FakeCurrentUser.SignedInOnly());

        var active = await handler.Handle(new ListResourceFunctionOptions(), default);
        var all = await handler.Handle(new ListResourceFunctionOptions(IncludeInactive: true), default);

        active.Value.Select(option => option.Name).Should().Equal("Chauffeur");
        all.Value.Select(option => option.Name).Should().Equal("Chauffeur", "Packer");
        all.Value[1].IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Options_filtern_nach_Art_und_nach_Mitarbeiter_oder_Fahrzeug()
    {
        var driver = await SeedAsync("Chauffeur", Function, 10);
        await SeedAsync("Kranführer", Skill, 0, substitute: driver.Id);
        await SeedAsync("Zuverlässigkeit", ResourceFunctionKinds.Assessment);
        await SeedAsync("Lastwagen", VehicleType);
        var handler = new ListResourceFunctionOptionsHandler(_repository, FakeCurrentUser.SignedInOnly());

        var functions = await handler.Handle(new ListResourceFunctionOptions(Kind: Function), default);
        var employee = await handler.Handle(new ListResourceFunctionOptions(Target: ResourceFunctionTarget.Employee), default);
        var vehicle = await handler.Handle(new ListResourceFunctionOptions(Target: ResourceFunctionTarget.Vehicle), default);
        var contradiction = await handler.Handle(
            new ListResourceFunctionOptions(Kind: Function, Target: ResourceFunctionTarget.Vehicle), default);

        functions.Value.Select(option => option.Name).Should().Equal("Chauffeur");
        employee.Value.Select(option => option.Name).Should().Equal("Chauffeur", "Kranführer", "Zuverlässigkeit");
        employee.Value.Should().OnlyContain(option => !option.IsForVehicles);
        employee.Value[1].SubstituteFunctionId.Should().Be(driver.Id.Value);
        vehicle.Value.Should().ContainSingle().Which.Should().Match<ResourceFunctionOptionDto>(
            option => option.Name == "Lastwagen" && option.IsForVehicles && option.Kind == VehicleType);
        contradiction.Value.Should().BeEmpty();
    }

    // ---- Eingabeprüfung --------------------------------------------------

    [Fact]
    public void Validator_verlangt_Name_und_Art_und_begrenzt_die_Werte()
    {
        var create = new CreateResourceFunctionValidator();
        create.Validate(new CreateResourceFunction("Chauffeur", null, Function, null, 0, true, null)).IsValid.Should().BeTrue();
        create.Validate(NewCommand()).IsValid.Should().BeTrue();
        create.Validate(NewCommand(name: "")).IsValid.Should().BeFalse();
        create.Validate(NewCommand(name: "   ")).IsValid.Should().BeFalse();
        create.Validate(NewCommand(name: new string('x', ResourceFunction.NameMaxLength + 1))).IsValid.Should().BeFalse();
        create.Validate(NewCommand(kind: 0)).IsValid.Should().BeFalse();
        create.Validate(NewCommand() with { Description = new string('x', ResourceFunction.DescriptionMaxLength + 1) })
            .IsValid.Should().BeFalse();
        create.Validate(NewCommand() with { Specification = 0 }).IsValid.Should().BeFalse();
        create.Validate(NewCommand() with { SortOrder = -1 }).IsValid.Should().BeFalse();
        create.Validate(NewCommand() with { SortOrder = 100000 }).IsValid.Should().BeFalse();

        var update = new UpdateResourceFunctionValidator();
        var valid = new UpdateResourceFunction(Guid.NewGuid(), 1, "Chauffeur", null, Function, null, 0, true, null);
        update.Validate(valid).IsValid.Should().BeTrue();
        update.Validate(valid with { Id = Guid.Empty }).IsValid.Should().BeFalse();
        update.Validate(valid with { Name = "" }).IsValid.Should().BeFalse();
        update.Validate(valid with { Kind = 0 }).IsValid.Should().BeFalse();
        update.Validate(valid with { Specification = -1 }).IsValid.Should().BeFalse();
        update.Validate(valid with { SortOrder = -1 }).IsValid.Should().BeFalse();

        var delete = new DeleteResourceFunctionValidator();
        delete.Validate(new DeleteResourceFunction(Guid.NewGuid(), 1)).IsValid.Should().BeTrue();
        delete.Validate(new DeleteResourceFunction(Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_meldet_fehlende_Angaben_beim_Feld()
    {
        var failures = new CreateResourceFunctionValidator()
            .Validate(new CreateResourceFunction("", null, 0, null, 0, true, null)).Errors;

        failures.Should().HaveCount(2);
        failures.Should().Contain(failure => failure.PropertyName == "Name" && failure.ErrorMessage == "Der Name der Funktion ist erforderlich.");
        failures.Should().Contain(failure => failure.PropertyName == "Kind" && failure.ErrorMessage == "Die Auswahl (Art der Funktion) ist erforderlich.");
    }
}
