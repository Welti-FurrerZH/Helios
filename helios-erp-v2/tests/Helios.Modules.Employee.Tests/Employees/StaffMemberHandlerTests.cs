using FluentAssertions;
using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Modules.Employee.Tests.Functions;
using Helios.Modules.Employee.Tests.Vehicles;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.Employees;

public sealed class StaffMemberHandlerTests
{
    private readonly InMemoryStaffMemberRepository _repository = new();
    private readonly InMemoryResourceFunctionRepository _functions = new();
    private readonly InMemoryVehicleRepository _vehicles = new();

    /// <summary>Typ eines Mitarbeiters, dessen Personalien Abacus führt (jeder ausser 3).</summary>
    private const int AbacusType = 1;

    /// <summary>
    /// Angaben eines Mitarbeiters, dessen Personalien in der Maske gepflegt werden (Typ 3): Nur bei
    /// ihm sind Name und Anschrift änderbar und vergibt die Anwendung die Personalnummer.
    /// </summary>
    private static StaffMemberData Data(int number = 1204, string lastName = "Muster", bool isActive = true) => new()
    {
        EmployeeType = StaffPersonRules.LocallyManagedEmployeeType,
        PersonnelNumber = number,
        LastName = lastName,
        FirstName = "Anna",
        IsActive = isActive,
        LicenseTypes = [3],
    };

    private async Task<StaffMember> SeedAsync(StaffMemberData data)
    {
        var member = StaffMember.Create(StaffMemberId.New(), data);
        await _repository.AddAsync(member);
        return member;
    }

    private async Task<ResourceFunction> SeedFunctionAsync(string name, int kind)
    {
        var function = ResourceFunction.Create(ResourceFunctionId.New(), name, null, kind, null, 0, isActive: true);
        await _functions.AddAsync(function);
        return function;
    }

    private CreateStaffMemberHandler CreateHandler(StaffTestUser? user = null) =>
        new(_repository, _functions, user ?? StaffTestUser.Editor());

    private UpdateStaffMemberHandler UpdateHandler(StaffTestUser? user = null) =>
        new(_repository, _functions, user ?? StaffTestUser.Editor());

    private DeleteStaffMemberHandler DeleteHandler(StaffTestUser? user = null) =>
        new(_repository, _vehicles, user ?? StaffTestUser.Editor());

    private static string RuleOf(FluentResults.IResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var result = await CreateHandler(StaffTestUser.Reader()).Handle(new CreateStaffMember(Data()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Mitarbeiter_an_und_gibt_seine_Id_zurueck()
    {
        var driver = await SeedFunctionAsync("Chauffeur", ResourceFunctionKinds.Function);

        var result = await CreateHandler().Handle(
            new CreateStaffMember(Data() with
            {
                LastName = " Muster ",
                Qualifications = [new StaffQualificationData(driver.Id.Value, 8)],
            }),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.LastName.Should().Be("Muster");
        created.PersonnelNumber.Should().Be(1204);
        created.LicenseTypes.Should().Equal(3);
        created.Qualifications.Should().ContainSingle().Which.FunctionId.Should().Be(driver.Id);
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_vergibt_ohne_Personalnummer_die_naechste_freie()
    {
        await SeedAsync(Data(1204));
        await SeedAsync(Data(310, "Keller"));

        var first = await CreateHandler().Handle(new CreateStaffMember(Data(0, "Neu")), default);

        first.IsSuccess.Should().BeTrue();
        _repository.All.Single(member => member.Id.Value == first.Value).PersonnelNumber.Should().Be(1205);
    }

    [Fact]
    public async Task Create_vergibt_dem_ersten_Mitarbeiter_die_Nummer_1()
    {
        var result = await CreateHandler().Handle(new CreateStaffMember(Data(0)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle().Which.PersonnelNumber.Should().Be(1);
    }

    [Fact]
    public async Task Create_lehnt_eine_vergebene_Personalnummer_ab()
    {
        await SeedAsync(Data(1204));

        var result = await CreateHandler().Handle(new CreateStaffMember(Data(1204, "Keller")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_Funktion_und_Fahrzeugtyp_ab()
    {
        var truck = await SeedFunctionAsync("Möbelwagen", ResourceFunctionKinds.VehicleType);

        var unknown = await CreateHandler().Handle(
            new CreateStaffMember(Data() with { Qualifications = [new StaffQualificationData(Guid.NewGuid(), 1)] }), default);
        var vehicleType = await CreateHandler().Handle(
            new CreateStaffMember(Data() with { Qualifications = [new StaffQualificationData(truck.Id.Value, 1)] }), default);

        RuleOf(unknown).Should().Be("employee.staff_member.function_not_found");
        RuleOf(vehicleType).Should().Be("employee.staff_member.function_not_for_employees");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_meldet_eine_Regel_des_Mitarbeiters_als_Geschaeftsregel()
    {
        var result = await CreateHandler().Handle(new CreateStaffMember(Data() with { Language = "es" }), default);

        RuleOf(result).Should().Be("employee.staff_member.language_invalid");
        _repository.All.Should().BeEmpty();
    }

    // ---- Validatoren -----------------------------------------------------

    [Fact]
    public void Validator_verlangt_Angaben_und_Namen()
    {
        var validator = new CreateStaffMemberValidator();

        validator.Validate(new CreateStaffMember(null!)).IsValid.Should().BeFalse();
        var withoutName = validator.Validate(new CreateStaffMember(Data(lastName: "  ")));

        withoutName.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(StaffMemberData.LastName));
        validator.Validate(new CreateStaffMember(Data())).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("anna@example.org", true)]
    [InlineData("", true)]
    [InlineData("anna", false)]
    [InlineData("anna@", false)]
    [InlineData("@example.org", false)]
    [InlineData("anna @example.org", false)]
    [InlineData("anna@example@org", false)]
    public void Validator_prueft_die_E_Mail_Adresse(string email, bool valid)
    {
        var create = new CreateStaffMemberValidator().Validate(new CreateStaffMember(Data() with { Email = email }));
        var update = new UpdateStaffMemberValidator().Validate(new UpdateStaffMember(Guid.NewGuid(), 1, Data() with { Email = email }));

        create.IsValid.Should().Be(valid);
        update.IsValid.Should().Be(valid);
        if (!valid)
        {
            create.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(StaffMemberData.Email));
        }
    }

    [Fact]
    public void Validator_lehnt_einen_Austritt_vor_dem_Eintritt_ab()
    {
        var joining = new DateOnly(2020, 3, 1);
        var validator = new UpdateStaffMemberValidator();

        var before = validator.Validate(new UpdateStaffMember(
            Guid.NewGuid(), 1, Data() with { DateOfJoining = joining, DateOfLeaving = joining.AddDays(-1) }));
        var sameDay = validator.Validate(new UpdateStaffMember(
            Guid.NewGuid(), 1, Data() with { DateOfJoining = joining, DateOfLeaving = joining }));
        var onlyLeaving = validator.Validate(new UpdateStaffMember(Guid.NewGuid(), 1, Data() with { DateOfLeaving = joining }));

        before.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(StaffMemberData.DateOfLeaving));
        sameDay.IsValid.Should().BeTrue();
        onlyLeaving.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validator_des_Aenderns_verlangt_Id_Angaben_und_Namen()
    {
        var validator = new UpdateStaffMemberValidator();

        validator.Validate(new UpdateStaffMember(Guid.Empty, 1, Data())).IsValid.Should().BeFalse();
        validator.Validate(new UpdateStaffMember(Guid.NewGuid(), 1, null!)).IsValid.Should().BeFalse();
        validator.Validate(new UpdateStaffMember(Guid.NewGuid(), 1, Data(lastName: ""))).IsValid.Should().BeFalse();
        validator.Validate(new UpdateStaffMember(Guid.NewGuid(), 1, Data(number: -1))).IsValid.Should().BeFalse();
        new DeleteStaffMemberValidator().Validate(new DeleteStaffMember(Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var member = await SeedAsync(Data());

        var result = await UpdateHandler(StaffTestUser.Reader()).Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, Data(lastName: "Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        member.LastName.Should().Be("Muster");
    }

    [Fact]
    public async Task Update_meldet_unbekannten_Mitarbeiter_und_veraltete_Versionsmarke()
    {
        var member = await SeedAsync(Data());

        var unknown = await UpdateHandler().Handle(new UpdateStaffMember(Guid.NewGuid(), 0, Data()), default);
        var outdated = await UpdateHandler().Handle(
            new UpdateStaffMember(member.Id.Value, member.Version + 1, Data(lastName: "Neu")), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        member.LastName.Should().Be("Muster");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_die_Angaben()
    {
        var packer = await SeedFunctionAsync("Packer", ResourceFunctionKinds.Function);
        var member = await SeedAsync(Data());

        // «Aktiv» ändert nur ein Administrator.
        var result = await UpdateHandler(StaffTestUser.Administrator()).Handle(
            new UpdateStaffMember(
                member.Id.Value,
                member.Version,
                Data(lastName: "Keller", isActive: false) with
                {
                    LicenseTypes = [3, 4],
                    AllowanceTypes = [1],
                    Qualifications = [new StaffQualificationData(packer.Id.Value, 6)],
                }),
            default);

        result.IsSuccess.Should().BeTrue();
        member.LastName.Should().Be("Keller");
        member.IsActive.Should().BeFalse();
        member.LicenseTypes.Should().Equal(3, 4);
        member.AllowanceTypes.Should().Equal(1);
        member.Qualifications.Should().ContainSingle().Which.Points.Should().Be(6);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_nur_der_Unterlisten_erhoeht_die_Revision_damit_die_Versionsmarke_wechselt()
    {
        var packer = await SeedFunctionAsync("Packer", ResourceFunctionKinds.Function);
        var member = await SeedAsync(Data());
        var before = member.Revision;

        var license = await UpdateHandler().Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, Data() with { LicenseTypes = [3, 4] }), default);
        var afterLicense = member.Revision;
        var allowance = await UpdateHandler().Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, Data() with { LicenseTypes = [3, 4], AllowanceTypes = [1] }), default);
        var afterAllowance = member.Revision;
        var qualification = await UpdateHandler().Handle(
            new UpdateStaffMember(
                member.Id.Value,
                member.Version,
                Data() with
                {
                    LicenseTypes = [3, 4],
                    AllowanceTypes = [1],
                    Qualifications = [new StaffQualificationData(packer.Id.Value, 6)],
                }),
            default);

        license.IsSuccess.Should().BeTrue();
        allowance.IsSuccess.Should().BeTrue();
        qualification.IsSuccess.Should().BeTrue();
        afterLicense.Should().Be(before + 1, "die Zeile des Mitarbeiters muss sich ändern, damit seine Versionsmarke wechselt");
        afterAllowance.Should().Be(before + 2);
        member.Revision.Should().Be(before + 3);
    }

    [Fact]
    public async Task Update_ohne_Aenderung_erhoeht_die_Revision_nicht()
    {
        var packer = await SeedFunctionAsync("Packer", ResourceFunctionKinds.Function);
        var data = Data() with { AllowanceTypes = [1], Qualifications = [new StaffQualificationData(packer.Id.Value, 6)] };
        var member = await SeedAsync(data);
        var before = member.Revision;

        var result = await UpdateHandler().Handle(new UpdateStaffMember(member.Id.Value, member.Version, data), default);

        result.IsSuccess.Should().BeTrue();
        member.Revision.Should().Be(before);
    }

    [Fact]
    public async Task Update_darf_die_eigene_Nummer_behalten_aber_keine_fremde_nehmen()
    {
        var member = await SeedAsync(Data(1204));
        await SeedAsync(Data(1300, "Keller"));

        // Die Personalnummer ändert nur ein Administrator.
        var same = await UpdateHandler().Handle(new UpdateStaffMember(member.Id.Value, member.Version, Data(1204, "Neu")), default);
        var taken = await UpdateHandler(StaffTestUser.Administrator()).Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, Data(1300, "Neu")), default);

        same.IsSuccess.Should().BeTrue();
        taken.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        member.PersonnelNumber.Should().Be(1204);
    }

    [Fact]
    public async Task Update_laesst_eine_uebernommene_Funktion_stehen_die_den_Regeln_nicht_entspricht()
    {
        // Altdaten: Der Mitarbeiter verweist auf einen Fahrzeugtyp.
        var truck = await SeedFunctionAsync("Möbelwagen", ResourceFunctionKinds.VehicleType);
        var member = await SeedAsync(Data());
        member.AddQualification(truck.Id, 3, legacyId: 11);

        var unchanged = await UpdateHandler().Handle(
            new UpdateStaffMember(
                member.Id.Value,
                member.Version,
                Data(lastName: "Neu") with { Qualifications = [new StaffQualificationData(truck.Id.Value, 4)] }),
            default);

        unchanged.IsSuccess.Should().BeTrue("der Verweis hat sich nicht geändert");
        member.Qualifications.Should().ContainSingle().Which.Points.Should().Be(4);

        var trailer = await SeedFunctionAsync("Anhänger", ResourceFunctionKinds.VehicleType);
        var added = await UpdateHandler().Handle(
            new UpdateStaffMember(
                member.Id.Value,
                member.Version,
                Data(lastName: "Neu") with { Qualifications = [new StaffQualificationData(trailer.Id.Value, 1)] }),
            default);

        RuleOf(added).Should().Be("employee.staff_member.function_not_for_employees");
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var member = await SeedAsync(Data());

        var result = await DeleteHandler(new StaffTestUser(StaffMemberPermissions.View, StaffMemberPermissions.Edit))
            .Handle(new DeleteStaffMember(member.Id.Value, member.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_entfernt_den_Mitarbeiter()
    {
        var member = await SeedAsync(Data());

        var result = await DeleteHandler().Handle(new DeleteStaffMember(member.Id.Value, member.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(member);
    }

    [Fact]
    public async Task Delete_meldet_unbekannten_Mitarbeiter_und_veraltete_Versionsmarke()
    {
        var member = await SeedAsync(Data());

        var unknown = await DeleteHandler().Handle(new DeleteStaffMember(Guid.NewGuid(), 0), default);
        var outdated = await DeleteHandler().Handle(new DeleteStaffMember(member.Id.Value, member.Version + 1), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_lehnt_einen_Fahrer_oder_stellvertretenden_Fahrer_ab(bool asDeputy)
    {
        var member = await SeedAsync(Data());
        await _vehicles.AddAsync(Vehicle.Create(
            VehicleId.New(),
            new VehicleData
            {
                VehicleNumber = 12,
                Description = "Möbelwagen",
                DriverEmployeeId = asDeputy ? null : member.Id.Value,
                DeputyDriverEmployeeId = asDeputy ? member.Id.Value : null,
            }));

        var result = await DeleteHandler().Handle(new DeleteStaffMember(member.Id.Value, member.Version), default);

        RuleOf(result).Should().Be("employee.staff_member.used_as_driver");
        _repository.Removed.Should().BeEmpty();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task List_verlangt_das_Leserecht_und_sortiert_nach_Name()
    {
        await SeedAsync(Data(2, "Zeller"));
        await SeedAsync(Data(3, "Amsler", isActive: false));

        var denied = await new ListStaffMembersHandler(_repository, StaffTestUser.SignedInOnly()).Handle(new ListStaffMembers(), default);
        var result = await new ListStaffMembersHandler(_repository, StaffTestUser.Reader()).Handle(new ListStaffMembers(), default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        result.Value.Select(entry => entry.Data.LastName).Should().Equal("Amsler", "Zeller");
        result.Value[0].DisplayName.Should().Be("Amsler Anna");
    }

    [Fact]
    public async Task Get_liefert_den_Mitarbeiter_oder_meldet_ihn_als_unbekannt()
    {
        var member = await SeedAsync(Data());
        var handler = new GetStaffMemberHandler(_repository, StaffTestUser.Reader());

        var found = await handler.Handle(new GetStaffMember(member.Id.Value), default);
        var unknown = await handler.Handle(new GetStaffMember(Guid.NewGuid()), default);
        var denied = await new GetStaffMemberHandler(_repository, StaffTestUser.SignedInOnly())
            .Handle(new GetStaffMember(member.Id.Value), default);

        found.Value.Id.Should().Be(member.Id.Value);
        found.Value.Version.Should().Be(member.Version);
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung_und_liefern_ohne_Angabe_nur_aktive()
    {
        await SeedAsync(Data(2, "Zeller"));
        await SeedAsync(Data(3, "Amsler", isActive: false));

        var anonymous = await new ListStaffMemberOptionsHandler(_repository, StaffTestUser.Anonymous())
            .Handle(new ListStaffMemberOptions(), default);
        var handler = new ListStaffMemberOptionsHandler(_repository, StaffTestUser.SignedInOnly());
        var active = await handler.Handle(new ListStaffMemberOptions(), default);
        var all = await handler.Handle(new ListStaffMemberOptions(IncludeInactive: true), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        active.Value.Select(entry => entry.LastName).Should().Equal("Zeller");
        all.Value.Select(entry => entry.LastName).Should().Equal("Amsler", "Zeller");
        active.Value[0].LicenseTypes.Should().Equal(3);
    }

    [Fact]
    public async Task Options_filtern_nach_Bereich_Funktion_und_Typ()
    {
        var department = Guid.NewGuid();
        var driver = await SeedFunctionAsync("Chauffeur", ResourceFunctionKinds.Function);
        await SeedAsync(Data(2, "Zeller") with
        {
            DepartmentId = department,
            EmployeeType = 3,
            Qualifications = [new StaffQualificationData(driver.Id.Value, 8)],
        });
        await SeedAsync(Data(3, "Amsler") with { EmployeeType = AbacusType });
        var handler = new ListStaffMemberOptionsHandler(_repository, StaffTestUser.SignedInOnly());

        var byDepartment = await handler.Handle(new ListStaffMemberOptions(DepartmentId: department), default);
        var byFunction = await handler.Handle(new ListStaffMemberOptions(FunctionId: driver.Id.Value), default);
        var byType = await handler.Handle(new ListStaffMemberOptions(EmployeeType: 3), default);
        var none = await handler.Handle(new ListStaffMemberOptions(FunctionId: Guid.NewGuid()), default);

        byDepartment.Value.Should().ContainSingle().Which.LastName.Should().Be("Zeller");
        byFunction.Value.Should().ContainSingle().Which.FunctionIds.Should().Equal(driver.Id.Value);
        byType.Value.Should().ContainSingle().Which.EmployeeType.Should().Be(3);
        none.Value.Should().BeEmpty();
    }

    // ---- Heikle Angaben: nur für Administratoren (C-032) -----------------

    private static readonly StaffSensitiveData Sensitive = new()
    {
        HasGoodConductCertificate = true,
        SalaryType = StaffSalaryTypes.Hourly,
        HolidayBalance = 12.5m,
    };

    [Fact]
    public async Task Abfragen_liefern_heikle_Angaben_nur_an_Administratoren()
    {
        var member = await SeedAsync(Data() with { Sensitive = Sensitive });

        var forReader = await new GetStaffMemberHandler(_repository, StaffTestUser.Reader())
            .Handle(new GetStaffMember(member.Id.Value), default);
        var forEditor = await new GetStaffMemberHandler(_repository, StaffTestUser.Editor())
            .Handle(new GetStaffMember(member.Id.Value), default);
        var forAdministrator = await new GetStaffMemberHandler(_repository, StaffTestUser.ReadingAdministrator())
            .Handle(new GetStaffMember(member.Id.Value), default);
        var listForReader = await new ListStaffMembersHandler(_repository, StaffTestUser.Reader()).Handle(new ListStaffMembers(), default);
        var listForAdministrator = await new ListStaffMembersHandler(_repository, StaffTestUser.ReadingAdministrator())
            .Handle(new ListStaffMembers(), default);

        forReader.Value.Data.Sensitive.Should().BeNull("heikle Angaben verlassen den Server nur für Administratoren");
        forEditor.Value.Data.Sensitive.Should().BeNull("das Änderungsrecht der Maske genügt nicht");
        forAdministrator.Value.Data.Sensitive.Should().Be(Sensitive);
        listForReader.Value.Should().ContainSingle().Which.Data.Sensitive.Should().BeNull();
        listForAdministrator.Value.Should().ContainSingle().Which.Data.Sensitive.Should().Be(Sensitive);
        forReader.Value.Data.LastName.Should().Be("Muster", "die übrigen Angaben bleiben sichtbar");
    }

    [Fact]
    public async Task Das_Kennzeichen_Administrator_ersetzt_das_Leserecht_nicht()
    {
        var member = await SeedAsync(Data() with { Sensitive = Sensitive });

        var result = await new GetStaffMemberHandler(_repository, StaffTestUser.SignedInAdministrator())
            .Handle(new GetStaffMember(member.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public void Die_Auswahlliste_fuehrt_keine_heiklen_Angaben()
    {
        var names = typeof(StaffMemberOptionDto).GetProperties().Select(property => property.Name).ToList();
        string[] sensitive =
        [
            nameof(StaffMemberData.Sensitive),
            nameof(StaffSensitiveData.HasGoodConductCertificate),
            nameof(StaffSensitiveData.SalaryType),
            nameof(StaffSensitiveData.HolidayBalance),
            nameof(StaffLeaveDto.LeaveReason),
        ];

        names.Intersect(sensitive).Should().BeEmpty();
    }

    [Fact]
    public async Task Create_uebernimmt_heikle_Angaben_nur_von_einem_Administrator()
    {
        var byEditor = await CreateHandler().Handle(new CreateStaffMember(Data(1) with { Sensitive = Sensitive }), default);
        var byAdministrator = await CreateHandler(StaffTestUser.Administrator())
            .Handle(new CreateStaffMember(Data(2, "Keller") with { Sensitive = Sensitive }), default);

        byEditor.IsSuccess.Should().BeTrue();
        byAdministrator.IsSuccess.Should().BeTrue();
        var fromEditor = _repository.All.Single(member => member.Id.Value == byEditor.Value);
        fromEditor.HasGoodConductCertificate.Should().BeFalse();
        fromEditor.SalaryType.Should().BeNull();
        fromEditor.HolidayBalance.Should().BeNull();
        var fromAdministrator = _repository.All.Single(member => member.Id.Value == byAdministrator.Value);
        fromAdministrator.HasGoodConductCertificate.Should().BeTrue();
        fromAdministrator.SalaryType.Should().Be(StaffSalaryTypes.Hourly);
        fromAdministrator.HolidayBalance.Should().Be(12.5m);
    }

    [Fact]
    public async Task Update_durch_Nicht_Administrator_laesst_heikle_Angaben_unveraendert()
    {
        var member = await SeedAsync(Data() with { Sensitive = Sensitive });

        var result = await UpdateHandler().Handle(
            new UpdateStaffMember(
                member.Id.Value,
                member.Version,
                Data(lastName: "Keller") with
                {
                    Sensitive = new StaffSensitiveData { HasGoodConductCertificate = false, SalaryType = StaffSalaryTypes.Monthly, HolidayBalance = 99m },
                }),
            default);

        result.IsSuccess.Should().BeTrue("die übrigen Felder darf der Benutzer ändern");
        member.LastName.Should().Be("Keller");
        member.HasGoodConductCertificate.Should().BeTrue();
        member.SalaryType.Should().Be(StaffSalaryTypes.Hourly);
        member.HolidayBalance.Should().Be(12.5m);
    }

    [Fact]
    public async Task Update_durch_Administrator_aendert_heikle_Angaben_und_laesst_sie_ohne_Angabe_stehen()
    {
        var member = await SeedAsync(Data() with { Sensitive = Sensitive });
        var handler = UpdateHandler(StaffTestUser.Administrator());

        var without = await handler.Handle(new UpdateStaffMember(member.Id.Value, member.Version, Data(lastName: "Keller")), default);
        var afterWithout = member.ToData().Sensitive;
        var changed = await handler.Handle(
            new UpdateStaffMember(
                member.Id.Value,
                member.Version,
                Data(lastName: "Keller") with
                {
                    Sensitive = new StaffSensitiveData { HasGoodConductCertificate = false, SalaryType = 0, HolidayBalance = -3.25m },
                }),
            default);

        without.IsSuccess.Should().BeTrue();
        afterWithout.Should().Be(Sensitive, "ohne heikle Angaben in der Anfrage bleiben sie unverändert");
        changed.IsSuccess.Should().BeTrue();
        member.HasGoodConductCertificate.Should().BeFalse();
        member.SalaryType.Should().BeNull("0 heisst «keine Lohnart»");
        member.HolidayBalance.Should().Be(-3.25m);
    }

    [Fact]
    public async Task Update_meldet_ungueltige_heikle_Angaben_eines_Administrators()
    {
        var member = await SeedAsync(Data());

        var result = await UpdateHandler(StaffTestUser.Administrator()).Handle(
            new UpdateStaffMember(
                member.Id.Value,
                member.Version,
                Data() with { Sensitive = new StaffSensitiveData { SalaryType = -1 } }),
            default);

        RuleOf(result).Should().Be("employee.staff_member.salary_type_invalid");
    }

    // ---- Abacus führt die Personalien (C-033) -----------------------------

    [Fact]
    public async Task Update_lehnt_geaenderte_Personalien_ab_wenn_Abacus_sie_fuehrt()
    {
        var data = Data() with { EmployeeType = AbacusType, City = "Zürich", DateOfBirth = new DateOnly(1990, 5, 17) };
        var member = await SeedAsync(data);

        var name = await UpdateHandler().Handle(new UpdateStaffMember(member.Id.Value, member.Version, data with { LastName = "Keller" }), default);
        var city = await UpdateHandler().Handle(new UpdateStaffMember(member.Id.Value, member.Version, data with { City = "Bern" }), default);
        var birth = await UpdateHandler().Handle(new UpdateStaffMember(member.Id.Value, member.Version, data with { DateOfBirth = null }), default);
        var byAdministrator = await UpdateHandler(StaffTestUser.Administrator()).Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, data with { LastName = "Keller" }), default);

        RuleOf(name).Should().Be(StaffMember.PersonManagedInAbacusRule);
        RuleOf(city).Should().Be(StaffMember.PersonManagedInAbacusRule);
        RuleOf(birth).Should().Be(StaffMember.PersonManagedInAbacusRule);
        RuleOf(byAdministrator).Should().Be(StaffMember.PersonManagedInAbacusRule, "auch ein Administrator ändert Personalien aus Abacus nicht");
        member.LastName.Should().Be("Muster");
        member.City.Should().Be("Zürich");
        member.DateOfBirth.Should().Be(new DateOnly(1990, 5, 17));
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_die_uebrigen_Angaben_auch_wenn_Abacus_die_Personalien_fuehrt()
    {
        var department = Guid.NewGuid();
        var data = Data() with { EmployeeType = AbacusType };
        var member = await SeedAsync(data);

        var result = await UpdateHandler().Handle(
            new UpdateStaffMember(
                member.Id.Value,
                member.Version,
                data with
                {
                    DepartmentId = department,
                    Mobile = "079 000 00 00",
                    Designation = "Chauffeur",
                    Remarks = "Bemerkung",
                    LicenseTypes = [3, 4],
                }),
            default);

        result.IsSuccess.Should().BeTrue("Mobilnummer, Bezeichnung, Bemerkungen und die Unterlisten führt nicht Abacus");
        member.DepartmentId.Should().Be(department);
        member.Mobile.Should().Be("079 000 00 00");
        member.Designation.Should().Be("Chauffeur");
        member.Remarks.Should().Be("Bemerkung");
        member.LicenseTypes.Should().Equal(3, 4);
    }

    [Fact]
    public async Task Update_aendert_Personalien_beim_Typ_dessen_Personalien_hier_gepflegt_werden()
    {
        var member = await SeedAsync(Data());

        var result = await UpdateHandler().Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, Data(lastName: "Keller") with { City = "Bern" }), default);

        result.IsSuccess.Should().BeTrue();
        member.LastName.Should().Be("Keller");
        member.City.Should().Be("Bern");
    }

    [Fact]
    public async Task Create_vergibt_keine_Personalnummer_wenn_Abacus_sie_vergibt()
    {
        await SeedAsync(Data(1204));

        var withoutNumber = await CreateHandler().Handle(
            new CreateStaffMember(Data(0, "Neu") with { EmployeeType = AbacusType }), default);
        var withoutType = await CreateHandler().Handle(
            new CreateStaffMember(Data(0, "Ohne") with { EmployeeType = null }), default);
        var fromAbacus = await CreateHandler().Handle(
            new CreateStaffMember(Data(4711, "Abacus") with { EmployeeType = AbacusType }), default);

        withoutNumber.IsSuccess.Should().BeTrue();
        withoutType.IsSuccess.Should().BeTrue();
        fromAbacus.IsSuccess.Should().BeTrue();
        _repository.All.Single(member => member.Id.Value == withoutNumber.Value).PersonnelNumber
            .Should().Be(0, "die Nummer kommt aus Abacus; die Anwendung vergibt keine");
        _repository.All.Single(member => member.Id.Value == withoutType.Value).PersonnelNumber.Should().Be(0);
        _repository.All.Single(member => member.Id.Value == fromAbacus.Value).PersonnelNumber.Should().Be(4711);
    }

    [Fact]
    public async Task Update_der_Personalnummer_nur_durch_einen_Administrator()
    {
        var data = Data(1204) with { EmployeeType = AbacusType };
        var member = await SeedAsync(data);

        var byEditor = await UpdateHandler().Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, data with { PersonnelNumber = 1300 }), default);
        var numberAfterEditor = member.PersonnelNumber;
        var byAdministrator = await UpdateHandler(StaffTestUser.Administrator()).Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, data with { PersonnelNumber = 1300 }), default);

        RuleOf(byEditor).Should().Be(StaffMember.PersonnelNumberAdministratorOnlyRule);
        numberAfterEditor.Should().Be(1204);
        byAdministrator.IsSuccess.Should().BeTrue();
        member.PersonnelNumber.Should().Be(1300);
    }

    [Fact]
    public async Task Update_laesst_einen_uebernommenen_Mitarbeiter_mit_geteilter_Personalnummer_speichern()
    {
        // Altdaten: Zwei Mitarbeiter führen dieselbe Nummer.
        var data = Data(1204) with { EmployeeType = AbacusType };
        var member = await SeedAsync(data);
        await SeedAsync(Data(1204, "Keller"));

        var result = await UpdateHandler().Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, data with { Mobile = "079 000 00 00" }), default);

        result.IsSuccess.Should().BeTrue("die Nummer hat sich nicht geändert");
        member.Mobile.Should().Be("079 000 00 00");
    }

    [Fact]
    public void Validator_des_Aenderns_prueft_Personalien_nur_wo_sie_hier_gepflegt_werden()
    {
        var validator = new UpdateStaffMemberValidator();
        var legacy = Data(lastName: "") with { EmployeeType = AbacusType, Email = "ungültig" };

        validator.Validate(new UpdateStaffMember(Guid.NewGuid(), 1, legacy)).IsValid
            .Should().BeTrue("Personalien aus Abacus sind schreibgeschützt und werden nicht geprüft");
        validator.Validate(new UpdateStaffMember(Guid.NewGuid(), 1, legacy with { PersonnelNumber = -1 })).IsValid.Should().BeFalse();
        validator.Validate(new UpdateStaffMember(Guid.NewGuid(), 1, legacy with { EmployeeType = StaffPersonRules.LocallyManagedEmployeeType }))
            .IsValid.Should().BeFalse();
    }

    // ---- «Aktiv» nur für Administratoren (C-020) --------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Update_von_Aktiv_durch_Nicht_Administrator_wird_abgelehnt(bool wasActive)
    {
        var member = await SeedAsync(Data(isActive: wasActive));

        var result = await UpdateHandler().Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, Data(lastName: "Keller", isActive: !wasActive)), default);

        RuleOf(result).Should().Be(StaffMember.ActiveAdministratorOnlyRule);
        member.IsActive.Should().Be(wasActive);
        member.LastName.Should().Be("Muster", "bei einem Fehler wird nichts zugewiesen");
    }

    [Fact]
    public async Task Update_durch_Nicht_Administrator_laesst_einen_nicht_aktiven_Mitarbeiter_nicht_aktiv()
    {
        var member = await SeedAsync(Data(isActive: false));

        var result = await UpdateHandler().Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, Data(lastName: "Keller", isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        member.IsActive.Should().BeFalse();
        member.LastName.Should().Be("Keller");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Update_von_Aktiv_durch_Administrator(bool wasActive)
    {
        var member = await SeedAsync(Data(isActive: wasActive));

        var result = await UpdateHandler(StaffTestUser.Administrator()).Handle(
            new UpdateStaffMember(member.Id.Value, member.Version, Data(isActive: !wasActive)), default);

        result.IsSuccess.Should().BeTrue();
        member.IsActive.Should().Be(!wasActive);
    }

    [Fact]
    public async Task Create_durch_Nicht_Administrator_erhaelt_fuer_Aktiv_den_Vorgabewert()
    {
        var byEditor = await CreateHandler().Handle(new CreateStaffMember(Data(1, isActive: false)), default);
        var byAdministrator = await CreateHandler(StaffTestUser.Administrator())
            .Handle(new CreateStaffMember(Data(2, "Keller", isActive: false)), default);

        byEditor.IsSuccess.Should().BeTrue();
        byAdministrator.IsSuccess.Should().BeTrue();
        _repository.All.Single(member => member.Id.Value == byEditor.Value).IsActive
            .Should().Be(StaffMember.IsActiveDefault, "«Aktiv» setzt nur ein Administrator");
        _repository.All.Single(member => member.Id.Value == byAdministrator.Value).IsActive.Should().BeFalse();
    }
}
