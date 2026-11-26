using FluentAssertions;
using Helios.Modules.Employee.Application.Vehicles;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Modules.Employee.Tests.Functions;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.Vehicles;

public sealed class VehicleHandlerTests
{
    private readonly InMemoryVehicleRepository _repository = new();
    private readonly InMemoryResourceFunctionRepository _functions = new();

    private static VehicleData Data(int number = 12, string description = "Möbelwagen 18 t", bool isActive = true) => new()
    {
        VehicleNumber = number,
        Description = description,
        IsActive = isActive,
        LicensePlate = "ZH 123 456",
        LicenseTypes = [3],
    };

    private async Task<Vehicle> SeedAsync(VehicleData data)
    {
        var vehicle = Vehicle.Create(VehicleId.New(), data);
        await _repository.AddAsync(vehicle);
        return vehicle;
    }

    private async Task<ResourceFunction> SeedFunctionAsync(string name, int kind)
    {
        var function = ResourceFunction.Create(ResourceFunctionId.New(), name, null, kind, null, 0, isActive: true);
        await _functions.AddAsync(function);
        return function;
    }

    private CreateVehicleHandler CreateHandler(VehicleTestUser? user = null) =>
        new(_repository, _functions, user ?? VehicleTestUser.Editor());

    private UpdateVehicleHandler UpdateHandler(VehicleTestUser? user = null) =>
        new(_repository, _functions, user ?? VehicleTestUser.Editor());

    private static string RuleOf(FluentResults.IResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var result = await CreateHandler(VehicleTestUser.Reader()).Handle(new CreateVehicle(Data()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Fahrzeug_an_und_gibt_seine_Id_zurueck()
    {
        var type = await SeedFunctionAsync("Möbelwagen", ResourceFunctionKinds.VehicleType);

        var result = await CreateHandler().Handle(
            new CreateVehicle(Data() with { Description = " Möbelwagen  18 t ", FunctionId = type.Id.Value, Volume = 45 }), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Description.Should().Be("Möbelwagen 18 t");
        created.FunctionId.Should().Be(type.Id);
        created.Volume.Should().Be(45);
        created.LicenseTypes.Should().Equal(3);
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_lehnt_eine_vergebene_Fahrzeugnummer_ab()
    {
        await SeedAsync(Data(12));

        var result = await CreateHandler().Handle(new CreateVehicle(Data(12, "Lieferwagen")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_mehrere_Fahrzeuge_ohne_Nummer()
    {
        await SeedAsync(Data(0, "Anhänger A"));

        var result = await CreateHandler().Handle(new CreateVehicle(Data(0, "Anhänger B")), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_lehnt_unbekannten_Fahrzeugtyp_ab()
    {
        var result = await CreateHandler().Handle(new CreateVehicle(Data() with { FunctionId = Guid.NewGuid() }), default);

        RuleOf(result).Should().Be("employee.vehicle.function_not_found");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_lehnt_eine_Funktion_ab_die_kein_Fahrzeugtyp_ist()
    {
        var driver = await SeedFunctionAsync("Chauffeur", ResourceFunctionKinds.Function);

        var result = await CreateHandler().Handle(new CreateVehicle(Data() with { FunctionId = driver.Id.Value }), default);

        RuleOf(result).Should().Be("employee.vehicle.function_not_a_vehicle_type");
    }

    [Fact]
    public async Task Create_lehnt_unbekannten_Standard_Anhaenger_ab()
    {
        var result = await CreateHandler().Handle(new CreateVehicle(Data() with { DefaultTrailerId = Guid.NewGuid() }), default);

        RuleOf(result).Should().Be("employee.vehicle.trailer_not_found");
    }

    [Fact]
    public async Task Create_uebernimmt_ein_anderes_Fahrzeug_als_Standard_Anhaenger()
    {
        var trailer = await SeedAsync(Data(50, "Anhänger"));

        var result = await CreateHandler().Handle(new CreateVehicle(Data() with { DefaultTrailerId = trailer.Id.Value }), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single(vehicle => vehicle.VehicleNumber == 12).DefaultTrailerId.Should().Be(trailer.Id);
    }

    [Fact]
    public async Task Create_meldet_eine_verletzte_Regel_des_Fahrzeugs()
    {
        var result = await CreateHandler().Handle(new CreateVehicle(Data() with { Mileage = -1 }), default);

        RuleOf(result).Should().Be("employee.vehicle.mileage_out_of_range");
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var vehicle = await SeedAsync(Data());

        var result = await UpdateHandler(VehicleTestUser.Reader()).Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data(description: "Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        vehicle.Description.Should().Be("Möbelwagen 18 t");
    }

    [Fact]
    public async Task Update_meldet_ein_unbekanntes_Fahrzeug()
    {
        var result = await UpdateHandler().Handle(new UpdateVehicle(Guid.NewGuid(), 0, Data()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var vehicle = await SeedAsync(Data());

        var result = await UpdateHandler().Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version + 1, Data(description: "Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        vehicle.Description.Should().Be("Möbelwagen 18 t");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_die_Angaben()
    {
        var vehicle = await SeedAsync(Data());

        // «Aktiv» ändert nur ein Administrator.
        var result = await UpdateHandler(VehicleTestUser.Administrator()).Handle(
            new UpdateVehicle(
                vehicle.Id.Value,
                vehicle.Version,
                Data(description: "Möbelwagen 26 t", isActive: false) with { LicenseTypes = [3, 4], TotalWeight = 26000 }),
            default);

        result.IsSuccess.Should().BeTrue();
        vehicle.Description.Should().Be("Möbelwagen 26 t");
        vehicle.IsActive.Should().BeFalse();
        vehicle.TotalWeight.Should().Be(26000);
        vehicle.LicenseTypes.Should().Equal(3, 4);
        _repository.Updates.Should().Be(1);
    }

    // ---- «Aktiv» schaltet nur der Administrator (C-020) -------------------

    [Fact]
    public async Task Create_ohne_Administrator_legt_immer_aktiv_an()
    {
        var result = await CreateHandler().Handle(new CreateVehicle(Data(isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().IsActive.Should().BeTrue("für Nicht-Administratoren gilt der Vorgabewert");
    }

    [Fact]
    public async Task Create_als_Administrator_kann_nicht_aktiv_anlegen()
    {
        var result = await CreateHandler(VehicleTestUser.Administrator()).Handle(new CreateVehicle(Data(isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_ohne_Administrator_darf_Aktiv_nicht_aendern()
    {
        var vehicle = await SeedAsync(Data());

        var result = await UpdateHandler().Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data(description: "Neu", isActive: false)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Contain("Administrator");
        vehicle.IsActive.Should().BeTrue();
        vehicle.Description.Should().Be("Möbelwagen 18 t", "die Anfrage wird als Ganzes abgelehnt");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_ohne_Administrator_aendert_die_uebrigen_Angaben_wenn_Aktiv_gleich_bleibt()
    {
        var vehicle = await SeedAsync(Data(isActive: false));

        var result = await UpdateHandler().Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data(description: "Neu", isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        vehicle.Description.Should().Be("Neu");
        vehicle.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_als_Administrator_schaltet_wieder_aktiv()
    {
        var vehicle = await SeedAsync(Data(isActive: false));

        var result = await UpdateHandler(VehicleTestUser.Administrator()).Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data()), default);

        result.IsSuccess.Should().BeTrue();
        vehicle.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Update_nur_der_Fuehrerscheine_erhoeht_die_Revision_damit_die_Versionsmarke_wechselt()
    {
        var vehicle = await SeedAsync(Data());
        var before = vehicle.Revision;

        var result = await UpdateHandler().Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data() with { LicenseTypes = [3, 4] }), default);

        result.IsSuccess.Should().BeTrue();
        vehicle.LicenseTypes.Should().Equal(3, 4);
        vehicle.Revision.Should().Be(before + 1, "die Zeile des Fahrzeugs muss sich ändern, damit seine Versionsmarke wechselt");
    }

    [Fact]
    public async Task Update_ohne_Aenderung_erhoeht_die_Revision_nicht()
    {
        var vehicle = await SeedAsync(Data());
        var before = vehicle.Revision;

        var result = await UpdateHandler().Handle(new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data()), default);

        result.IsSuccess.Should().BeTrue();
        vehicle.Revision.Should().Be(before);
    }

    [Fact]
    public async Task Update_das_den_Fahrer_leert_entfernt_den_alten_Schluessel_und_die_Uebernahme_setzt_ihn_nicht_wieder()
    {
        var driver = Guid.NewGuid();
        var deputy = Guid.NewGuid();
        var vehicle = await SeedAsync(Data());
        vehicle.LinkLegacyDrivers(41, 42);
        vehicle.AdoptLegacyDrivers(driver, deputy);

        // Die Maske sendet alle Angaben zurück, den Fahrer geleert und den Stellvertreter unverändert.
        var result = await UpdateHandler().Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data() with { DriverEmployeeId = null, DeputyDriverEmployeeId = deputy }),
            default);

        result.IsSuccess.Should().BeTrue();
        vehicle.DriverEmployeeId.Should().BeNull();
        vehicle.DriverEmployeeLegacyId.Should().BeNull();
        vehicle.DeputyDriverEmployeeId.Should().Be(deputy);
        vehicle.DeputyDriverEmployeeLegacyId.Should().Be(42);

        // Ein erneuter Lauf der Datenübernahme trägt den geleerten Fahrer nicht wieder ein.
        var linked = vehicle.AdoptLegacyDrivers(driver, deputy);
        linked.Driver.Should().BeFalse();
        vehicle.DriverEmployeeId.Should().BeNull();
    }

    [Fact]
    public async Task Update_darf_die_eigene_Nummer_behalten_aber_keine_fremde_nehmen()
    {
        var vehicle = await SeedAsync(Data(12));
        await SeedAsync(Data(13, "Lieferwagen"));

        var same = await UpdateHandler().Handle(new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data(12, "Neu")), default);
        var taken = await UpdateHandler().Handle(new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data(13, "Neu")), default);

        same.IsSuccess.Should().BeTrue();
        taken.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        vehicle.VehicleNumber.Should().Be(12);
    }

    [Fact]
    public async Task Update_laesst_einen_uebernommenen_Fahrzeugtyp_stehen_der_den_Regeln_nicht_entspricht()
    {
        // Altdaten: Das Fahrzeug verweist auf eine Funktion, die kein Fahrzeugtyp ist.
        var driver = await SeedFunctionAsync("Chauffeur", ResourceFunctionKinds.Function);
        var vehicle = await SeedAsync(Data() with { FunctionId = driver.Id.Value });

        var unchanged = await UpdateHandler().Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data(description: "Neu") with { FunctionId = driver.Id.Value }), default);

        unchanged.IsSuccess.Should().BeTrue("der Verweis hat sich nicht geändert");
        vehicle.Description.Should().Be("Neu");

        var other = await SeedFunctionAsync("Packer", ResourceFunctionKinds.Function);
        var changed = await UpdateHandler().Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data(description: "Neu") with { FunctionId = other.Id.Value }), default);

        RuleOf(changed).Should().Be("employee.vehicle.function_not_a_vehicle_type");
        vehicle.FunctionId.Should().Be(driver.Id);
    }

    [Fact]
    public async Task Update_lehnt_das_Fahrzeug_selbst_als_Standard_Anhaenger_ab()
    {
        var vehicle = await SeedAsync(Data());

        var result = await UpdateHandler().Handle(
            new UpdateVehicle(vehicle.Id.Value, vehicle.Version, Data() with { DefaultTrailerId = vehicle.Id.Value }), default);

        RuleOf(result).Should().Be("employee.vehicle.trailer_is_self");
        vehicle.DefaultTrailerId.Should().BeNull();
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_verlangt_das_Loeschrecht()
    {
        var vehicle = await SeedAsync(Data());
        var handler = new DeleteVehicleHandler(_repository, new VehicleTestUser(VehiclePermissions.View, VehiclePermissions.Edit));

        var result = await handler.Handle(new DeleteVehicle(vehicle.Id.Value, vehicle.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_entfernt_das_Fahrzeug()
    {
        var vehicle = await SeedAsync(Data());
        var handler = new DeleteVehicleHandler(_repository, VehicleTestUser.Editor());

        var result = await handler.Handle(new DeleteVehicle(vehicle.Id.Value, vehicle.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(vehicle);
    }

    [Fact]
    public async Task Delete_meldet_unbekanntes_Fahrzeug_und_veraltete_Versionsmarke()
    {
        var vehicle = await SeedAsync(Data());
        var handler = new DeleteVehicleHandler(_repository, VehicleTestUser.Editor());

        var unknown = await handler.Handle(new DeleteVehicle(Guid.NewGuid(), 0), default);
        var outdated = await handler.Handle(new DeleteVehicle(vehicle.Id.Value, vehicle.Version + 1), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_lehnt_ein_Fahrzeug_ab_das_Standard_Anhaenger_ist()
    {
        var trailer = await SeedAsync(Data(50, "Anhänger"));
        await SeedAsync(Data() with { DefaultTrailerId = trailer.Id.Value });
        var handler = new DeleteVehicleHandler(_repository, VehicleTestUser.Editor());

        var result = await handler.Handle(new DeleteVehicle(trailer.Id.Value, trailer.Version), default);

        RuleOf(result).Should().Be("employee.vehicle.used_as_trailer");
        _repository.Removed.Should().BeEmpty();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task List_verlangt_das_Leserecht()
    {
        var handler = new ListVehiclesHandler(_repository, VehicleTestUser.SignedInOnly());

        var result = await handler.Handle(new ListVehicles(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_liefert_alle_Fahrzeuge_nach_Nummer()
    {
        await SeedAsync(Data(30, "C"));
        await SeedAsync(Data(10, "A", isActive: false));
        await SeedAsync(Data(20, "B"));
        var handler = new ListVehiclesHandler(_repository, VehicleTestUser.Reader());

        var result = await handler.Handle(new ListVehicles(), default);

        result.Value.Select(vehicle => vehicle.Data.VehicleNumber).Should().Equal(10, 20, 30);
        result.Value[0].DisplayName.Should().Be("10 A");
        result.Value[0].Data.IsActive.Should().BeFalse();
        result.Value[0].Data.LicenseTypes.Should().Equal(3);
    }

    [Fact]
    public async Task Get_liefert_ein_Fahrzeug_oder_meldet_dass_es_fehlt()
    {
        var vehicle = await SeedAsync(Data());
        var handler = new GetVehicleHandler(_repository, VehicleTestUser.Reader());

        var found = await handler.Handle(new GetVehicle(vehicle.Id.Value), default);
        var missing = await handler.Handle(new GetVehicle(Guid.NewGuid()), default);
        var forbidden = await new GetVehicleHandler(_repository, VehicleTestUser.SignedInOnly())
            .Handle(new GetVehicle(vehicle.Id.Value), default);

        found.Value.Id.Should().Be(vehicle.Id.Value);
        found.Value.Data.Description.Should().Be("Möbelwagen 18 t");
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Options_verlangt_nur_eine_Anmeldung()
    {
        await SeedAsync(Data());

        var signedIn = await new ListVehicleOptionsHandler(_repository, VehicleTestUser.SignedInOnly())
            .Handle(new ListVehicleOptions(), default);
        var anonymous = await new ListVehicleOptionsHandler(_repository, VehicleTestUser.Anonymous())
            .Handle(new ListVehicleOptions(), default);

        signedIn.Value.Should().ContainSingle().Which.DisplayName.Should().Be("12 Möbelwagen 18 t");
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_filtert_nach_aktiv_Bereich_und_Fahrzeugtyp()
    {
        var department = Guid.NewGuid();
        var type = await SeedFunctionAsync("Möbelwagen", ResourceFunctionKinds.VehicleType);
        await SeedAsync(Data(10, "A") with { DepartmentId = department, FunctionId = type.Id.Value });
        await SeedAsync(Data(20, "B", isActive: false) with { DepartmentId = department });
        await SeedAsync(Data(30, "C"));
        var handler = new ListVehicleOptionsHandler(_repository, VehicleTestUser.SignedInOnly());

        var active = await handler.Handle(new ListVehicleOptions(), default);
        var all = await handler.Handle(new ListVehicleOptions(IncludeInactive: true), default);
        var ofDepartment = await handler.Handle(new ListVehicleOptions(IncludeInactive: true, DepartmentId: department), default);
        var ofType = await handler.Handle(new ListVehicleOptions(FunctionId: type.Id.Value), default);

        active.Value.Select(option => option.VehicleNumber).Should().Equal(10, 30);
        all.Value.Select(option => option.VehicleNumber).Should().Equal(10, 20, 30);
        ofDepartment.Value.Select(option => option.VehicleNumber).Should().Equal(10, 20);
        ofType.Value.Should().ContainSingle().Which.FunctionId.Should().Be(type.Id.Value);
    }

    // ---- Validatoren -----------------------------------------------------

    [Fact]
    public void Validatoren_pruefen_die_Pflichtangaben()
    {
        var create = new CreateVehicleValidator();
        create.Validate(new CreateVehicle(Data())).IsValid.Should().BeTrue();
        create.Validate(new CreateVehicle(Data(description: ""))).IsValid.Should().BeFalse();
        create.Validate(new CreateVehicle(Data(description: "   "))).IsValid.Should().BeFalse();
        create.Validate(new CreateVehicle(Data(description: new string('x', Vehicle.DescriptionMaxLength + 1)))).IsValid.Should().BeFalse();
        create.Validate(new CreateVehicle(Data(number: -1))).IsValid.Should().BeFalse();
        create.Validate(new CreateVehicle(null!)).IsValid.Should().BeFalse();

        var update = new UpdateVehicleValidator();
        update.Validate(new UpdateVehicle(Guid.NewGuid(), 1, Data())).IsValid.Should().BeTrue();
        update.Validate(new UpdateVehicle(Guid.Empty, 1, Data())).IsValid.Should().BeFalse();
        update.Validate(new UpdateVehicle(Guid.NewGuid(), 1, Data(description: ""))).IsValid.Should().BeFalse();
        update.Validate(new UpdateVehicle(Guid.NewGuid(), 1, null!)).IsValid.Should().BeFalse();

        var delete = new DeleteVehicleValidator();
        delete.Validate(new DeleteVehicle(Guid.NewGuid(), 1)).IsValid.Should().BeTrue();
        delete.Validate(new DeleteVehicle(Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_meldet_fehlende_Angaben_beim_Feld()
    {
        var failures = new CreateVehicleValidator().Validate(new CreateVehicle(Data(number: -1, description: ""))).Errors;

        failures.Should().HaveCount(2);
        failures.Should().Contain(failure =>
            failure.PropertyName == "Description" && failure.ErrorMessage == "Die Bezeichnung des Fahrzeugs ist erforderlich.");
        failures.Should().Contain(failure =>
            failure.PropertyName == "VehicleNumber" && failure.ErrorMessage == "Die Fahrzeugnummer darf nicht negativ sein.");
    }
}
