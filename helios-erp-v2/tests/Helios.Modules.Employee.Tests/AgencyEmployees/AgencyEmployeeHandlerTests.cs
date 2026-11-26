using FluentAssertions;
using Helios.Modules.Employee.Application.AgencyEmployees;
using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Tests.Agencies;
using Helios.Modules.Employee.Tests.AgencyVehicles;
using Helios.Modules.Employee.Tests.Functions;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.AgencyEmployees;

public sealed class AgencyEmployeeHandlerTests
{
    private readonly InMemoryAgencyEmployeePeriodRepository _periods = new();
    private readonly InMemoryAgencyEmployeeRepository _repository;
    private readonly InMemoryAgencyRepository _agencies = new();
    private readonly InMemoryResourceFunctionRepository _functions = new();

    // Die Nummernfolge teilen sich Agenturmitarbeiter und Agenturfahrzeuge.
    private readonly InMemoryAgencyVehicleRepository _vehicles = new();
    private readonly InMemoryAgencyResourceNumbers _numbers;

    public AgencyEmployeeHandlerTests()
    {
        _repository = new InMemoryAgencyEmployeeRepository(_periods);
        _numbers = new InMemoryAgencyResourceNumbers(() => _repository.Numbers, () => _vehicles.Numbers);
    }

    private async Task<AgencyEmployee> SeedAsync(
        string name = "Muster Max",
        int number = 8000001,
        Guid? agencyId = null,
        Guid? functionId = null,
        Guid? departmentId = null,
        bool isActive = true)
    {
        var employee = AgencyEmployee.Create(
            AgencyEmployeeId.New(),
            number,
            AgencyEmployeeSamples.Details(name, agencyId, functionId, departmentId, isActive));
        await _repository.AddAsync(employee);
        return employee;
    }

    private async Task<Agency> SeedAgencyAsync(string name = "Temporär AG")
    {
        var agency = Agency.Create(AgencyId.New(), AgencySamples.Details(name));
        await _agencies.AddAsync(agency);
        return agency;
    }

    private async Task<ResourceFunction> SeedFunctionAsync(string name = "Packer", int kind = ResourceFunctionKinds.Skill)
    {
        var function = ResourceFunction.Create(ResourceFunctionId.New(), name, string.Empty, kind, null, 1, true);
        await _functions.AddAsync(function);
        return function;
    }

    private async Task SeedPeriodAsync(AgencyEmployee employee, int from, int to) =>
        await _periods.AddAsync(AgencyEmployeePeriod.Create(
            AgencyEmployeePeriodId.New(), employee.Id, AgencyEmployeeSamples.Day(from), AgencyEmployeeSamples.Day(to)));

    private CreateAgencyEmployeeHandler CreateHandler(AgencyEmployeeTestUser? user = null) =>
        new(_repository, _agencies, _functions, _numbers, user ?? AgencyEmployeeTestUser.Editor());

    private UpdateAgencyEmployeeHandler UpdateHandler(AgencyEmployeeTestUser? user = null) =>
        new(_repository, _agencies, _functions, user ?? AgencyEmployeeTestUser.Editor());

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var result = await CreateHandler(AgencyEmployeeTestUser.Reader())
            .Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input()), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
        _numbers.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Create_legt_Mitarbeiter_an_und_gibt_seine_Id_zurueck()
    {
        var agency = await SeedAgencyAsync();
        var function = await SeedFunctionAsync();
        var input = AgencyEmployeeSamples.Input(" Muster Max ", agency.Id.Value, function.Id.Value);

        var result = await CreateHandler().Handle(new CreateAgencyEmployee(input), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Muster Max");
        created.AgencyId.Should().Be(agency.Id);
        created.FunctionId.Should().Be(function.Id);
        created.DepartmentId.Should().Be(AgencyEmployeeSamples.Zurich);
        created.IsActive.Should().BeTrue();
        created.LegacyId.Should().BeNull();
        _periods.All.Should().BeEmpty("Zeiträume werden einzeln erfasst");
    }

    [Fact]
    public async Task Create_vergibt_die_erste_Nummer_ueber_der_Basis()
    {
        await CreateHandler().Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input()), default);

        _repository.All.Single().EmployeeNumber.Should().Be(AgencyEmployee.NumberBase + 1);
    }

    [Fact]
    public async Task Create_vergibt_die_Nummer_nach_der_hoechsten_auch_eines_geloeschten()
    {
        await SeedAsync("Alt Anna", 8000007);
        var deleted = await SeedAsync("Weg Willi", 8000012);
        _repository.Remove(deleted);

        var result = await CreateHandler().Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input("Neu Nina")), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single(employee => employee.Name == "Neu Nina").EmployeeNumber.Should().Be(8000013);
    }

    [Fact]
    public async Task Create_vergibt_die_Nummer_aus_der_gemeinsamen_Folge_mit_den_Agenturfahrzeugen()
    {
        await SeedAsync("Alt Anna", 8000007);
        await _vehicles.AddAsync(AgencyVehicle.Create(AgencyVehicleId.New(), 8000020, AgencyVehicleSamples.Details()));
        var deletedVehicle = AgencyVehicle.Create(AgencyVehicleId.New(), 8000031, AgencyVehicleSamples.Details("Gelöscht"));
        await _vehicles.AddAsync(deletedVehicle);
        _vehicles.Remove(deletedVehicle);

        await CreateHandler().Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input("Neu Nina")), default);

        // Dieselbe Folge bedient danach ein Agenturfahrzeug: Es erhält die nächste Nummer.
        var vehicleHandler = new CreateAgencyVehicleHandler(
            _vehicles, _functions, _agencies, _numbers, AgencyVehicleTestUser.Editor());
        await vehicleHandler.Handle(new CreateAgencyVehicle(AgencyVehicleSamples.Input("Neu")), default);
        await CreateHandler().Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input("Neu Otto")), default);

        _repository.All.Single(employee => employee.Name == "Neu Nina").EmployeeNumber
            .Should().Be(8000032, "auch die Nummer eines gelöschten Agenturfahrzeugs ist vergeben");
        _vehicles.All.Single(vehicle => vehicle.Name == "Neu").Number.Should().Be(8000033);
        _repository.All.Single(employee => employee.Name == "Neu Otto").EmployeeNumber.Should().Be(8000034);
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_Agentur_ab()
    {
        var result = await CreateHandler()
            .Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input(agencyId: Guid.NewGuid())), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.agency_employee.agency_not_found");
        _repository.All.Should().BeEmpty();
        _numbers.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_Faehigkeit_und_Fahrzeugtyp_ab()
    {
        var vehicleType = await SeedFunctionAsync("Lastwagen", ResourceFunctionKinds.VehicleType);

        var unknown = await CreateHandler()
            .Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input(functionId: Guid.NewGuid())), default);
        var forVehicles = await CreateHandler()
            .Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input(functionId: vehicleType.Id.Value)), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.agency_employee.function_not_found");
        forVehicles.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.agency_employee.function_for_vehicles");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_meldet_eine_Regel_der_Domaene_als_Geschaeftsregel()
    {
        // Der Validator fängt das vor dem Handler ab; der Handler bleibt trotzdem sicher.
        var input = AgencyEmployeeSamples.Input(new string('x', AgencyEmployee.NameMaxLength + 1));

        var result = await CreateHandler().Handle(new CreateAgencyEmployee(input), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.agency_employee.name_too_long");
        _repository.All.Should().BeEmpty();
    }

    // ---- «Aktiv» schaltet nur der Administrator (C-020) -------------------

    [Fact]
    public async Task Create_ohne_Administrator_legt_immer_aktiv_an()
    {
        var result = await CreateHandler().Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input(isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().IsActive.Should().BeTrue("für Nicht-Administratoren gilt der Vorgabewert");
    }

    [Fact]
    public async Task Create_als_Administrator_kann_nicht_aktiv_anlegen()
    {
        var result = await CreateHandler(AgencyEmployeeTestUser.Administrator())
            .Handle(new CreateAgencyEmployee(AgencyEmployeeSamples.Input(isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_ohne_Administrator_darf_Aktiv_nicht_aendern()
    {
        var employee = await SeedAsync();

        var result = await UpdateHandler().Handle(
            new UpdateAgencyEmployee(employee.Id.Value, employee.Version, AgencyEmployeeSamples.Input("Anders Anna", isActive: false)),
            default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Contain("Administrator");
        employee.IsActive.Should().BeTrue();
        employee.Name.Should().Be("Muster Max", "die Anfrage wird als Ganzes abgelehnt");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_ohne_Administrator_aendert_die_uebrigen_Angaben_wenn_Aktiv_gleich_bleibt()
    {
        var employee = await SeedAsync(isActive: false);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyEmployee(employee.Id.Value, employee.Version, AgencyEmployeeSamples.Input("Anders Anna", isActive: false)),
            default);

        result.IsSuccess.Should().BeTrue();
        employee.Name.Should().Be("Anders Anna");
        employee.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_als_Administrator_schaltet_Aktiv()
    {
        var employee = await SeedAsync();
        var administrator = AgencyEmployeeTestUser.Administrator();

        var off = await UpdateHandler(administrator).Handle(
            new UpdateAgencyEmployee(employee.Id.Value, employee.Version, AgencyEmployeeSamples.Input(isActive: false)), default);
        var inactive = employee.IsActive;
        var on = await UpdateHandler(administrator).Handle(
            new UpdateAgencyEmployee(employee.Id.Value, employee.Version, AgencyEmployeeSamples.Input()), default);

        off.IsSuccess.Should().BeTrue();
        inactive.Should().BeFalse();
        on.IsSuccess.Should().BeTrue();
        employee.IsActive.Should().BeTrue();
    }

    // ---- Eingabeprüfung --------------------------------------------------

    [Fact]
    public void Validator_nimmt_gueltige_Eingaben_an()
    {
        var validator = new AgencyEmployeeInputValidator();

        validator.Validate(AgencyEmployeeSamples.Input()).IsValid.Should().BeTrue();
        validator.Validate(AgencyEmployeeSamples.Input() with { LicenseType = null, CountryId = null, AgencyName = null }).IsValid
            .Should().BeTrue();
    }

    [Fact]
    public void Validator_verlangt_Name_und_Bereich()
    {
        var result = new AgencyEmployeeInputValidator().Validate(AgencyEmployeeSamples.Input(name: " ") with { DepartmentId = null });

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Name", "DepartmentId");
    }

    [Fact]
    public void Validator_lehnt_leere_Verweise_und_negativen_Fuehrerschein_ab()
    {
        var input = AgencyEmployeeSamples.Input() with
        {
            AgencyId = Guid.Empty,
            FunctionId = Guid.Empty,
            CountryId = Guid.Empty,
            LicenseType = -1,
        };

        var result = new AgencyEmployeeInputValidator().Validate(input);

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("AgencyId", "FunctionId", "CountryId", "LicenseType");
    }

    [Fact]
    public void Validator_der_Befehle_meldet_fehlende_Eingaben()
    {
        new CreateAgencyEmployeeValidator().Validate(new CreateAgencyEmployee(null!)).IsValid.Should().BeFalse();
        new UpdateAgencyEmployeeValidator().Validate(new UpdateAgencyEmployee(Guid.Empty, 0, AgencyEmployeeSamples.Input())).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be("Id");
        new UpdateAgencyEmployeeValidator().Validate(new UpdateAgencyEmployee(Guid.NewGuid(), 0, AgencyEmployeeSamples.Input(name: ""))).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be("Data.Name");
        new DeleteAgencyEmployeeValidator().Validate(new DeleteAgencyEmployee(Guid.Empty, 0)).IsValid.Should().BeFalse();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_die_Angaben_und_laesst_Nummer_und_Zeitraeume_stehen()
    {
        var employee = await SeedAsync();
        await SeedPeriodAsync(employee, 1, 5);

        // «Aktiv» ändert nur ein Administrator.
        var input = AgencyEmployeeSamples.Input("Anders Anna", departmentId: AgencyEmployeeSamples.Basel, isActive: false)
            with { City = "Basel", IsInternal = true };
        var result = await UpdateHandler(AgencyEmployeeTestUser.Administrator())
            .Handle(new UpdateAgencyEmployee(employee.Id.Value, employee.Version, input), default);

        result.IsSuccess.Should().BeTrue();
        employee.Name.Should().Be("Anders Anna");
        employee.City.Should().Be("Basel");
        employee.IsActive.Should().BeFalse();
        employee.IsInternal.Should().BeTrue();
        employee.DepartmentId.Should().Be(AgencyEmployeeSamples.Basel);
        employee.EmployeeNumber.Should().Be(8000001);
        _periods.All.Should().ContainSingle();
        _periods.Updates.Should().Be(0);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var employee = await SeedAsync();

        var result = await UpdateHandler(AgencyEmployeeTestUser.Reader()).Handle(
            new UpdateAgencyEmployee(employee.Id.Value, employee.Version, AgencyEmployeeSamples.Input("Anders Anna")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        employee.Name.Should().Be("Muster Max");
    }

    [Fact]
    public async Task Update_prueft_Version_und_Existenz()
    {
        var employee = await SeedAsync();

        var outdated = await UpdateHandler().Handle(
            new UpdateAgencyEmployee(employee.Id.Value, employee.Version + 1, AgencyEmployeeSamples.Input("Anders Anna")), default);
        var missing = await UpdateHandler().Handle(
            new UpdateAgencyEmployee(Guid.NewGuid(), 0, AgencyEmployeeSamples.Input("Anders Anna")), default);

        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        employee.Name.Should().Be("Muster Max");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_prueft_nur_geaenderte_Verweise()
    {
        // Ein migrierter Mitarbeiter verweist auf eine Agentur und eine Funktion, die es nicht mehr gibt.
        var goneAgency = Guid.NewGuid();
        var goneFunction = Guid.NewGuid();
        var employee = await SeedAsync(agencyId: goneAgency, functionId: goneFunction);

        var unchanged = await UpdateHandler().Handle(
            new UpdateAgencyEmployee(
                employee.Id.Value, employee.Version, AgencyEmployeeSamples.Input("Anders Anna", goneAgency, goneFunction)),
            default);
        var changed = await UpdateHandler().Handle(
            new UpdateAgencyEmployee(
                employee.Id.Value, employee.Version, AgencyEmployeeSamples.Input("Anders Anna", Guid.NewGuid(), goneFunction)),
            default);

        unchanged.IsSuccess.Should().BeTrue();
        changed.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.agency_employee.agency_not_found");
        employee.AgencyId!.Value.Value.Should().Be(goneAgency);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_den_Mitarbeiter_und_laesst_seine_Zeitraeume_als_Historie_stehen()
    {
        var employee = await SeedAsync();
        await SeedPeriodAsync(employee, 1, 5);
        var handler = new DeleteAgencyEmployeeHandler(_repository, AgencyEmployeeTestUser.Editor());

        var result = await handler.Handle(new DeleteAgencyEmployee(employee.Id.Value, employee.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(employee);
        _periods.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_verlangt_Loeschrecht_Version_und_Existenz()
    {
        var employee = await SeedAsync();
        var editorOnly = new AgencyEmployeeTestUser(AgencyEmployeePermissions.View, AgencyEmployeePermissions.Edit);

        var forbidden = await new DeleteAgencyEmployeeHandler(_repository, editorOnly)
            .Handle(new DeleteAgencyEmployee(employee.Id.Value, employee.Version), default);
        var handler = new DeleteAgencyEmployeeHandler(_repository, AgencyEmployeeTestUser.Editor());
        var outdated = await handler.Handle(new DeleteAgencyEmployee(employee.Id.Value, employee.Version + 1), default);
        var missing = await handler.Handle(new DeleteAgencyEmployee(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().ContainSingle();
    }

    // ---- Lesen -----------------------------------------------------------

    [Fact]
    public async Task List_verlangt_Leserecht()
    {
        await SeedAsync();
        var handler = new ListAgencyEmployeesHandler(_repository, _agencies, AgencyEmployeeTestUser.SignedInOnly());

        var result = await handler.Handle(new ListAgencyEmployees(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_liefert_nach_Name_sortiert_und_nach_Bereich_gefiltert()
    {
        var agency = await SeedAgencyAsync("Personal GmbH");
        await SeedAsync("Zeller Zoe", 8000001, agency.Id.Value);
        await SeedAsync("anders Anna", 8000002);
        await SeedAsync("Basler Beat", 8000003, departmentId: AgencyEmployeeSamples.Basel, isActive: false);
        var handler = new ListAgencyEmployeesHandler(_repository, _agencies, AgencyEmployeeTestUser.Reader());

        var all = await handler.Handle(new ListAgencyEmployees(), default);
        var zurich = await handler.Handle(new ListAgencyEmployees(AgencyEmployeeSamples.Zurich), default);

        all.Value.Select(item => item.Name).Should().Equal("anders Anna", "Basler Beat", "Zeller Zoe");
        zurich.Value.Select(item => item.Name).Should().Equal("anders Anna", "Zeller Zoe");

        // Mit Agentur gilt deren Name, sonst der freie Text.
        all.Value.Single(item => item.Name == "Zeller Zoe").AgencyDisplayName.Should().Be("Personal GmbH");
        all.Value.Single(item => item.Name == "anders Anna").AgencyDisplayName.Should().Be("Temporär AG");
        all.Value.Single(item => item.Name == "Basler Beat").IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Get_liefert_den_Mitarbeiter_mit_Versionsmarke()
    {
        var agency = await SeedAgencyAsync("Personal GmbH");
        var employee = await SeedAsync(agencyId: agency.Id.Value);
        var handler = new GetAgencyEmployeeHandler(_repository, _agencies, AgencyEmployeeTestUser.Reader());

        var result = await handler.Handle(new GetAgencyEmployee(employee.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Muster Max");
        result.Value.EmployeeNumber.Should().Be(8000001);
        result.Value.AgencyId.Should().Be(agency.Id.Value);
        result.Value.AgencyName.Should().Be("Temporär AG");
        result.Value.AgencyDisplayName.Should().Be("Personal GmbH");
        result.Value.Version.Should().Be(employee.Version);
    }

    [Fact]
    public async Task Get_verlangt_Leserecht_und_meldet_Unbekanntes()
    {
        var employee = await SeedAsync();

        var forbidden = await new GetAgencyEmployeeHandler(_repository, _agencies, AgencyEmployeeTestUser.SignedInOnly())
            .Handle(new GetAgencyEmployee(employee.Id.Value), default);
        var missing = await new GetAgencyEmployeeHandler(_repository, _agencies, AgencyEmployeeTestUser.Reader())
            .Handle(new GetAgencyEmployee(Guid.NewGuid()), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Auswahlliste für andere Masken ----------------------------------

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung()
    {
        await SeedAsync();

        var signedIn = await new ListAgencyEmployeeOptionsHandler(_repository, _agencies, AgencyEmployeeTestUser.SignedInOnly())
            .Handle(new ListAgencyEmployeeOptions(), default);
        var anonymous = await new ListAgencyEmployeeOptionsHandler(_repository, _agencies, AgencyEmployeeTestUser.Anonymous())
            .Handle(new ListAgencyEmployeeOptions(), default);

        signedIn.IsSuccess.Should().BeTrue();
        signedIn.Value.Should().ContainSingle();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_filtern_nach_Aktiv_Bereich_Agentur_und_Tag()
    {
        var agency = await SeedAgencyAsync("Personal GmbH");
        var available = await SeedAsync("Da Dora", 8000001, agency.Id.Value);
        await SeedPeriodAsync(available, 5, 7);
        await SeedAsync("Fern Fritz", 8000002);
        await SeedAsync("Inaktiv Ida", 8000003, isActive: false);
        await SeedAsync("Basler Beat", 8000004, departmentId: AgencyEmployeeSamples.Basel);
        var handler = new ListAgencyEmployeeOptionsHandler(_repository, _agencies, AgencyEmployeeTestUser.SignedInOnly());

        var active = await handler.Handle(new ListAgencyEmployeeOptions(), default);
        var withInactive = await handler.Handle(new ListAgencyEmployeeOptions(IncludeInactive: true), default);
        var zurich = await handler.Handle(new ListAgencyEmployeeOptions(AgencyEmployeeSamples.Zurich), default);
        var ofAgency = await handler.Handle(new ListAgencyEmployeeOptions(AgencyId: agency.Id.Value), default);
        var onDay = await handler.Handle(new ListAgencyEmployeeOptions(AvailableOn: AgencyEmployeeSamples.Day(6)), default);
        var offDay = await handler.Handle(new ListAgencyEmployeeOptions(AvailableOn: AgencyEmployeeSamples.Day(8)), default);

        active.Value.Select(option => option.Name).Should().Equal("Basler Beat", "Da Dora", "Fern Fritz");
        withInactive.Value.Should().HaveCount(4);
        zurich.Value.Select(option => option.Name).Should().Equal("Da Dora", "Fern Fritz");
        ofAgency.Value.Select(option => option.Name).Should().Equal("Da Dora");
        onDay.Value.Select(option => option.Name).Should().Equal("Da Dora");
        offDay.Value.Should().BeEmpty();

        var option = onDay.Value.Single();
        option.EmployeeNumber.Should().Be(8000001);
        option.AgencyId.Should().Be(agency.Id.Value);
        option.AgencyName.Should().Be("Personal GmbH");
        option.LicenseType.Should().Be(3);
        option.DepartmentId.Should().Be(AgencyEmployeeSamples.Zurich);
    }

    [Fact]
    public async Task Options_fuer_einen_Tag_zaehlen_einen_geloeschten_Zeitraum_nicht()
    {
        var employee = await SeedAsync("Da Dora");
        await SeedPeriodAsync(employee, 5, 7);
        var handler = new ListAgencyEmployeeOptionsHandler(_repository, _agencies, AgencyEmployeeTestUser.SignedInOnly());

        var before = await handler.Handle(new ListAgencyEmployeeOptions(AvailableOn: AgencyEmployeeSamples.Day(6)), default);
        _periods.Remove(_periods.All.Single());
        var after = await handler.Handle(new ListAgencyEmployeeOptions(AvailableOn: AgencyEmployeeSamples.Day(6)), default);

        before.Value.Should().ContainSingle();
        after.Value.Should().BeEmpty();
    }
}
