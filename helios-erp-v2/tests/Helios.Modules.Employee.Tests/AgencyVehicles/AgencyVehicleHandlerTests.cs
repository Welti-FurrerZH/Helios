using FluentAssertions;
using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Tests.Agencies;
using Helios.Modules.Employee.Tests.AgencyEmployees;
using Helios.Modules.Employee.Tests.Functions;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.AgencyVehicles;

public sealed class AgencyVehicleHandlerTests
{
    private readonly InMemoryAgencyVehicleRepository _repository = new();
    private readonly InMemoryAgencyVehiclePeriodRepository _periods = new();
    private readonly InMemoryResourceFunctionRepository _functions = new();
    private readonly InMemoryAgencyRepository _agencies = new();

    // Die Nummernfolge teilen sich Agenturfahrzeuge und Agenturmitarbeiter.
    private readonly InMemoryAgencyEmployeeRepository _employees = new();
    private readonly InMemoryAgencyResourceNumbers _numbers;

    public AgencyVehicleHandlerTests()
    {
        _numbers = new InMemoryAgencyResourceNumbers(() => _repository.Numbers, () => _employees.Numbers);
    }

    private async Task<AgencyVehicle> SeedAsync(
        string name,
        int number = 8_000_001,
        Guid? agencyId = null,
        Guid? functionId = null,
        Guid? departmentId = null,
        bool isActive = true)
    {
        var vehicle = AgencyVehicle.Create(
            AgencyVehicleId.New(),
            number,
            AgencyVehicleSamples.Details(name, agencyId, functionId, departmentId, isActive));
        await _repository.AddAsync(vehicle);
        return vehicle;
    }

    private async Task<ResourceFunction> SeedFunctionAsync(string name, int kind = ResourceFunctionKinds.VehicleType)
    {
        var function = ResourceFunction.Create(ResourceFunctionId.New(), name, null, kind, null, 0, isActive: true);
        await _functions.AddAsync(function);
        return function;
    }

    private async Task<Agency> SeedAgencyAsync(string name, Guid? departmentId = null)
    {
        var agency = Agency.Create(AgencyId.New(), AgencySamples.Details(name, departmentId ?? AgencyVehicleSamples.Zurich));
        await _agencies.AddAsync(agency);
        return agency;
    }

    private async Task SeedPeriodAsync(AgencyVehicle vehicle, int from, int to) =>
        await _periods.AddAsync(AgencyVehiclePeriod.Create(
            AgencyVehiclePeriodId.New(), vehicle.Id, AgencyVehicleSamples.Day(from), AgencyVehicleSamples.Day(to)));

    private CreateAgencyVehicleHandler CreateHandler(AgencyVehicleTestUser? user = null) =>
        new(_repository, _functions, _agencies, _numbers, user ?? AgencyVehicleTestUser.Editor());

    private UpdateAgencyVehicleHandler UpdateHandler(AgencyVehicleTestUser? user = null) =>
        new(_repository, _functions, _agencies, user ?? AgencyVehicleTestUser.Editor());

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var result = await CreateHandler(AgencyVehicleTestUser.Reader())
            .Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input()), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Fahrzeug_an_und_vergibt_die_erste_Nummer()
    {
        var function = await SeedFunctionAsync("Lieferwagen");
        var agency = await SeedAgencyAsync("Miet AG");

        var result = await CreateHandler().Handle(
            new CreateAgencyVehicle(AgencyVehicleSamples.Input(" Lieferwagen  3.5 t ", agency.Id.Value, function.Id.Value, isInternal: true)),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Number.Should().Be(AgencyVehicle.NumberBase + 1);
        created.Name.Should().Be("Lieferwagen 3.5 t");
        created.AgencyId.Should().Be(agency.Id);
        created.FunctionId.Should().Be(function.Id);
        created.LicenseType.Should().Be(AgencyVehicleSamples.LicenseC);
        created.IsActive.Should().BeTrue();
        created.IsInternal.Should().BeTrue();
        created.DepartmentId.Should().Be(AgencyVehicleSamples.Zurich);
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_vergibt_die_Nummer_nach_der_hoechsten_auch_eines_geloeschten_Fahrzeugs()
    {
        await SeedAsync("Alt", number: 8_000_040);
        var deleted = await SeedAsync("Gelöscht", number: 8_000_055);
        _repository.Remove(deleted);

        var result = await CreateHandler().Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input("Neu")), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single(vehicle => vehicle.Name == "Neu").Number.Should().Be(8_000_056);
    }

    [Fact]
    public async Task Create_vergibt_die_Nummer_aus_der_gemeinsamen_Folge_mit_den_Agenturmitarbeitern()
    {
        await SeedAsync("Alt", number: 8_000_040);
        await _employees.AddAsync(AgencyEmployee.Create(AgencyEmployeeId.New(), 8_000_061, AgencyEmployeeSamples.Details()));
        var deletedEmployee = AgencyEmployee.Create(AgencyEmployeeId.New(), 8_000_070, AgencyEmployeeSamples.Details("Weg Willi"));
        await _employees.AddAsync(deletedEmployee);
        _employees.Remove(deletedEmployee);

        await CreateHandler().Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input("Neu 1")), default);
        await CreateHandler().Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input("Neu 2")), default);

        _repository.All.Single(vehicle => vehicle.Name == "Neu 1").Number.Should().Be(8_000_071, "auch die Nummer eines gelöschten Agenturmitarbeiters ist vergeben");
        _repository.All.Single(vehicle => vehicle.Name == "Neu 2").Number.Should().Be(8_000_072);
    }

    [Fact]
    public async Task Create_holt_keine_Nummer_wenn_die_Pruefung_scheitert()
    {
        await CreateHandler().Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input(functionId: Guid.NewGuid())), default);
        await CreateHandler(AgencyVehicleTestUser.Reader()).Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input()), default);

        _numbers.Calls.Should().Be(0);
    }

    // ---- «Aktiv» schaltet nur der Administrator (C-020) -------------------

    [Fact]
    public async Task Create_ohne_Administrator_legt_immer_aktiv_an()
    {
        var result = await CreateHandler().Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input(isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().IsActive.Should().BeTrue("für Nicht-Administratoren gilt der Vorgabewert");
    }

    [Fact]
    public async Task Create_als_Administrator_kann_nicht_aktiv_anlegen()
    {
        var result = await CreateHandler(AgencyVehicleTestUser.Administrator())
            .Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input(isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_ohne_Administrator_darf_Aktiv_nicht_aendern()
    {
        var vehicle = await SeedAsync("Lieferwagen");

        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehicle(vehicle.Id.Value, vehicle.Version, AgencyVehicleSamples.Input("Sattelzug", isActive: false)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Contain("Administrator");
        vehicle.IsActive.Should().BeTrue();
        vehicle.Name.Should().Be("Lieferwagen", "die Anfrage wird als Ganzes abgelehnt");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_ohne_Administrator_aendert_die_uebrigen_Angaben_wenn_Aktiv_gleich_bleibt()
    {
        var vehicle = await SeedAsync("Stillgelegt", isActive: false);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehicle(vehicle.Id.Value, vehicle.Version, AgencyVehicleSamples.Input("Stillgelegt 2", isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        vehicle.Name.Should().Be("Stillgelegt 2");
        vehicle.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_als_Administrator_schaltet_Aktiv()
    {
        var vehicle = await SeedAsync("Lieferwagen");
        var administrator = AgencyVehicleTestUser.Administrator();

        var off = await UpdateHandler(administrator).Handle(
            new UpdateAgencyVehicle(vehicle.Id.Value, vehicle.Version, AgencyVehicleSamples.Input("Lieferwagen", isActive: false)), default);
        var inactive = vehicle.IsActive;
        var on = await UpdateHandler(administrator).Handle(
            new UpdateAgencyVehicle(vehicle.Id.Value, vehicle.Version, AgencyVehicleSamples.Input("Lieferwagen")), default);

        off.IsSuccess.Should().BeTrue();
        inactive.Should().BeFalse();
        on.IsSuccess.Should().BeTrue();
        vehicle.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Create_erlaubt_gleichen_Namen_mehrfach()
    {
        await SeedAsync("Lieferwagen");

        var result = await CreateHandler().Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input("Lieferwagen")), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_Funktion_ab()
    {
        var result = await CreateHandler().Handle(
            new CreateAgencyVehicle(AgencyVehicleSamples.Input(functionId: Guid.NewGuid())), default);

        AgencyVehicleSamples.RuleOf(result.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_vehicle.function_not_found");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_lehnt_Funktion_ab_die_kein_Fahrzeugtyp_ist()
    {
        var function = await SeedFunctionAsync("Chauffeur", ResourceFunctionKinds.Function);

        var result = await CreateHandler().Handle(
            new CreateAgencyVehicle(AgencyVehicleSamples.Input(functionId: function.Id.Value)), default);

        AgencyVehicleSamples.RuleOf(result.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_vehicle.function_not_a_vehicle_type");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_Agentur_ab()
    {
        var result = await CreateHandler().Handle(
            new CreateAgencyVehicle(AgencyVehicleSamples.Input(agencyId: Guid.NewGuid())), default);

        AgencyVehicleSamples.RuleOf(result.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_vehicle.agency_not_found");
    }

    [Fact]
    public async Task Create_lehnt_Agentur_eines_anderen_Bereichs_ab()
    {
        var agency = await SeedAgencyAsync("Miet AG", AgencyVehicleSamples.Basel);

        var result = await CreateHandler().Handle(
            new CreateAgencyVehicle(AgencyVehicleSamples.Input(agencyId: agency.Id.Value, departmentId: AgencyVehicleSamples.Zurich)),
            default);

        AgencyVehicleSamples.RuleOf(result.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_vehicle.agency_other_department");
        _repository.All.Should().BeEmpty();
    }

    // ---- Prüfung der Eingaben -------------------------------------------------

    [Fact]
    public void Validator_verlangt_Namen_und_Bereich()
    {
        var validator = new CreateAgencyVehicleValidator();
        var input = AgencyVehicleSamples.Input(name: "  ") with { DepartmentId = null };

        var result = validator.Validate(new CreateAgencyVehicle(input));

        result.IsValid.Should().BeFalse();
        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Data.Name", "Data.DepartmentId");
    }

    [Fact]
    public void Validator_lehnt_leere_Verweise_und_Fuehrerschein_null_ab()
    {
        var validator = new UpdateAgencyVehicleValidator();
        var input = AgencyVehicleSamples.Input(agencyId: Guid.Empty, functionId: Guid.Empty, licenseType: 0);

        var result = validator.Validate(new UpdateAgencyVehicle(Guid.NewGuid(), 1, input));

        result.Errors.Select(error => error.PropertyName)
            .Should().BeEquivalentTo("Data.AgencyId", "Data.FunctionId", "Data.LicenseType");
    }

    [Fact]
    public void Validator_laesst_gueltige_Eingaben_durch()
    {
        var validator = new CreateAgencyVehicleValidator();

        var result = validator.Validate(new CreateAgencyVehicle(AgencyVehicleSamples.Input(licenseType: null)));

        result.IsValid.Should().BeTrue();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var vehicle = await SeedAsync("Lieferwagen");

        var result = await UpdateHandler(AgencyVehicleTestUser.Reader())
            .Handle(new UpdateAgencyVehicle(vehicle.Id.Value, vehicle.Version, AgencyVehicleSamples.Input("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        vehicle.Name.Should().Be("Lieferwagen");
    }

    [Fact]
    public async Task Update_aendert_die_Angaben_und_behaelt_die_Nummer()
    {
        var vehicle = await SeedAsync("Lieferwagen", number: 8_000_009);

        // «Aktiv» ändert nur ein Administrator.
        var result = await UpdateHandler(AgencyVehicleTestUser.Administrator()).Handle(
            new UpdateAgencyVehicle(
                vehicle.Id.Value,
                vehicle.Version,
                AgencyVehicleSamples.Input("Sattelzug", isActive: false, licenseType: null)),
            default);

        result.IsSuccess.Should().BeTrue();
        vehicle.Name.Should().Be("Sattelzug");
        vehicle.IsActive.Should().BeFalse();
        vehicle.LicenseType.Should().BeNull();
        vehicle.Number.Should().Be(8_000_009);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_meldet_unbekanntes_Fahrzeug()
    {
        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehicle(Guid.NewGuid(), 0, AgencyVehicleSamples.Input()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var vehicle = await SeedAsync("Lieferwagen");

        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehicle(vehicle.Id.Value, vehicle.Version + 1, AgencyVehicleSamples.Input("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        vehicle.Name.Should().Be("Lieferwagen");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_prueft_einen_unveraenderten_Verweis_nicht_erneut()
    {
        // Übernommene Altdaten: Die Funktion ist kein Fahrzeugtyp, die Agentur gehört zu einem anderen Bereich.
        var function = await SeedFunctionAsync("Chauffeur", ResourceFunctionKinds.Function);
        var agency = await SeedAgencyAsync("Miet AG", AgencyVehicleSamples.Basel);
        var vehicle = await SeedAsync("Lieferwagen", agencyId: agency.Id.Value, functionId: function.Id.Value);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehicle(
                vehicle.Id.Value,
                vehicle.Version,
                AgencyVehicleSamples.Input("Lieferwagen neu", agency.Id.Value, function.Id.Value)),
            default);

        result.IsSuccess.Should().BeTrue();
        vehicle.Name.Should().Be("Lieferwagen neu");
    }

    [Fact]
    public async Task Update_prueft_die_Agentur_wenn_der_Bereich_wechselt()
    {
        var agency = await SeedAgencyAsync("Miet AG", AgencyVehicleSamples.Zurich);
        var vehicle = await SeedAsync("Lieferwagen", agencyId: agency.Id.Value);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehicle(
                vehicle.Id.Value,
                vehicle.Version,
                AgencyVehicleSamples.Input("Lieferwagen", agency.Id.Value, departmentId: AgencyVehicleSamples.Basel)),
            default);

        AgencyVehicleSamples.RuleOf(result.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_vehicle.agency_other_department");
        vehicle.DepartmentId.Should().Be(AgencyVehicleSamples.Zurich);
    }

    [Fact]
    public async Task Update_lehnt_neue_Funktion_ab_die_kein_Fahrzeugtyp_ist()
    {
        var function = await SeedFunctionAsync("Packer", ResourceFunctionKinds.Function);
        var vehicle = await SeedAsync("Lieferwagen");

        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehicle(vehicle.Id.Value, vehicle.Version, AgencyVehicleSamples.Input(functionId: function.Id.Value)),
            default);

        AgencyVehicleSamples.RuleOf(result.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_vehicle.function_not_a_vehicle_type");
        vehicle.FunctionId.Should().BeNull();
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var vehicle = await SeedAsync("Lieferwagen");
        var handler = new DeleteAgencyVehicleHandler(_repository, AgencyVehicleTestUser.Reader());

        var result = await handler.Handle(new DeleteAgencyVehicle(vehicle.Id.Value, vehicle.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_entfernt_das_Fahrzeug()
    {
        var vehicle = await SeedAsync("Lieferwagen");
        var handler = new DeleteAgencyVehicleHandler(_repository, AgencyVehicleTestUser.Editor());

        var result = await handler.Handle(new DeleteAgencyVehicle(vehicle.Id.Value, vehicle.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(vehicle);
    }

    [Fact]
    public async Task Delete_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var vehicle = await SeedAsync("Lieferwagen");
        var handler = new DeleteAgencyVehicleHandler(_repository, AgencyVehicleTestUser.Editor());

        var result = await handler.Handle(new DeleteAgencyVehicle(vehicle.Id.Value, vehicle.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_meldet_unbekanntes_Fahrzeug()
    {
        var handler = new DeleteAgencyVehicleHandler(_repository, AgencyVehicleTestUser.Editor());

        var result = await handler.Handle(new DeleteAgencyVehicle(Guid.NewGuid(), 0), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Liste und Einzelabruf --------------------------------------------

    [Fact]
    public async Task List_ohne_Leserecht_wird_abgelehnt()
    {
        var handler = new ListAgencyVehiclesHandler(_repository, AgencyVehicleTestUser.SignedInOnly());

        var result = await handler.Handle(new ListAgencyVehicles(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_liefert_auch_nicht_aktive_sortiert_nach_Name()
    {
        await SeedAsync("Sattelzug", number: 8_000_001);
        await SeedAsync("anhänger", number: 8_000_002, isActive: false);
        await SeedAsync("Lieferwagen", number: 8_000_003, departmentId: AgencyVehicleSamples.Basel);
        var handler = new ListAgencyVehiclesHandler(_repository, AgencyVehicleTestUser.Reader());

        var all = await handler.Handle(new ListAgencyVehicles(), default);
        var basel = await handler.Handle(new ListAgencyVehicles(AgencyVehicleSamples.Basel), default);

        all.Value.Select(vehicle => vehicle.Name).Should().Equal("anhänger", "Lieferwagen", "Sattelzug");
        basel.Value.Select(vehicle => vehicle.Name).Should().Equal("Lieferwagen");
    }

    [Fact]
    public async Task Get_liefert_das_Fahrzeug_mit_Versionsmarke()
    {
        var vehicle = await SeedAsync("Lieferwagen", number: 8_000_004);
        var handler = new GetAgencyVehicleHandler(_repository, AgencyVehicleTestUser.Reader());

        var result = await handler.Handle(new GetAgencyVehicle(vehicle.Id.Value), default);

        result.Value.Id.Should().Be(vehicle.Id.Value);
        result.Value.Number.Should().Be(8_000_004);
        result.Value.AgencyName.Should().Be("Miet AG");
        result.Value.Version.Should().Be(vehicle.Version);
    }

    [Fact]
    public async Task Get_meldet_unbekanntes_Fahrzeug_und_verlangt_Leserecht()
    {
        var reader = new GetAgencyVehicleHandler(_repository, AgencyVehicleTestUser.Reader());
        var stranger = new GetAgencyVehicleHandler(_repository, AgencyVehicleTestUser.SignedInOnly());

        (await reader.Handle(new GetAgencyVehicle(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        (await stranger.Handle(new GetAgencyVehicle(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Auswahlliste für andere Masken ------------------------------------

    private ListAgencyVehicleOptionsHandler OptionsHandler(AgencyVehicleTestUser? user = null) =>
        new(_repository, _periods, _agencies, user ?? AgencyVehicleTestUser.SignedInOnly());

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung()
    {
        await SeedAsync("Lieferwagen");

        var signedIn = await OptionsHandler().Handle(new ListAgencyVehicleOptions(), default);
        var anonymous = await OptionsHandler(AgencyVehicleTestUser.Anonymous()).Handle(new ListAgencyVehicleOptions(), default);

        signedIn.Value.Should().ContainSingle();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_liefern_nur_aktive_ausser_es_ist_anders_verlangt()
    {
        await SeedAsync("Aktiv", number: 8_000_001);
        await SeedAsync("Stillgelegt", number: 8_000_002, isActive: false);

        var active = await OptionsHandler().Handle(new ListAgencyVehicleOptions(), default);
        var all = await OptionsHandler().Handle(new ListAgencyVehicleOptions(IncludeInactive: true), default);

        active.Value.Select(option => option.Name).Should().Equal("Aktiv");
        all.Value.Select(option => option.Name).Should().Equal("Aktiv", "Stillgelegt");
    }

    [Fact]
    public async Task Options_filtern_nach_Bereich_Agentur_und_Fahrzeugtyp()
    {
        var function = await SeedFunctionAsync("Lieferwagen");
        var agency = await SeedAgencyAsync("Miet AG");
        await SeedAsync("A", number: 8_000_001, agencyId: agency.Id.Value);
        await SeedAsync("B", number: 8_000_002, functionId: function.Id.Value);
        await SeedAsync("C", number: 8_000_003, departmentId: AgencyVehicleSamples.Basel);

        var ofAgency = await OptionsHandler().Handle(new ListAgencyVehicleOptions(AgencyId: agency.Id.Value), default);
        var ofFunction = await OptionsHandler().Handle(new ListAgencyVehicleOptions(FunctionId: function.Id.Value), default);
        var ofBasel = await OptionsHandler().Handle(new ListAgencyVehicleOptions(DepartmentId: AgencyVehicleSamples.Basel), default);

        ofAgency.Value.Select(option => option.Name).Should().Equal("A");
        ofFunction.Value.Select(option => option.Name).Should().Equal("B");
        ofBasel.Value.Select(option => option.Name).Should().Equal("C");
    }

    [Fact]
    public async Task Options_fuer_einen_Tag_liefern_nur_Fahrzeuge_mit_einem_Zeitraum_der_den_Tag_deckt()
    {
        var early = await SeedAsync("Früh", number: 8_000_001);
        var late = await SeedAsync("Spät", number: 8_000_002);
        await SeedAsync("Ohne Zeitraum", number: 8_000_003);
        await SeedPeriodAsync(early, 1, 10);
        await SeedPeriodAsync(late, 10, 20);

        var onTenth = await OptionsHandler().Handle(new ListAgencyVehicleOptions(AvailableOn: AgencyVehicleSamples.Day(10)), default);
        var onEleventh = await OptionsHandler().Handle(new ListAgencyVehicleOptions(AvailableOn: AgencyVehicleSamples.Day(11)), default);
        var onThirtieth = await OptionsHandler().Handle(new ListAgencyVehicleOptions(AvailableOn: AgencyVehicleSamples.Day(30)), default);

        onTenth.Value.Select(option => option.Name).Should().Equal("Früh", "Spät");
        onEleventh.Value.Select(option => option.Name).Should().Equal("Spät");
        onThirtieth.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Options_nennen_den_Namen_der_Agentur_sonst_den_freien_Agenturnamen()
    {
        var agency = await SeedAgencyAsync("Temporär AG");
        var withAgency = await SeedAsync("Mit Agentur", number: 8_000_001, agencyId: agency.Id.Value);
        await SeedAsync("Ohne Agentur", number: 8_000_002);

        var result = await OptionsHandler().Handle(new ListAgencyVehicleOptions(), default);

        var first = result.Value.Single(option => option.Id == withAgency.Id.Value);
        first.AgencyName.Should().Be("Temporär AG");
        first.AgencyId.Should().Be(agency.Id.Value);
        first.DisplayName.Should().Be("8000001 Mit Agentur");
        result.Value.Single(option => option.Name == "Ohne Agentur").AgencyName.Should().Be("Miet AG");
    }
}
