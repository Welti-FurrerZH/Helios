using FluentAssertions;
using Helios.Modules.Employee.Application.Agencies;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.Agencies;

public sealed class AgencyHandlerTests
{
    private readonly InMemoryAgencyRepository _repository = new();

    private async Task<Agency> SeedAsync(string name, Guid? departmentId = null, bool isActive = true, string? email = "dispo@temporaer.example")
    {
        var agency = Agency.Create(AgencyId.New(), AgencySamples.Details(name, departmentId, isActive, email));
        await _repository.AddAsync(agency);
        return agency;
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateAgencyHandler(_repository, AgencyTestUser.Reader());

        var result = await handler.Handle(new CreateAgency(AgencySamples.Input()), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Agentur_an_und_gibt_ihre_Id_zurueck()
    {
        var handler = new CreateAgencyHandler(_repository, AgencyTestUser.Editor());

        var result = await handler.Handle(new CreateAgency(AgencySamples.Input(" Temporär AG ", sendTime: "07:15")), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Temporär AG");
        created.ContactName.Should().Be("Frau Muster");
        created.City.Should().Be("Zürich");
        created.CountryId.Should().Be(AgencySamples.Switzerland);
        created.Email.Should().Be("dispo@temporaer.example");
        created.SendTime.Should().Be(new TimeOnly(7, 15));
        created.IsActive.Should().BeTrue();
        created.DepartmentId.Should().Be(AgencySamples.Zurich);
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_ohne_Versandzeit_speichert_keine()
    {
        var handler = new CreateAgencyHandler(_repository, AgencyTestUser.Editor());

        var result = await handler.Handle(new CreateAgency(AgencySamples.Input(sendTime: null)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().SendTime.Should().BeNull();
    }

    [Fact]
    public async Task Create_lehnt_gleichen_Namen_im_selben_Bereich_ab()
    {
        await SeedAsync("Temporär AG");
        var handler = new CreateAgencyHandler(_repository, AgencyTestUser.Editor());

        var result = await handler.Handle(new CreateAgency(AgencySamples.Input(" TEMPORÄR  ag ")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_gleichen_Namen_in_einem_anderen_Bereich()
    {
        await SeedAsync("Temporär AG", AgencySamples.Zurich);
        var handler = new CreateAgencyHandler(_repository, AgencyTestUser.Editor());

        var result = await handler.Handle(new CreateAgency(AgencySamples.Input("Temporär AG", AgencySamples.Basel)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_meldet_eine_Regel_der_Domaene_als_Geschaeftsregel()
    {
        // Der Validator fängt das vor dem Handler ab; der Handler bleibt trotzdem sicher.
        var handler = new CreateAgencyHandler(_repository, AgencyTestUser.Editor());

        var result = await handler.Handle(new CreateAgency(AgencySamples.Input(email: "falsch")), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("employee.agency.email_invalid");
        _repository.All.Should().BeEmpty();
    }

    // ---- Eingabeprüfung --------------------------------------------------

    [Fact]
    public void Validator_nimmt_gueltige_Eingaben_an()
    {
        var validator = new AgencyInputValidator();

        validator.Validate(AgencySamples.Input()).IsValid.Should().BeTrue();
        validator.Validate(AgencySamples.Input(email: null, sendTime: null)).IsValid.Should().BeTrue();
        validator.Validate(AgencySamples.Input(email: "a@x.example; b@x.example", sendTime: "7:05")).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validator_verlangt_Name_und_Bereich()
    {
        var validator = new AgencyInputValidator();

        var result = validator.Validate(AgencySamples.Input(name: " ") with { DepartmentId = null });

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Name", "DepartmentId");
    }

    [Theory]
    [InlineData("25:00")]
    [InlineData("12:60")]
    [InlineData("mittags")]
    [InlineData("12")]
    public void Validator_lehnt_ungueltige_Versandzeit_ab(string sendTime)
    {
        var result = new AgencyInputValidator().Validate(AgencySamples.Input(sendTime: sendTime));

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be("SendTime");
    }

    [Fact]
    public void Validator_lehnt_ungueltige_Empfaenger_leere_Ids_und_zu_lange_Texte_ab()
    {
        var validator = new AgencyInputValidator();

        validator.Validate(AgencySamples.Input(email: "falsch")).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be("Email");
        validator.Validate(AgencySamples.Input() with { CountryId = Guid.Empty }).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be("CountryId");
        validator.Validate(AgencySamples.Input() with { DepartmentId = Guid.Empty }).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be("DepartmentId");
        validator.Validate(AgencySamples.Input() with { City = new string('x', Agency.CityMaxLength + 1) }).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be("City");
    }

    [Fact]
    public void Validator_der_Befehle_meldet_fehlende_Eingaben()
    {
        new CreateAgencyValidator().Validate(new CreateAgency(null!)).IsValid.Should().BeFalse();
        new UpdateAgencyValidator().Validate(new UpdateAgency(Guid.Empty, 0, AgencySamples.Input())).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be("Id");
        new UpdateAgencyValidator().Validate(new UpdateAgency(Guid.NewGuid(), 0, AgencySamples.Input(name: ""))).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be("Data.Name");
        new DeleteAgencyValidator().Validate(new DeleteAgency(Guid.Empty, 0)).IsValid.Should().BeFalse();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_die_Agentur()
    {
        var agency = await SeedAsync("Temporär AG");
        var handler = new UpdateAgencyHandler(_repository, AgencyTestUser.Editor());

        var input = AgencySamples.Input("Personal GmbH", AgencySamples.Basel, "neu@personal.example", null, isActive: false)
            with { City = "Basel" };
        var result = await handler.Handle(new UpdateAgency(agency.Id.Value, agency.Version, input), default);

        result.IsSuccess.Should().BeTrue();
        agency.Name.Should().Be("Personal GmbH");
        agency.City.Should().Be("Basel");
        agency.Email.Should().Be("neu@personal.example");
        agency.SendTime.Should().BeNull();
        agency.IsActive.Should().BeFalse();
        agency.DepartmentId.Should().Be(AgencySamples.Basel);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var agency = await SeedAsync("Temporär AG");
        var handler = new UpdateAgencyHandler(_repository, AgencyTestUser.Reader());

        var result = await handler.Handle(
            new UpdateAgency(agency.Id.Value, agency.Version, AgencySamples.Input("Personal GmbH")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        agency.Name.Should().Be("Temporär AG");
    }

    [Fact]
    public async Task Update_prueft_Version_und_Existenz()
    {
        var agency = await SeedAsync("Temporär AG");
        var handler = new UpdateAgencyHandler(_repository, AgencyTestUser.Editor());

        var stale = await handler.Handle(
            new UpdateAgency(agency.Id.Value, agency.Version + 1, AgencySamples.Input("Personal GmbH")), default);
        var missing = await handler.Handle(new UpdateAgency(Guid.NewGuid(), 0, AgencySamples.Input("Personal GmbH")), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        agency.Name.Should().Be("Temporär AG");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_erlaubt_den_eigenen_Namen_und_lehnt_den_einer_anderen_Agentur_ab()
    {
        var agency = await SeedAsync("Temporär AG");
        await SeedAsync("Personal GmbH");
        var handler = new UpdateAgencyHandler(_repository, AgencyTestUser.Editor());

        var same = await handler.Handle(
            new UpdateAgency(agency.Id.Value, agency.Version, AgencySamples.Input("temporär ag")), default);
        var foreign = await handler.Handle(
            new UpdateAgency(agency.Id.Value, agency.Version, AgencySamples.Input("PERSONAL GMBH")), default);

        same.IsSuccess.Should().BeTrue();
        agency.Name.Should().Be("temporär ag");
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
    }

    [Fact]
    public async Task Update_lehnt_den_Wechsel_in_einen_Bereich_mit_gleichnamiger_Agentur_ab()
    {
        var agency = await SeedAsync("Temporär AG", AgencySamples.Zurich);
        await SeedAsync("Temporär AG", AgencySamples.Basel);
        var handler = new UpdateAgencyHandler(_repository, AgencyTestUser.Editor());

        var result = await handler.Handle(
            new UpdateAgency(agency.Id.Value, agency.Version, AgencySamples.Input("Temporär AG", AgencySamples.Basel)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        agency.DepartmentId.Should().Be(AgencySamples.Zurich);
    }

    [Fact]
    public async Task Update_lehnt_den_Wechsel_des_Bereichs_ab_solange_Mitarbeiter_oder_Fahrzeuge_auf_die_Agentur_verweisen()
    {
        var withEmployees = await SeedAsync("Temporär AG", AgencySamples.Zurich);
        var withVehicle = await SeedAsync("Miet AG", AgencySamples.Zurich);
        _repository.EmployeeUseCounts[withEmployees.Id] = 2;
        _repository.VehicleUseCounts[withVehicle.Id] = 1;
        var handler = new UpdateAgencyHandler(_repository, AgencyTestUser.Editor());

        var employees = await handler.Handle(
            new UpdateAgency(withEmployees.Id.Value, withEmployees.Version, AgencySamples.Input("Temporär AG", AgencySamples.Basel)), default);
        var vehicle = await handler.Handle(
            new UpdateAgency(withVehicle.Id.Value, withVehicle.Version, AgencySamples.Input("Miet AG", AgencySamples.Basel)), default);

        var employeesError = employees.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        employeesError.Code.Should().Be(ErrorCodes.Resource.Conflict);
        employeesError.Message.Should().Contain("2 Agenturmitarbeitern").And.Contain("Bereich");
        vehicle.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().Contain("einem Agenturfahrzeug");
        withEmployees.DepartmentId.Should().Be(AgencySamples.Zurich);
        withVehicle.DepartmentId.Should().Be(AgencySamples.Zurich);
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_im_selben_Bereich_bleibt_trotz_Verweisen_moeglich()
    {
        var agency = await SeedAsync("Temporär AG", AgencySamples.Zurich);
        _repository.EmployeeUseCounts[agency.Id] = 2;
        _repository.VehicleUseCounts[agency.Id] = 1;
        var handler = new UpdateAgencyHandler(_repository, AgencyTestUser.Editor());

        var result = await handler.Handle(
            new UpdateAgency(agency.Id.Value, agency.Version, AgencySamples.Input("Personal GmbH", AgencySamples.Zurich)), default);

        result.IsSuccess.Should().BeTrue();
        agency.Name.Should().Be("Personal GmbH");
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_lehnt_eine_Agentur_mit_Agenturmitarbeitern_oder_Agenturfahrzeugen_ab()
    {
        var agency = await SeedAsync("Temporär AG");
        var handler = new DeleteAgencyHandler(_repository, AgencyTestUser.Editor());

        _repository.EmployeeUseCounts[agency.Id] = 1;
        var byEmployee = await handler.Handle(new DeleteAgency(agency.Id.Value, agency.Version), default);

        _repository.EmployeeUseCounts[agency.Id] = 0;
        _repository.VehicleUseCounts[agency.Id] = 3;
        var byVehicles = await handler.Handle(new DeleteAgency(agency.Id.Value, agency.Version), default);

        _repository.EmployeeUseCounts[agency.Id] = 2;
        var byBoth = await handler.Handle(new DeleteAgency(agency.Id.Value, agency.Version), default);

        var employeeError = byEmployee.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        employeeError.Code.Should().Be(ErrorCodes.Resource.Conflict);
        employeeError.Message.Should().Contain("einem Agenturmitarbeiter").And.NotContain("Agenturfahrzeugen zugeordnet");
        byVehicles.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().Contain("3 Agenturfahrzeugen");
        byBoth.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().Contain("2 Agenturmitarbeitern und 3 Agenturfahrzeugen");
        _repository.All.Should().ContainSingle();
        _repository.Removed.Should().BeEmpty();

        // Verweist niemand mehr auf die Agentur, ist sie frei.
        _repository.EmployeeUseCounts[agency.Id] = 0;
        _repository.VehicleUseCounts[agency.Id] = 0;
        (await handler.Handle(new DeleteAgency(agency.Id.Value, agency.Version), default)).IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_entfernt_die_Agentur()
    {
        var agency = await SeedAsync("Temporär AG");
        var handler = new DeleteAgencyHandler(_repository, AgencyTestUser.Editor());

        var result = await handler.Handle(new DeleteAgency(agency.Id.Value, agency.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(agency);
    }

    [Fact]
    public async Task Delete_verlangt_das_Loeschrecht()
    {
        var agency = await SeedAsync("Temporär AG");
        var onlyEdit = new AgencyTestUser(AgencyPermissions.View, AgencyPermissions.Edit);
        var handler = new DeleteAgencyHandler(_repository, onlyEdit);

        var result = await handler.Handle(new DeleteAgency(agency.Id.Value, agency.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_prueft_Version_und_Existenz()
    {
        var agency = await SeedAsync("Temporär AG");
        var handler = new DeleteAgencyHandler(_repository, AgencyTestUser.Editor());

        var stale = await handler.Handle(new DeleteAgency(agency.Id.Value, agency.Version + 1), default);
        var missing = await handler.Handle(new DeleteAgency(Guid.NewGuid(), 0), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().ContainSingle();
    }

    // ---- Lesen -----------------------------------------------------------

    [Fact]
    public async Task List_verlangt_das_Leserecht()
    {
        await SeedAsync("Temporär AG");
        var handler = new ListAgenciesHandler(_repository, AgencyTestUser.SignedInOnly());

        var result = await handler.Handle(new ListAgencies(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_liefert_alle_Agenturen_nach_Name_auch_nicht_aktive()
    {
        await SeedAsync("Zeitwerk");
        await SeedAsync("adecco", isActive: false);
        await SeedAsync("Manpower", AgencySamples.Basel);
        var handler = new ListAgenciesHandler(_repository, AgencyTestUser.Reader());

        var all = await handler.Handle(new ListAgencies(), default);
        var basel = await handler.Handle(new ListAgencies(AgencySamples.Basel), default);

        all.Value.Select(agency => agency.Name).Should().Equal("adecco", "Manpower", "Zeitwerk");
        all.Value[0].IsActive.Should().BeFalse();
        basel.Value.Select(agency => agency.Name).Should().Equal("Manpower");
    }

    [Fact]
    public async Task Get_liefert_die_Agentur_mit_Versandzeit_als_Text()
    {
        var agency = await SeedAsync("Temporär AG");
        var handler = new GetAgencyHandler(_repository, AgencyTestUser.Reader());

        var found = await handler.Handle(new GetAgency(agency.Id.Value), default);
        var missing = await handler.Handle(new GetAgency(Guid.NewGuid()), default);
        var forbidden = await new GetAgencyHandler(_repository, AgencyTestUser.SignedInOnly())
            .Handle(new GetAgency(agency.Id.Value), default);

        found.Value.Name.Should().Be("Temporär AG");
        found.Value.SendTime.Should().Be("15:30");
        found.Value.MailText.Should().Be("Guten Tag\nAnbei die Bestellung.");
        found.Value.Version.Should().Be(agency.Version);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Auswahlliste und Kontakt für andere Masken ----------------------

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung()
    {
        await SeedAsync("Temporär AG");

        var signedIn = await new ListAgencyOptionsHandler(_repository, AgencyTestUser.SignedInOnly())
            .Handle(new ListAgencyOptions(), default);
        var anonymous = await new ListAgencyOptionsHandler(_repository, AgencyTestUser.Anonymous())
            .Handle(new ListAgencyOptions(), default);

        signedIn.Value.Should().ContainSingle();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_liefern_aktive_Agenturen_des_Bereichs_nach_Name()
    {
        await SeedAsync("Zeitwerk");
        await SeedAsync("Adecco", isActive: false);
        await SeedAsync("Manpower", AgencySamples.Basel);
        var withoutMail = await SeedAsync("Bauhelfer", email: null);
        var handler = new ListAgencyOptionsHandler(_repository, AgencyTestUser.SignedInOnly());

        var active = await handler.Handle(new ListAgencyOptions(AgencySamples.Zurich), default);
        var all = await handler.Handle(new ListAgencyOptions(AgencySamples.Zurich, IncludeInactive: true), default);
        var everyDepartment = await handler.Handle(new ListAgencyOptions(), default);

        active.Value.Select(option => option.Name).Should().Equal("Bauhelfer", "Zeitwerk");
        all.Value.Select(option => option.Name).Should().Equal("Adecco", "Bauhelfer", "Zeitwerk");
        everyDepartment.Value.Select(option => option.Name).Should().Equal("Bauhelfer", "Manpower", "Zeitwerk");

        var option = active.Value[0];
        option.Id.Should().Be(withoutMail.Id.Value);
        option.DepartmentId.Should().Be(AgencySamples.Zurich);
        option.SendTime.Should().Be("15:30");
        option.CanReceiveOrders.Should().BeFalse();
        active.Value[1].CanReceiveOrders.Should().BeTrue();
    }

    [Fact]
    public async Task Contact_liefert_Anschrift_und_Empfaenger_und_verlangt_nur_eine_Anmeldung()
    {
        var agency = Agency.Create(
            AgencyId.New(),
            AgencySamples.Details(email: "a@x.example; b@x.example", isActive: false) with { Street = null },
            legacyId: 4);
        await _repository.AddAsync(agency);

        var contact = await new GetAgencyContactHandler(_repository, AgencyTestUser.SignedInOnly())
            .Handle(new GetAgencyContact(agency.Id.Value), default);
        var missing = await new GetAgencyContactHandler(_repository, AgencyTestUser.SignedInOnly())
            .Handle(new GetAgencyContact(Guid.NewGuid()), default);
        var anonymous = await new GetAgencyContactHandler(_repository, AgencyTestUser.Anonymous())
            .Handle(new GetAgencyContact(agency.Id.Value), default);

        contact.Value.AddressLines.Should().Equal("Temporär AG", "Frau Muster", "8000 Zürich");
        contact.Value.Recipients.Should().Equal("a@x.example", "b@x.example");
        contact.Value.Phone.Should().Be("044 111 11 11");
        contact.Value.Fax.Should().Be("044 111 11 12");
        contact.Value.MailText.Should().Be("Guten Tag\nAnbei die Bestellung.");
        contact.Value.SendTime.Should().Be("15:30");
        contact.Value.IsActive.Should().BeFalse();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }
}
