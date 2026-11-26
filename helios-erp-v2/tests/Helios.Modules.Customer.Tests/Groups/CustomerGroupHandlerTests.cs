using FluentAssertions;
using Helios.Modules.Customer.Application.Groups;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Customer.Tests.Groups;

public sealed class CustomerGroupHandlerTests
{
    private static readonly Guid Removals = Guid.NewGuid();
    private static readonly Guid Storage = Guid.NewGuid();

    private readonly InMemoryCustomerGroupRepository _repository = new();

    private async Task<CustomerGroup> SeedAsync(string name, string grade = "", Guid? departmentId = null, int typeNumber = 0, int? legacyId = null)
    {
        var group = CustomerGroup.Create(CustomerGroupId.New(), name, typeNumber, grade, departmentId, legacyId);
        await _repository.AddAsync(group);
        return group;
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateCustomerGroupHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new CreateCustomerGroup("Privatkunden", 0, "1", null), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Gruppe_an_und_gibt_ihre_Id_zurueck()
    {
        var handler = new CreateCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new CreateCustomerGroup(" Privatkunden ", 2, " 1 ", Removals), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Privatkunden");
        created.TypeNumber.Should().Be(2);
        created.Grade.Should().Be("1");
        created.DepartmentId.Should().Be(Removals);
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_lehnt_gleichen_Namen_ohne_Ruecksicht_auf_Schreibweise_ab()
    {
        await SeedAsync("Privatkunden", departmentId: Removals);
        var handler = new CreateCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new CreateCustomerGroup("  PRIVATKUNDEN ", 0, null, Storage), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_dieselbe_Prioritaet_mehrfach()
    {
        await SeedAsync("Privatkunden", "1");
        var handler = new CreateCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new CreateCustomerGroup("Firmenkunden", 0, "1", null), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new CreateCustomerGroup("Privatkunden", 0, new string('1', CustomerGroup.GradeMaxLength + 1), null), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("customer.group.grade_too_long");
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var group = await SeedAsync("Privatkunden", "1");
        var handler = new UpdateCustomerGroupHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(
            new UpdateCustomerGroup(group.Id.Value, group.Version, "Firmenkunden", 0, "2", null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        group.Name.Should().Be("Privatkunden");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_Gruppe()
    {
        var group = await SeedAsync("Privatkunden", "1", Removals, typeNumber: 4);
        var handler = new UpdateCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomerGroup(group.Id.Value, group.Version, "Firmenkunden", 4, "2", Storage), default);

        result.IsSuccess.Should().BeTrue();
        group.Name.Should().Be("Firmenkunden");
        group.TypeNumber.Should().Be(4);
        group.Grade.Should().Be("2");
        group.DepartmentId.Should().Be(Storage);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var group = await SeedAsync("Privatkunden", "1");
        var handler = new UpdateCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomerGroup(group.Id.Value, group.Version + 5, "Firmenkunden", 0, "2", null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        group.Name.Should().Be("Privatkunden", "die Gruppe bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_unbekannter_Gruppe_meldet_nicht_gefunden()
    {
        var handler = new UpdateCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new UpdateCustomerGroup(Guid.NewGuid(), 0, "Privatkunden", 0, null, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_darf_den_eigenen_Namen_behalten_aber_keinen_fremden_uebernehmen()
    {
        var privateCustomers = await SeedAsync("Privatkunden");
        await SeedAsync("Firmenkunden");
        var handler = new UpdateCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var same = await handler.Handle(
            new UpdateCustomerGroup(privateCustomers.Id.Value, privateCustomers.Version, "privatkunden", 0, "1", null), default);
        var foreign = await handler.Handle(
            new UpdateCustomerGroup(privateCustomers.Id.Value, privateCustomers.Version, "FIRMENKUNDEN", 0, "1", null), default);

        same.IsSuccess.Should().BeTrue();
        privateCustomers.Name.Should().Be("privatkunden");
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
    }

    [Fact]
    public async Task Update_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var group = await SeedAsync("Privatkunden");
        var handler = new UpdateCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomerGroup(group.Id.Value, group.Version, new string('x', CustomerGroup.NameMaxLength + 1), 0, null, null), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("customer.group.name_too_long");
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_die_Gruppe()
    {
        var group = await SeedAsync("Privatkunden");
        var handler = new DeleteCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteCustomerGroup(group.Id.Value, group.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(group);
    }

    [Fact]
    public async Task Delete_braucht_das_Loeschrecht()
    {
        var group = await SeedAsync("Privatkunden");
        var onlyEdit = new FakeCurrentUser(CustomerGroupPermissions.View, CustomerGroupPermissions.Edit);
        var handler = new DeleteCustomerGroupHandler(_repository, onlyEdit);

        var result = await handler.Handle(new DeleteCustomerGroup(group.Id.Value, group.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_prueft_Version_und_Existenz()
    {
        var group = await SeedAsync("Privatkunden");
        var handler = new DeleteCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var stale = await handler.Handle(new DeleteCustomerGroup(group.Id.Value, group.Version + 1), default);
        var missing = await handler.Handle(new DeleteCustomerGroup(Guid.NewGuid(), 0), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_wird_abgelehnt_solange_Kunden_der_Gruppe_zugeordnet_sind()
    {
        var group = await SeedAsync("Privatkunden");
        _repository.UseCounts[group.Id] = 3;
        var handler = new DeleteCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteCustomerGroup(group.Id.Value, group.Version), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        error.Message.Should().Be(
            "Die Kundengruppe ist noch 3 Kunden zugeordnet und kann nicht gelöscht werden. "
            + "Bitte zuerst in der Maske «Kunde» eine andere Gruppe zuweisen.");
        _repository.All.Should().ContainSingle().Which.Should().BeSameAs(group);
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_nennt_einen_einzelnen_Kunden_in_der_Einzahl()
    {
        var group = await SeedAsync("Privatkunden");
        _repository.UseCounts[group.Id] = 1;
        var handler = new DeleteCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteCustomerGroup(group.Id.Value, group.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().StartWith("Die Kundengruppe ist noch einem Kunden zugeordnet");
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_zaehlt_nur_Kunden_der_eigenen_Gruppe_und_ist_nach_dem_Umhaengen_moeglich()
    {
        var group = await SeedAsync("Privatkunden");
        var other = await SeedAsync("Firmenkunden");
        _repository.UseCounts[other.Id] = 2;
        _repository.UseCounts[group.Id] = 1;
        var handler = new DeleteCustomerGroupHandler(_repository, FakeCurrentUser.Editor());

        var blocked = await handler.Handle(new DeleteCustomerGroup(group.Id.Value, group.Version), default);
        _repository.UseCounts[group.Id] = 0;
        var freed = await handler.Handle(new DeleteCustomerGroup(group.Id.Value, group.Version), default);

        blocked.IsFailed.Should().BeTrue();
        freed.IsSuccess.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(group);
        _repository.All.Should().ContainSingle().Which.Should().BeSameAs(other);
    }

    [Fact]
    public async Task Delete_prueft_Recht_und_Version_vor_der_Verwendung()
    {
        var group = await SeedAsync("Privatkunden");
        _repository.UseCounts[group.Id] = 4;

        var forbidden = await new DeleteCustomerGroupHandler(_repository, FakeCurrentUser.Reader())
            .Handle(new DeleteCustomerGroup(group.Id.Value, group.Version), default);
        var stale = await new DeleteCustomerGroupHandler(_repository, FakeCurrentUser.Editor())
            .Handle(new DeleteCustomerGroup(group.Id.Value, group.Version + 1), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().NotContain("zugeordnet");
    }

    [Fact]
    public async Task Nach_dem_Loeschen_ist_der_Name_wieder_frei()
    {
        var group = await SeedAsync("Privatkunden");
        await new DeleteCustomerGroupHandler(_repository, FakeCurrentUser.Editor())
            .Handle(new DeleteCustomerGroup(group.Id.Value, group.Version), default);

        var result = await new CreateCustomerGroupHandler(_repository, FakeCurrentUser.Editor())
            .Handle(new CreateCustomerGroup("Privatkunden", 0, null, null), default);

        result.IsSuccess.Should().BeTrue();
    }

    // ---- Lesen -----------------------------------------------------------

    [Fact]
    public async Task List_sortiert_nach_Prioritaet_als_Text_dann_Name()
    {
        await SeedAsync("Zentrale", "2");
        await SeedAsync("privatkunden", "10");
        await SeedAsync("Firmenkunden", "10");
        await SeedAsync("Ohne Priorität");
        var handler = new ListCustomerGroupsHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new ListCustomerGroups(), default);

        result.IsSuccess.Should().BeTrue();
        // Die Priorität ist ein Text: «10» steht vor «2», leer zuerst (wie im Altsystem).
        result.Value.Select(group => group.Name).Should().Equal("Ohne Priorität", "Firmenkunden", "privatkunden", "Zentrale");
    }

    [Fact]
    public async Task Abfragen_der_Maske_brauchen_Leserecht()
    {
        var group = await SeedAsync("Privatkunden");
        var nobody = new FakeCurrentUser();

        var list = await new ListCustomerGroupsHandler(_repository, nobody).Handle(new ListCustomerGroups(), default);
        var get = await new GetCustomerGroupHandler(_repository, nobody).Handle(new GetCustomerGroup(group.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        get.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_liefert_Gruppe_oder_nicht_gefunden()
    {
        var group = await SeedAsync("Privatkunden", "1", Removals, typeNumber: 3);
        var handler = new GetCustomerGroupHandler(_repository, FakeCurrentUser.Reader());

        var found = await handler.Handle(new GetCustomerGroup(group.Id.Value), default);
        var missing = await handler.Handle(new GetCustomerGroup(Guid.NewGuid()), default);

        found.Value.Should().Be(new CustomerGroupDto(group.Id.Value, "Privatkunden", 3, "1", Removals, group.Version));
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Auswahlliste für andere Masken -----------------------------------

    [Fact]
    public async Task Options_verlangt_nur_eine_Anmeldung()
    {
        var group = await SeedAsync("Privatkunden", "1", Removals, typeNumber: 3, legacyId: 12);
        var withoutRights = new FakeCurrentUser();

        var result = await new ListCustomerGroupOptionsHandler(_repository, withoutRights)
            .Handle(new ListCustomerGroupOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Should().Be(
            new CustomerGroupOptionDto(group.Id.Value, "Privatkunden", 3, "1", Removals, 12));
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_wird_abgelehnt()
    {
        await SeedAsync("Privatkunden");

        var result = await new ListCustomerGroupOptionsHandler(_repository, FakeCurrentUser.Anonymous())
            .Handle(new ListCustomerGroupOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_filtert_nach_Bereich_und_sortiert_wie_die_Liste()
    {
        await SeedAsync("Zentrale", "2", Removals);
        await SeedAsync("Firmenkunden", "1", Removals);
        await SeedAsync("Lagerkunden", "1", Storage);
        await SeedAsync("Ohne Bereich", "1");
        var handler = new ListCustomerGroupOptionsHandler(_repository, FakeCurrentUser.Reader());

        var all = await handler.Handle(new ListCustomerGroupOptions(), default);
        var removals = await handler.Handle(new ListCustomerGroupOptions(Removals), default);

        all.Value.Should().HaveCount(4);
        removals.Value.Select(group => group.Name).Should().Equal("Firmenkunden", "Zentrale");
    }

    // ---- Eingabeprüfung --------------------------------------------------

    [Fact]
    public void Validator_verlangt_Namen_und_begrenzt_die_Angaben()
    {
        var create = new CreateCustomerGroupValidator();
        create.Validate(new CreateCustomerGroup("Privatkunden", 0, null, null)).IsValid.Should().BeTrue();
        create.Validate(new CreateCustomerGroup("Privatkunden", 3, "12345", Removals)).IsValid.Should().BeTrue();
        create.Validate(new CreateCustomerGroup("", 0, null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateCustomerGroup("   ", 0, null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateCustomerGroup(new string('x', CustomerGroup.NameMaxLength + 1), 0, null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateCustomerGroup("Privatkunden", -1, null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateCustomerGroup("Privatkunden", 0, "123456", null)).IsValid.Should().BeFalse();
        create.Validate(new CreateCustomerGroup("Privatkunden", 0, null, Guid.Empty)).IsValid.Should().BeFalse();

        var update = new UpdateCustomerGroupValidator();
        update.Validate(new UpdateCustomerGroup(Guid.NewGuid(), 1, "Privatkunden", 0, null, null)).IsValid.Should().BeTrue();
        update.Validate(new UpdateCustomerGroup(Guid.Empty, 1, "Privatkunden", 0, null, null)).IsValid.Should().BeFalse();
        update.Validate(new UpdateCustomerGroup(Guid.NewGuid(), 1, "", 0, null, null)).IsValid.Should().BeFalse();
        update.Validate(new UpdateCustomerGroup(Guid.NewGuid(), 1, "Privatkunden", -1, null, null)).IsValid.Should().BeFalse();
        update.Validate(new UpdateCustomerGroup(Guid.NewGuid(), 1, "Privatkunden", 0, "123456", null)).IsValid.Should().BeFalse();
        update.Validate(new UpdateCustomerGroup(Guid.NewGuid(), 1, "Privatkunden", 0, null, Guid.Empty)).IsValid.Should().BeFalse();

        var delete = new DeleteCustomerGroupValidator();
        delete.Validate(new DeleteCustomerGroup(Guid.NewGuid(), 1)).IsValid.Should().BeTrue();
        delete.Validate(new DeleteCustomerGroup(Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_meldet_fehlenden_Namen_beim_Feld_Name()
    {
        var failure = new CreateCustomerGroupValidator().Validate(new CreateCustomerGroup("", 0, null, null)).Errors
            .Should().ContainSingle().Subject;

        failure.PropertyName.Should().Be("Name");
        failure.ErrorMessage.Should().Be("Der Name ist erforderlich.");
    }
}
