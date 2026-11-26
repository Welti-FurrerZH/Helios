using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Memberships;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Memberships;

/// <summary>
/// Die Welt dieser Tests: die eigene Firma mit den Rollen «Disposition» und «Lager», eine
/// fremde Firma mit der Rolle «Leitung» und der angemeldete Benutzer «a.admin», der in der
/// eigenen Firma mit der Rolle «Disposition» arbeitet.
/// </summary>
public sealed class MembershipHandlerTests
{
    private const string TooLongPrinterRule = "systemadmin.membership.printer2_too_long";

    private static readonly string TooLongPrinter = new('x', Membership.PrinterMaxLength + 1);

    private readonly TenantId _company = TenantId.New();
    private readonly TenantId _otherCompany = TenantId.New();
    private readonly InMemoryMembershipAdminRepository _repository;
    private readonly Role _disposition;
    private readonly Role _warehouse;
    private readonly Role _foreignRole;
    private readonly User _self;
    private readonly Membership _ownMembership;

    public MembershipHandlerTests()
    {
        _repository = new InMemoryMembershipAdminRepository(_company);
        _disposition = AddRole("Disposition", _company);
        _warehouse = AddRole("Lager", _company);
        _foreignRole = AddRole("Leitung", _otherCompany);
        _self = AddUser("a.admin", "Anna", "Admin");
        _ownMembership = AddMembership(_self, _disposition);
    }

    // ---- Hilfen ----------------------------------------------------------

    private Role AddRole(string name, TenantId company)
    {
        var role = Role.Create(RoleId.New(), name, description: null);
        role.SetTenant(company);
        _repository.Roles.Add(role);
        return role;
    }

    private User AddUser(string userName, string? firstName = null, string? lastName = null)
    {
        var user = User.Create(UserId.New(), userName, firstName, lastName, email: null);
        _repository.Users.Add(user);
        return user;
    }

    private Membership AddMembership(User user, Role role, bool isAdministrator = false, TenantId? company = null)
    {
        var membership = Membership.Create(MembershipId.New(), user.Id, role.Id, isAdministrator, legacyId: null, "Rot", "Blau", "Rechnung");
        membership.SetTenant(company ?? _company);
        _repository.Memberships.Add(membership);
        return membership;
    }

    private Department AddDepartment(int number, string abbreviation, string name, TenantId? company = null)
    {
        var department = Department.Create(DepartmentId.New(), new DepartmentSettings(number, abbreviation, name));
        department.SetTenant(company ?? _company);
        _repository.Departments.Add(department);
        return department;
    }

    /// <summary>Der angemeldete Benutzer «a.admin» in der eigenen Firma mit den genannten Berechtigungen.</summary>
    private MembershipTestUser Caller(params string[] permissions) => new(_company, _self.Id, permissions);

    /// <summary>Darf ansehen, ändern und löschen, trägt aber das Kennzeichen «Administrator» nicht.</summary>
    private MembershipTestUser Editor() =>
        Caller(
            SystemAdminPermissions.Memberships.View,
            SystemAdminPermissions.Memberships.Edit,
            SystemAdminPermissions.Memberships.Delete);

    /// <summary>Wie <see cref="Editor"/>, zusätzlich mit dem Kennzeichen «Administrator».</summary>
    private MembershipTestUser Administrator() =>
        Caller(
            SystemAdminPermissions.Memberships.View,
            SystemAdminPermissions.Memberships.Edit,
            SystemAdminPermissions.Memberships.Delete,
            SystemAdminPermissions.Administrator);

    private CreateMembershipHandler CreateHandler(ICurrentUser user) => new(_repository, user);

    private UpdateMembershipHandler UpdateHandler(ICurrentUser user) => new(_repository, user);

    private DeleteMembershipHandler DeleteHandler(ICurrentUser user) => new(_repository, user);

    private static CreateMembership CreateCommand(User user, Role role, bool isAdministrator = false) =>
        new(user.Id.Value, role.Id.Value, isAdministrator, " HP 1 ", null, "Kyocera");

    private static UpdateMembership UpdateCommand(
        Membership membership,
        Role role,
        bool isAdministrator,
        string? printer1 = "Rot",
        string? printer2 = "Blau",
        string? printer3 = "Rechnung") =>
        new(membership.Id.Value, membership.Version, role.Id.Value, isAdministrator, printer1, printer2, printer3);

    private static void ShouldRequireAdministrator(FluentResults.IResultBase result) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(SystemAdminPermissions.Administrator);

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task Abfragen_brauchen_Leserecht()
    {
        var withoutView = Caller(SystemAdminPermissions.Memberships.Edit, SystemAdminPermissions.Memberships.Delete);

        var list = await new ListMembershipsHandler(_repository, withoutView).Handle(new ListMemberships(), default);
        var single = await new GetMembershipHandler(_repository, withoutView).Handle(new GetMembership(_ownMembership.Id.Value), default);
        var lookups = await new GetMembershipLookupsHandler(_repository, withoutView).Handle(new GetMembershipLookups(), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(SystemAdminPermissions.Memberships.View);
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        lookups.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ohne_Firma_der_Anfrage_wird_alles_abgelehnt()
    {
        var withoutCompany = new MembershipTestUser(
            null,
            _self.Id,
            SystemAdminPermissions.Memberships.View,
            SystemAdminPermissions.Memberships.Edit,
            SystemAdminPermissions.Memberships.Delete);
        var newcomer = AddUser("n.neu");

        var list = await new ListMembershipsHandler(_repository, withoutCompany).Handle(new ListMemberships(), default);
        var create = await CreateHandler(withoutCompany).Handle(CreateCommand(newcomer, _disposition), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        create.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Memberships.Should().ContainSingle("nur die eigene Zuordnung der Testwelt");
    }

    [Fact]
    public async Task List_sortiert_nach_Rolle_und_Anmeldename_und_liefert_die_Namen()
    {
        var zora = AddUser("z.zeller", "Zora", "Zeller");
        var bruno = AddUser("b.berger");
        bruno.Lock();
        AddMembership(zora, _warehouse, isAdministrator: true);
        AddMembership(bruno, _warehouse);
        var handler = new ListMembershipsHandler(_repository, Editor());

        var result = await handler.Handle(new ListMemberships(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(row => row.UserName).Should().Equal("a.admin", "b.berger", "z.zeller");
        result.Value.Select(row => row.RoleName).Should().Equal("Disposition", "Lager", "Lager");

        var own = result.Value[0];
        own.DisplayName.Should().Be("Anna Admin");
        own.IsOwn.Should().BeTrue();
        own.Printer1.Should().Be("Rot");
        own.Printer2.Should().Be("Blau");
        own.Printer3.Should().Be("Rechnung");
        own.RoleId.Should().Be(_disposition.Id.Value);
        own.UserId.Should().Be(_self.Id.Value);

        var locked = result.Value[1];
        locked.DisplayName.Should().Be("b.berger", "ohne Vor- und Nachname gilt der Anmeldename");
        locked.IsUserLocked.Should().BeTrue();
        locked.IsOwn.Should().BeFalse();
        locked.IsAdministrator.Should().BeFalse();

        result.Value[2].IsAdministrator.Should().BeTrue();
        result.Value[2].IsUserLocked.Should().BeFalse();
    }

    [Fact]
    public async Task List_zeigt_weder_Zuordnungen_anderer_Firmen_noch_geloeschte()
    {
        var stranger = AddUser("f.fremd");
        AddMembership(stranger, _foreignRole, company: _otherCompany);
        var former = AddUser("e.ehemalig");
        var removed = AddMembership(former, _warehouse);
        _repository.Remove(removed);
        var handler = new ListMembershipsHandler(_repository, Editor());

        var result = await handler.Handle(new ListMemberships(), default);

        result.Value.Should().ContainSingle().Which.UserName.Should().Be("a.admin");
    }

    [Fact]
    public async Task List_zeigt_die_Zuordnung_eines_geloeschten_Benutzers_mit_Kennzeichen()
    {
        var gone = AddUser("g.gegangen");
        AddMembership(gone, _warehouse);
        gone.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");
        var handler = new ListMembershipsHandler(_repository, Editor());

        var result = await handler.Handle(new ListMemberships(), default);

        var row = result.Value.Should().ContainSingle(entry => entry.UserName == "g.gegangen").Subject;
        row.IsUserDeleted.Should().BeTrue();
        result.Value.Single(entry => entry.UserName == "a.admin").IsUserDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Get_liefert_die_Zuordnung_der_eigenen_Firma_oder_nicht_gefunden()
    {
        var stranger = AddUser("f.fremd");
        var foreign = AddMembership(stranger, _foreignRole, company: _otherCompany);
        var handler = new GetMembershipHandler(_repository, Editor());

        var found = await handler.Handle(new GetMembership(_ownMembership.Id.Value), default);
        var unknown = await handler.Handle(new GetMembership(Guid.NewGuid()), default);
        var otherCompany = await handler.Handle(new GetMembership(foreign.Id.Value), default);

        found.Value.UserName.Should().Be("a.admin");
        found.Value.RoleName.Should().Be("Disposition");
        found.Value.IsOwn.Should().BeTrue();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        otherCompany.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Lookups_liefern_die_Rollen_der_Firma_und_die_Benutzer_ohne_jede_Zuordnung()
    {
        var free = AddUser("z.frei", "Zeno", "Frei");
        var lockedFree = AddUser("b.gesperrt");
        lockedFree.Lock();
        var stranger = AddUser("f.fremd");
        AddMembership(stranger, _foreignRole, company: _otherCompany);
        var deleted = AddUser("g.geloescht");
        deleted.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");
        var former = AddUser("e.ehemalig");
        _repository.Remove(AddMembership(former, _warehouse));
        var oldRole = AddRole("Archiv", _company);
        oldRole.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");
        var handler = new GetMembershipLookupsHandler(_repository, Editor());

        var result = await handler.Handle(new GetMembershipLookups(), default);

        result.IsSuccess.Should().BeTrue();
        // Zuordenbar ist, wer nicht gelöscht ist und in keiner Firma eine Zuordnung hat.
        result.Value.AssignableUsers.Select(user => user.UserName).Should().Equal("b.gesperrt", "e.ehemalig", "z.frei");
        result.Value.AssignableUsers[0].IsLocked.Should().BeTrue();
        result.Value.AssignableUsers[2].DisplayName.Should().Be("Zeno Frei");
        result.Value.AssignableUsers[2].Id.Should().Be(free.Id.Value);
        result.Value.Roles.Select(role => role.Name).Should().Equal("Disposition", "Lager");
        result.Value.Roles[1].Id.Should().Be(_warehouse.Id.Value);
    }

    [Fact]
    public async Task Lookups_ohne_Aenderungsrecht_nennen_keine_Benutzer()
    {
        AddUser("z.frei");
        var reader = Caller(SystemAdminPermissions.Memberships.View);

        var result = await new GetMembershipLookupsHandler(_repository, reader).Handle(new GetMembershipLookups(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.AssignableUsers.Should().BeEmpty();
        result.Value.Roles.Should().HaveCount(2);
    }

    // ---- Zuordnen --------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var newcomer = AddUser("n.neu");
        var reader = Caller(
            SystemAdminPermissions.Memberships.View,
            SystemAdminPermissions.Memberships.Delete,
            SystemAdminPermissions.Administrator);

        var result = await CreateHandler(reader).Handle(CreateCommand(newcomer, _disposition), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(SystemAdminPermissions.Memberships.Edit);
        _repository.Memberships.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_ordnet_den_Benutzer_der_eigenen_Firma_zu()
    {
        var newcomer = AddUser("n.neu");

        var result = await CreateHandler(Editor()).Handle(CreateCommand(newcomer, _warehouse), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.Active.Should().ContainSingle(membership => membership.UserId == newcomer.Id).Subject;
        created.Id.Value.Should().Be(result.Value);
        created.TenantId.Should().Be(_company.Value);
        created.RoleId.Should().Be(_warehouse.Id);
        created.IsAdministrator.Should().BeFalse();
        created.Printer1.Should().Be("HP 1");
        created.Printer2.Should().BeEmpty();
        created.Printer3.Should().Be("Kyocera");
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_und_geloeschte_Benutzer_ab()
    {
        var deleted = AddUser("g.geloescht");
        deleted.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");
        var handler = CreateHandler(Editor());

        var unknown = await handler.Handle(
            new CreateMembership(Guid.NewGuid(), _disposition.Id.Value, false, null, null, null), default);
        var gone = await handler.Handle(CreateCommand(deleted, _disposition), default);
        var empty = await handler.Handle(
            new CreateMembership(Guid.Empty, _disposition.Id.Value, false, null, null, null), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(CreateMembership.UserId));
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(CreateMembership.UserId));
        empty.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(CreateMembership.UserId));
        _repository.Memberships.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_lehnt_eine_zweite_Zuordnung_desselben_Benutzers_ab()
    {
        var colleague = AddUser("k.kollege");
        AddMembership(colleague, _disposition);

        var result = await CreateHandler(Editor()).Handle(CreateCommand(colleague, _warehouse), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        error.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        error.Message.Should().Contain("bereits zugeordnet");
        _repository.Active.Should().ContainSingle(membership => membership.UserId == colleague.Id)
            .Which.RoleId.Should().Be(_disposition.Id);
    }

    [Fact]
    public async Task Create_lehnt_einen_Benutzer_ab_der_einer_anderen_Firma_angehoert()
    {
        var stranger = AddUser("f.fremd");
        AddMembership(stranger, _foreignRole, company: _otherCompany);

        var asEditor = await CreateHandler(Editor()).Handle(CreateCommand(stranger, _disposition), default);
        var asAdministrator = await CreateHandler(Administrator()).Handle(CreateCommand(stranger, _disposition), default);

        asEditor.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Contain("anderen Firma");
        asAdministrator.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>(
            "auch ein Administrator dieser Firma darf kein Konto einer anderen Firma übernehmen");
        _repository.Active.Should().NotContain(membership => membership.UserId == stranger.Id);
    }

    [Fact]
    public async Task Create_erlaubt_einen_Benutzer_dessen_Zuordnung_in_einer_anderen_Firma_geloescht_ist()
    {
        var mover = AddUser("w.wechsel");
        var former = AddMembership(mover, _foreignRole, company: _otherCompany);
        former.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");

        var result = await CreateHandler(Editor()).Handle(CreateCommand(mover, _disposition), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Active.Should().ContainSingle(membership => membership.UserId == mover.Id);
    }

    [Fact]
    public async Task Create_lehnt_die_Rolle_einer_anderen_Firma_und_eine_geloeschte_Rolle_ab()
    {
        var newcomer = AddUser("n.neu");
        var oldRole = AddRole("Archiv", _company);
        oldRole.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");
        var handler = CreateHandler(Editor());

        var foreign = await handler.Handle(CreateCommand(newcomer, _foreignRole), default);
        var deleted = await handler.Handle(CreateCommand(newcomer, oldRole), default);
        var unknown = await handler.Handle(
            new CreateMembership(newcomer.Id.Value, Guid.NewGuid(), false, null, null, null), default);
        var empty = await handler.Handle(
            new CreateMembership(newcomer.Id.Value, Guid.Empty, false, null, null, null), default);

        foreach (var result in new[] { foreign, deleted, unknown, empty })
        {
            result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
                .Which.PropertyName.Should().Be(nameof(CreateMembership.RoleId));
        }

        _repository.Active.Should().NotContain(membership => membership.UserId == newcomer.Id);
    }

    [Fact]
    public async Task Create_mit_Kennzeichen_Administrator_verlangt_das_Kennzeichen_beim_Aufrufer()
    {
        var newcomer = AddUser("n.neu");
        var command = CreateCommand(newcomer, _disposition, isAdministrator: true);

        var refused = await CreateHandler(Editor()).Handle(command, default);

        ShouldRequireAdministrator(refused);
        _repository.Active.Should().NotContain(membership => membership.UserId == newcomer.Id);

        var allowed = await CreateHandler(Administrator()).Handle(command, default);

        allowed.IsSuccess.Should().BeTrue();
        _repository.Active.Should().ContainSingle(membership => membership.UserId == newcomer.Id)
            .Which.IsAdministrator.Should().BeTrue();
    }

    [Fact]
    public async Task Create_gibt_einen_zu_langen_Druckernamen_als_Regelverletzung_zurueck()
    {
        var newcomer = AddUser("n.neu");
        var command = new CreateMembership(newcomer.Id.Value, _disposition.Id.Value, false, "HP 1", TooLongPrinter, null);

        var result = await CreateHandler(Editor()).Handle(command, default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TooLongPrinterRule);
        _repository.Active.Should().NotContain(membership => membership.UserId == newcomer.Id);
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);
        var reader = Caller(
            SystemAdminPermissions.Memberships.View,
            SystemAdminPermissions.Memberships.Delete,
            SystemAdminPermissions.Administrator);

        var result = await UpdateHandler(reader).Handle(UpdateCommand(colleague, _warehouse, false), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(SystemAdminPermissions.Memberships.Edit);
        colleague.RoleId.Should().Be(_disposition.Id);
    }

    [Fact]
    public async Task Update_aendert_Rolle_und_Drucker()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);

        var result = await UpdateHandler(Editor()).Handle(
            UpdateCommand(colleague, _warehouse, false, " Etage 2 ", null, "Rechnung"), default);

        result.IsSuccess.Should().BeTrue();
        colleague.RoleId.Should().Be(_warehouse.Id);
        colleague.IsAdministrator.Should().BeFalse();
        colleague.Printer1.Should().Be("Etage 2");
        colleague.Printer2.Should().BeEmpty();
        colleague.Printer3.Should().Be("Rechnung");
    }

    [Fact]
    public async Task Update_unbekannter_oder_fremder_Zuordnung_meldet_nicht_gefunden()
    {
        var foreign = AddMembership(AddUser("f.fremd"), _foreignRole, company: _otherCompany);
        var removed = AddMembership(AddUser("e.ehemalig"), _disposition);
        _repository.Remove(removed);
        var handler = UpdateHandler(Administrator());

        var unknown = await handler.Handle(
            new UpdateMembership(Guid.NewGuid(), 0, _warehouse.Id.Value, false, null, null, null), default);
        var otherCompany = await handler.Handle(UpdateCommand(foreign, _warehouse, false), default);
        var deleted = await handler.Handle(UpdateCommand(removed, _warehouse, false), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        otherCompany.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        deleted.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreign.RoleId.Should().Be(_foreignRole.Id, "die Zuordnung der anderen Firma bleibt unberührt");
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);
        var command = new UpdateMembership(
            colleague.Id.Value, colleague.Version + 3, _warehouse.Id.Value, false, "Neu", "Neu", "Neu");

        var result = await UpdateHandler(Editor()).Handle(command, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        colleague.RoleId.Should().Be(_disposition.Id, "die Zuordnung bleibt unverändert");
        colleague.Printer1.Should().Be("Rot");
    }

    [Fact]
    public async Task Update_lehnt_die_Rolle_einer_anderen_Firma_und_eine_geloeschte_Rolle_ab()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);
        var oldRole = AddRole("Archiv", _company);
        oldRole.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");
        var handler = UpdateHandler(Editor());

        var foreign = await handler.Handle(UpdateCommand(colleague, _foreignRole, false, "Neu"), default);
        var deleted = await handler.Handle(UpdateCommand(colleague, oldRole, false, "Neu"), default);

        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(UpdateMembership.RoleId));
        deleted.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(UpdateMembership.RoleId));
        colleague.RoleId.Should().Be(_disposition.Id);
        colleague.Printer1.Should().Be("Rot");
    }

    [Fact]
    public async Task Update_das_Kennzeichen_Administrator_setzen_verlangt_das_Kennzeichen_beim_Aufrufer()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);
        var command = UpdateCommand(colleague, _disposition, isAdministrator: true);

        var refused = await UpdateHandler(Editor()).Handle(command, default);

        ShouldRequireAdministrator(refused);
        colleague.IsAdministrator.Should().BeFalse();

        var allowed = await UpdateHandler(Administrator()).Handle(command, default);

        allowed.IsSuccess.Should().BeTrue();
        colleague.IsAdministrator.Should().BeTrue();
    }

    [Fact]
    public async Task Update_das_Kennzeichen_Administrator_entfernen_verlangt_das_Kennzeichen_beim_Aufrufer()
    {
        var boss = AddMembership(AddUser("c.chef"), _disposition, isAdministrator: true);
        var command = UpdateCommand(boss, _disposition, isAdministrator: false);

        var refused = await UpdateHandler(Editor()).Handle(command, default);

        ShouldRequireAdministrator(refused);
        boss.IsAdministrator.Should().BeTrue();

        var allowed = await UpdateHandler(Administrator()).Handle(command, default);

        allowed.IsSuccess.Should().BeTrue();
        boss.IsAdministrator.Should().BeFalse();
    }

    [Fact]
    public async Task Update_der_Zuordnung_eines_Administrators_verlangt_das_Kennzeichen_auch_fuer_Rolle_und_Drucker()
    {
        var boss = AddMembership(AddUser("c.chef"), _disposition, isAdministrator: true);
        var otherRole = UpdateCommand(boss, _warehouse, isAdministrator: true);
        var otherPrinter = UpdateCommand(boss, _disposition, isAdministrator: true, "Neu");

        var roleRefused = await UpdateHandler(Editor()).Handle(otherRole, default);
        var printerRefused = await UpdateHandler(Editor()).Handle(otherPrinter, default);

        ShouldRequireAdministrator(roleRefused);
        ShouldRequireAdministrator(printerRefused);
        boss.RoleId.Should().Be(_disposition.Id);
        boss.Printer1.Should().Be("Rot");

        var allowed = await UpdateHandler(Administrator()).Handle(otherRole, default);

        allowed.IsSuccess.Should().BeTrue();
        boss.RoleId.Should().Be(_warehouse.Id);
        boss.IsAdministrator.Should().BeTrue();
    }

    [Fact]
    public async Task Update_der_eigenen_Zuordnung_darf_die_Rolle_nicht_aendern()
    {
        var command = UpdateCommand(_ownMembership, _warehouse, isAdministrator: false);

        var asEditor = await UpdateHandler(Editor()).Handle(command, default);

        asEditor.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Contain("eigenen Zuordnung");
        _ownMembership.RoleId.Should().Be(_disposition.Id);
    }

    [Fact]
    public async Task Update_der_eigenen_Zuordnung_darf_das_Kennzeichen_Administrator_nicht_aendern()
    {
        // Als Administrator: weder die eigene Rolle wechseln noch das eigene Kennzeichen entfernen.
        _ownMembership.Change(_disposition.Id, isAdministrator: true);
        var handler = UpdateHandler(Administrator());

        var dropFlag = await handler.Handle(UpdateCommand(_ownMembership, _disposition, isAdministrator: false), default);
        var otherRole = await handler.Handle(UpdateCommand(_ownMembership, _warehouse, isAdministrator: true), default);

        dropFlag.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Contain("eigenen Zuordnung");
        otherRole.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Contain("eigenen Zuordnung");
        _ownMembership.IsAdministrator.Should().BeTrue();
        _ownMembership.RoleId.Should().Be(_disposition.Id);
    }

    [Fact]
    public async Task Update_der_eigenen_Zuordnung_ohne_Kennzeichen_kann_sich_nicht_zum_Administrator_machen()
    {
        var command = UpdateCommand(_ownMembership, _disposition, isAdministrator: true);

        var result = await UpdateHandler(Editor()).Handle(command, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _ownMembership.IsAdministrator.Should().BeFalse();
    }

    [Fact]
    public async Task Update_der_eigenen_Zuordnung_darf_die_eigenen_Drucker_aendern()
    {
        var command = UpdateCommand(_ownMembership, _disposition, isAdministrator: false, "Etage 3", string.Empty, "Rechnung");

        var result = await UpdateHandler(Editor()).Handle(command, default);

        result.IsSuccess.Should().BeTrue();
        _ownMembership.Printer1.Should().Be("Etage 3");
        _ownMembership.Printer2.Should().BeEmpty();
        _ownMembership.RoleId.Should().Be(_disposition.Id);
    }

    [Fact]
    public async Task Update_gibt_einen_zu_langen_Druckernamen_als_Regelverletzung_zurueck_und_aendert_nichts()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);
        var command = UpdateCommand(colleague, _warehouse, false, "Neu", TooLongPrinter, "Neu");

        var result = await UpdateHandler(Editor()).Handle(command, default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TooLongPrinterRule);
        colleague.RoleId.Should().Be(_disposition.Id);
        colleague.Printer1.Should().Be("Rot");
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_braucht_das_Loeschrecht()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);
        var withoutDelete = Caller(
            SystemAdminPermissions.Memberships.View,
            SystemAdminPermissions.Memberships.Edit,
            SystemAdminPermissions.Administrator);

        var result = await DeleteHandler(withoutDelete).Handle(new DeleteMembership(colleague.Id.Value, colleague.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(SystemAdminPermissions.Memberships.Delete);
        colleague.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_loescht_logisch_und_der_Benutzer_laesst_sich_danach_wieder_zuordnen()
    {
        var user = AddUser("k.kollege");
        var colleague = AddMembership(user, _disposition);

        var result = await DeleteHandler(Editor()).Handle(new DeleteMembership(colleague.Id.Value, colleague.Version), default);

        result.IsSuccess.Should().BeTrue();
        colleague.IsDeleted.Should().BeTrue();
        colleague.DeletedAt.Should().Be(InMemoryMembershipAdminRepository.RemovedAt);
        colleague.DeletedBy.Should().Be(InMemoryMembershipAdminRepository.RemovedBy);
        _repository.Memberships.Should().Contain(colleague, "die Zeile bleibt als Historie erhalten");
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(colleague);
        _repository.Active.Should().NotContain(membership => membership.UserId == user.Id);

        var again = await CreateHandler(Editor()).Handle(CreateCommand(user, _warehouse), default);

        again.IsSuccess.Should().BeTrue();
        _repository.Active.Should().ContainSingle(membership => membership.UserId == user.Id)
            .Which.RoleId.Should().Be(_warehouse.Id);
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_meldet_Konflikt()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);

        var result = await DeleteHandler(Editor()).Handle(new DeleteMembership(colleague.Id.Value, colleague.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        colleague.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_unbekannter_oder_fremder_Zuordnung_meldet_nicht_gefunden()
    {
        var foreign = AddMembership(AddUser("f.fremd"), _foreignRole, company: _otherCompany);
        var handler = DeleteHandler(Administrator());

        var unknown = await handler.Handle(new DeleteMembership(Guid.NewGuid(), 0), default);
        var otherCompany = await handler.Handle(new DeleteMembership(foreign.Id.Value, foreign.Version), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        otherCompany.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreign.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_der_Zuordnung_eines_Administrators_verlangt_das_Kennzeichen_beim_Aufrufer()
    {
        var boss = AddMembership(AddUser("c.chef"), _disposition, isAdministrator: true);
        var command = new DeleteMembership(boss.Id.Value, boss.Version);

        var refused = await DeleteHandler(Editor()).Handle(command, default);

        ShouldRequireAdministrator(refused);
        boss.IsDeleted.Should().BeFalse();

        var allowed = await DeleteHandler(Administrator()).Handle(command, default);

        allowed.IsSuccess.Should().BeTrue();
        boss.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Delete_der_eigenen_Zuordnung_wird_abgelehnt_auch_fuer_Administratoren()
    {
        var command = new DeleteMembership(_ownMembership.Id.Value, _ownMembership.Version);

        var asEditor = await DeleteHandler(Editor()).Handle(command, default);

        asEditor.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Contain("eigene Zuordnung");

        _ownMembership.Change(_disposition.Id, isAdministrator: true);
        var asAdministrator = await DeleteHandler(Administrator()).Handle(command, default);

        asAdministrator.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Contain("eigene Zuordnung");
        _ownMembership.IsDeleted.Should().BeFalse();
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validator_zum_Zuordnen_verlangt_Benutzer_und_Rolle_und_begrenzt_die_Druckernamen()
    {
        var validator = new CreateMembershipValidator();
        var user = Guid.NewGuid();
        var role = Guid.NewGuid();
        var longest = new string('x', Membership.PrinterMaxLength);

        validator.Validate(new CreateMembership(user, role, false, null, string.Empty, longest)).IsValid.Should().BeTrue();
        validator.Validate(new CreateMembership(Guid.Empty, role, false, null, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateMembership.UserId))
            .Which.ErrorMessage.Should().Be(MembershipRules.UserRequiredMessage);
        validator.Validate(new CreateMembership(user, Guid.Empty, false, null, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateMembership.RoleId))
            .Which.ErrorMessage.Should().Be(MembershipRules.RoleRequiredMessage);
        validator.Validate(new CreateMembership(user, role, false, TooLongPrinter, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateMembership.Printer1));
        validator.Validate(new CreateMembership(user, role, false, null, TooLongPrinter, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateMembership.Printer2));
        validator.Validate(new CreateMembership(user, role, false, null, null, TooLongPrinter))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateMembership.Printer3));
    }

    [Fact]
    public void Validator_zum_Aendern_und_Loeschen_verlangt_die_Id()
    {
        var update = new UpdateMembershipValidator();
        var delete = new DeleteMembershipValidator();
        var id = Guid.NewGuid();
        var role = Guid.NewGuid();

        update.Validate(new UpdateMembership(id, 0, role, true, "A", "B", "C")).IsValid.Should().BeTrue();
        update.Validate(new UpdateMembership(Guid.Empty, 0, role, false, null, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(UpdateMembership.Id));
        update.Validate(new UpdateMembership(id, 0, Guid.Empty, false, null, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(UpdateMembership.RoleId));
        update.Validate(new UpdateMembership(id, 0, role, false, null, null, TooLongPrinter))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(UpdateMembership.Printer3));
        delete.Validate(new DeleteMembership(id, 0)).IsValid.Should().BeTrue();
        delete.Validate(new DeleteMembership(Guid.Empty, 0))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(DeleteMembership.Id));
    }

    // ---- Bereich ---------------------------------------------------------

    [Fact]
    public async Task Create_mit_Bereich_speichert_ihn_und_die_Liste_beschriftet_ihn()
    {
        var newcomer = AddUser("n.neu");
        var transport = AddDepartment(20, "TR", "Transport");
        var command = CreateCommand(newcomer, _disposition) with { DepartmentId = transport.Id.Value };

        var created = await CreateHandler(Editor()).Handle(command, default);

        created.IsSuccess.Should().BeTrue();
        var stored = _repository.Active.Single(membership => membership.UserId == newcomer.Id);
        stored.DepartmentId.Should().Be(transport.Id);

        var row = await new GetMembershipHandler(_repository, Editor()).Handle(new GetMembership(created.Value), default);
        row.Value.DepartmentId.Should().Be(transport.Id.Value);
        row.Value.DepartmentNumber.Should().Be(20);
        row.Value.DepartmentAbbreviation.Should().Be("TR");
        row.Value.DepartmentName.Should().Be("Transport");
        row.Value.IsDepartmentDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Create_ohne_Bereich_oder_mit_leerer_Id_legt_die_Zuordnung_ohne_Bereich_an()
    {
        var first = AddUser("e.erste");
        var second = AddUser("z.zweite");
        var handler = CreateHandler(Editor());

        var withoutDepartment = await handler.Handle(CreateCommand(first, _disposition), default);
        var emptyDepartment = await handler.Handle(CreateCommand(second, _disposition) with { DepartmentId = Guid.Empty }, default);

        withoutDepartment.IsSuccess.Should().BeTrue();
        emptyDepartment.IsSuccess.Should().BeTrue();
        _repository.Active.Single(membership => membership.UserId == first.Id).DepartmentId.Should().BeNull();
        _repository.Active.Single(membership => membership.UserId == second.Id).DepartmentId.Should().BeNull();
        _repository.DepartmentChecks.Should().Be(0, "ohne Bereich gibt es nichts zu prüfen");

        var row = await new GetMembershipHandler(_repository, Editor()).Handle(new GetMembership(withoutDepartment.Value), default);
        row.Value.DepartmentId.Should().BeNull();
        row.Value.DepartmentNumber.Should().BeNull();
        row.Value.DepartmentName.Should().BeEmpty();
        row.Value.IsDepartmentDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Create_lehnt_unbekannten_fremden_und_geloeschten_Bereich_ab()
    {
        var newcomer = AddUser("n.neu");
        var foreign = AddDepartment(30, "FR", "Fremd", _otherCompany);
        var removed = AddDepartment(40, "AL", "Alt");
        removed.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");
        var handler = CreateHandler(Editor());
        var command = CreateCommand(newcomer, _disposition);

        var unknown = await handler.Handle(command with { DepartmentId = Guid.NewGuid() }, default);
        var otherCompany = await handler.Handle(command with { DepartmentId = foreign.Id.Value }, default);
        var deleted = await handler.Handle(command with { DepartmentId = removed.Id.Value }, default);

        foreach (var result in new[] { unknown, otherCompany, deleted })
        {
            result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
                .Which.PropertyName.Should().Be(nameof(CreateMembership.DepartmentId));
        }

        _repository.Active.Should().NotContain(membership => membership.UserId == newcomer.Id);
    }

    [Fact]
    public async Task Update_setzt_wechselt_und_entfernt_den_Bereich()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);
        var transport = AddDepartment(20, "TR", "Transport");
        var storage = AddDepartment(21, "LA", "Lager");
        var handler = UpdateHandler(Editor());

        var set = await handler.Handle(UpdateCommand(colleague, _disposition, false) with { DepartmentId = transport.Id.Value }, default);
        var afterSet = colleague.DepartmentId;
        var switched = await handler.Handle(UpdateCommand(colleague, _disposition, false) with { DepartmentId = storage.Id.Value }, default);
        var afterSwitch = colleague.DepartmentId;
        var cleared = await handler.Handle(UpdateCommand(colleague, _disposition, false), default);

        set.IsSuccess.Should().BeTrue();
        afterSet.Should().Be(transport.Id);
        switched.IsSuccess.Should().BeTrue();
        afterSwitch.Should().Be(storage.Id);
        cleared.IsSuccess.Should().BeTrue();
        colleague.DepartmentId.Should().BeNull("gesendet wird immer der ganze Stand; ohne Bereich entfällt er");
        colleague.Printer1.Should().Be("Rot");
    }

    [Fact]
    public async Task Update_lehnt_unbekannten_fremden_und_geloeschten_Bereich_ab_und_aendert_nichts()
    {
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);
        var foreign = AddDepartment(30, "FR", "Fremd", _otherCompany);
        var removed = AddDepartment(40, "AL", "Alt");
        removed.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");
        var handler = UpdateHandler(Editor());
        var command = UpdateCommand(colleague, _warehouse, false, "Neu");

        var unknown = await handler.Handle(command with { DepartmentId = Guid.NewGuid() }, default);
        var otherCompany = await handler.Handle(command with { DepartmentId = foreign.Id.Value }, default);
        var deleted = await handler.Handle(command with { DepartmentId = removed.Id.Value }, default);

        foreach (var result in new[] { unknown, otherCompany, deleted })
        {
            result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
                .Which.PropertyName.Should().Be(nameof(UpdateMembership.DepartmentId));
        }

        colleague.DepartmentId.Should().BeNull();
        colleague.RoleId.Should().Be(_disposition.Id, "auch Rolle und Drucker bleiben unverändert");
        colleague.Printer1.Should().Be("Rot");
    }

    [Fact]
    public async Task Update_laesst_einen_unveraenderten_geloeschten_Bereich_stehen()
    {
        // Altdaten: die Zuordnung verweist auf einen Bereich, der inzwischen gelöscht ist.
        var colleague = AddMembership(AddUser("k.kollege"), _disposition);
        var removed = AddDepartment(40, "AL", "Alt");
        colleague.ChangeDepartment(removed.Id);
        removed.MarkDeleted(InMemoryMembershipAdminRepository.RemovedAt, "test");
        var command = UpdateCommand(colleague, _warehouse, false, "Neu") with { DepartmentId = removed.Id.Value };

        var result = await UpdateHandler(Editor()).Handle(command, default);

        result.IsSuccess.Should().BeTrue("der Bereich ändert sich nicht und wird deshalb nicht geprüft");
        colleague.RoleId.Should().Be(_warehouse.Id);
        colleague.Printer1.Should().Be("Neu");
        colleague.DepartmentId.Should().Be(removed.Id);
        _repository.DepartmentChecks.Should().Be(0);

        var row = await new GetMembershipHandler(_repository, Editor()).Handle(new GetMembership(colleague.Id.Value), default);
        row.Value.DepartmentId.Should().Be(removed.Id.Value);
        row.Value.DepartmentName.Should().Be("Alt", "die Zeile bleibt beschriftet");
        row.Value.IsDepartmentDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Update_der_eigenen_Zuordnung_darf_den_Bereich_nicht_aendern()
    {
        var transport = AddDepartment(20, "TR", "Transport");
        var storage = AddDepartment(21, "LA", "Lager");
        _ownMembership.ChangeDepartment(transport.Id);
        var handler = UpdateHandler(Administrator());

        var other = await handler.Handle(
            UpdateCommand(_ownMembership, _disposition, false) with { DepartmentId = storage.Id.Value }, default);
        var none = await handler.Handle(UpdateCommand(_ownMembership, _disposition, false), default);

        other.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Contain("eigenen Zuordnung");
        none.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Contain("eigenen Zuordnung");
        _ownMembership.DepartmentId.Should().Be(transport.Id);
    }

    [Fact]
    public async Task Update_der_eigenen_Zuordnung_darf_die_Drucker_aendern_wenn_der_Bereich_bleibt()
    {
        var transport = AddDepartment(20, "TR", "Transport");
        _ownMembership.ChangeDepartment(transport.Id);
        var command = UpdateCommand(_ownMembership, _disposition, false, "Etage 3") with { DepartmentId = transport.Id.Value };

        var result = await UpdateHandler(Editor()).Handle(command, default);

        result.IsSuccess.Should().BeTrue();
        _ownMembership.Printer1.Should().Be("Etage 3");
        _ownMembership.DepartmentId.Should().Be(transport.Id);
    }

    [Fact]
    public async Task List_liefert_den_Bereich_je_Zeile()
    {
        var transport = AddDepartment(20, "TR", "Transport");
        var colleague = AddMembership(AddUser("k.kollege"), _warehouse);
        colleague.ChangeDepartment(transport.Id);

        var result = await new ListMembershipsHandler(_repository, Editor()).Handle(new ListMemberships(), default);

        result.IsSuccess.Should().BeTrue();
        var own = result.Value.Single(row => row.UserName == "a.admin");
        own.DepartmentId.Should().BeNull();
        own.DepartmentName.Should().BeEmpty();
        var other = result.Value.Single(row => row.UserName == "k.kollege");
        other.DepartmentId.Should().Be(transport.Id.Value);
        other.DepartmentNumber.Should().Be(20);
        other.DepartmentAbbreviation.Should().Be("TR");
        other.DepartmentName.Should().Be("Transport");
    }
}
