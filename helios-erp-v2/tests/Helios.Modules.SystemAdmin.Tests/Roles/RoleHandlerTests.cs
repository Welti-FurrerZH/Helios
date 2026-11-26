using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Roles;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Roles;

public sealed class RoleHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _company = TenantId.New();
    private readonly FixedClock _clock = new(Now);
    private readonly InMemoryRoleAdminRepository _repository;

    public RoleHandlerTests()
    {
        _repository = new InMemoryRoleAdminRepository(_company, _clock);
    }

    private StubCurrentUser UserWith(params string[] permissions) => new(_company, permissions);

    private StubCurrentUser Editor() =>
        UserWith(SystemAdminPermissions.Roles.View, SystemAdminPermissions.Roles.Edit, SystemAdminPermissions.Roles.Delete);

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task List_sortiert_nach_Name_und_zaehlt_nur_nicht_geloeschte_Zuordnungen()
    {
        var disposition = _repository.Seed("Disposition", "Disposition und Auftragserfassung");
        _repository.Seed("Buchhaltung");
        var administration = _repository.Seed("administration");
        _repository.AddMember(disposition);
        _repository.AddMember(disposition);
        _repository.AddMember(disposition).MarkDeleted(Now, "test");
        _repository.AddMember(administration);
        var handler = new ListRolesHandler(_repository, Editor());

        var result = await handler.Handle(new ListRoles(), default);

        result.IsSuccess.Should().BeTrue();
        // Die Sortierung achtet nicht auf Gross- und Kleinschreibung.
        result.Value.Select(role => role.Name).Should().Equal("administration", "Buchhaltung", "Disposition");
        result.Value.Select(role => role.MemberCount).Should().Equal(1, 0, 2);
        result.Value[2].Id.Should().Be(disposition.Id.Value);
        result.Value[2].Description.Should().Be("Disposition und Auftragserfassung");
        result.Value[2].Version.Should().Be(disposition.Version);
    }

    [Fact]
    public async Task Get_liefert_Rolle_mit_Anzahl_Benutzer_oder_nicht_gefunden()
    {
        var role = _repository.Seed("Disposition", "Disposition und Auftragserfassung");
        _repository.AddMember(role);
        var handler = new GetRoleHandler(_repository, Editor());

        var found = await handler.Handle(new GetRole(role.Id.Value), default);
        var missing = await handler.Handle(new GetRole(Guid.NewGuid()), default);

        found.Value.Should().Be(new RoleDto(role.Id.Value, "Disposition", "Disposition und Auftragserfassung", 1, role.Version));
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Abfragen_brauchen_Leserecht()
    {
        var role = _repository.Seed("Disposition");
        var withoutView = UserWith(SystemAdminPermissions.Roles.Edit, SystemAdminPermissions.Roles.Delete);

        var list = await new ListRolesHandler(_repository, withoutView).Handle(new ListRoles(), default);
        var single = await new GetRoleHandler(_repository, withoutView).Handle(new GetRole(role.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateRoleHandler(
            _repository, UserWith(SystemAdminPermissions.Roles.View, SystemAdminPermissions.Roles.Delete));

        var result = await handler.Handle(new CreateRole("Disposition", null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Rolle_ohne_jedes_Recht_an()
    {
        var handler = new CreateRoleHandler(_repository, Editor());

        var result = await handler.Handle(new CreateRole("  Disposition ", " Disposition und Auftragserfassung "), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.Rows.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Disposition");
        created.Description.Should().Be("Disposition und Auftragserfassung");
        created.TenantId.Should().Be(_company.Value);
        created.Access.Should().BeEmpty("eine neue Rolle hat keine Rechte; sie werden in der Maske «Zugriffsberechtigung» vergeben");
        created.AccessFor("Currency").Should().Be(AccessRights.None);
    }

    [Fact]
    public async Task Create_lehnt_vorhandenen_Namen_ab_ohne_auf_Gross_und_Kleinschreibung_zu_achten()
    {
        _repository.Seed("Disposition");
        var handler = new CreateRoleHandler(_repository, Editor());

        var result = await handler.Handle(new CreateRole(" DISPOSITION ", null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_den_Namen_einer_geloeschten_Rolle_und_einer_Rolle_einer_anderen_Firma()
    {
        _repository.Seed("Disposition").MarkDeleted(Now, "test");
        _repository.Seed("Buchhaltung", inCompany: TenantId.New());
        var handler = new CreateRoleHandler(_repository, Editor());

        var reused = await handler.Handle(new CreateRole("Disposition", null), default);
        var sameAsElsewhere = await handler.Handle(new CreateRole("Buchhaltung", null), default);

        reused.IsSuccess.Should().BeTrue();
        sameAsElsewhere.IsSuccess.Should().BeTrue();
        _repository.Rows.Should().HaveCount(4);
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateRoleHandler(_repository, Editor());

        var result = await handler.Handle(new CreateRole(new string('a', Role.NameMaxLength + 1), null), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("systemadmin.role.name_invalid");
        _repository.Rows.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_Name_und_Beschreibung_und_laesst_die_Rechte_stehen()
    {
        var role = _repository.Seed("Disposition", "alt");
        role.SetAccess("Currency", AccessRights.Full);
        var handler = new UpdateRoleHandler(_repository, Editor());

        var result = await handler.Handle(new UpdateRole(role.Id.Value, role.Version, " Disponenten ", "neu"), default);

        result.IsSuccess.Should().BeTrue();
        role.Name.Should().Be("Disponenten");
        role.Description.Should().Be("neu");
        role.AccessFor("Currency").Should().Be(AccessRights.Full);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var role = _repository.Seed("Disposition");
        var handler = new UpdateRoleHandler(
            _repository, UserWith(SystemAdminPermissions.Roles.View, SystemAdminPermissions.Roles.Delete));

        var result = await handler.Handle(new UpdateRole(role.Id.Value, role.Version, "Disponenten", null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        role.Name.Should().Be("Disposition");
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var role = _repository.Seed("Disposition");
        var handler = new UpdateRoleHandler(_repository, Editor());

        var result = await handler.Handle(new UpdateRole(role.Id.Value, role.Version + 5, "Disponenten", null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        role.Name.Should().Be("Disposition", "die Rolle bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_unbekannter_Rolle_meldet_nicht_gefunden()
    {
        var elsewhere = _repository.Seed("Disposition", inCompany: TenantId.New());
        var handler = new UpdateRoleHandler(_repository, Editor());

        var unknown = await handler.Handle(new UpdateRole(Guid.NewGuid(), 0, "Disponenten", null), default);
        var otherCompany = await handler.Handle(new UpdateRole(elsewhere.Id.Value, elsewhere.Version, "Disponenten", null), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        otherCompany.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        elsewhere.Name.Should().Be("Disposition");
    }

    [Fact]
    public async Task Update_darf_den_eigenen_Namen_behalten_aber_keinen_fremden_uebernehmen()
    {
        var role = _repository.Seed("Disposition");
        _repository.Seed("Buchhaltung");
        var handler = new UpdateRoleHandler(_repository, Editor());

        var same = await handler.Handle(new UpdateRole(role.Id.Value, role.Version, "DISPOSITION", "neu"), default);
        var taken = await handler.Handle(new UpdateRole(role.Id.Value, role.Version, "buchhaltung", "neu"), default);

        same.IsSuccess.Should().BeTrue();
        taken.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        role.Name.Should().Be("DISPOSITION");
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var role = _repository.Seed("Disposition");
        var handler = new DeleteRoleHandler(
            _repository, UserWith(SystemAdminPermissions.Roles.View, SystemAdminPermissions.Roles.Edit));

        var result = await handler.Handle(new DeleteRole(role.Id.Value, role.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        role.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_prueft_Existenz_und_Version()
    {
        var role = _repository.Seed("Disposition");
        var handler = new DeleteRoleHandler(_repository, Editor());

        var unknown = await handler.Handle(new DeleteRole(Guid.NewGuid(), 0), default);
        var stale = await handler.Handle(new DeleteRole(role.Id.Value, role.Version + 1), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        role.IsDeleted.Should().BeFalse();
    }

    [Theory]
    [InlineData(1, "einem Benutzer")]
    [InlineData(3, "3 Benutzern")]
    public async Task Delete_einer_Rolle_mit_Benutzern_wird_abgelehnt_und_nennt_die_Anzahl(int members, string expectedText)
    {
        var role = _repository.Seed("Disposition");
        for (var index = 0; index < members; index++)
        {
            _repository.AddMember(role);
        }

        // Eine gelöschte Zuordnung zählt nicht mit.
        _repository.AddMember(role).MarkDeleted(Now, "test");
        var handler = new DeleteRoleHandler(_repository, Editor());

        var result = await handler.Handle(new DeleteRole(role.Id.Value, role.Version), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(RoleRules.HasMembers);
        error.Message.Should().Contain("«Disposition»").And.Contain(expectedText);
        role.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_der_eigenen_Rolle_wird_abgelehnt()
    {
        var role = _repository.Seed("Administration");
        var user = Editor();
        _repository.AddMember(role, user.Id);
        var handler = new DeleteRoleHandler(_repository, user);

        var result = await handler.Handle(new DeleteRole(role.Id.Value, role.Version), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(RoleRules.OwnRole);
        role.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_einer_anderen_Rolle_ohne_Benutzer_gelingt()
    {
        var user = Editor();
        var own = _repository.Seed("Administration");
        _repository.AddMember(own, user.Id);
        var unused = _repository.Seed("Disposition");
        var handler = new DeleteRoleHandler(_repository, user);

        var result = await handler.Handle(new DeleteRole(unused.Id.Value, unused.Version), default);

        result.IsSuccess.Should().BeTrue();
        unused.IsDeleted.Should().BeTrue();
        own.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_loescht_logisch_und_behaelt_Zeile_und_Rechte_Eintraege()
    {
        var role = _repository.Seed("Disposition");
        role.SetAccess("Currency", AccessRights.Full);
        _repository.AddMember(role).MarkDeleted(Now.AddDays(-1), "test");
        var handler = new DeleteRoleHandler(_repository, Editor());

        var result = await handler.Handle(new DeleteRole(role.Id.Value, role.Version), default);

        result.IsSuccess.Should().BeTrue();
        role.IsDeleted.Should().BeTrue();
        role.DeletedAt.Should().Be(Now);
        role.DeletedBy.Should().Be(InMemoryRoleAdminRepository.Actor);
        _repository.Rows.Should().ContainSingle().Which.Should().BeSameAs(role, "die Zeile bleibt als Historie erhalten");
        role.Access.Should().ContainSingle("die Rechte-Einträge bleiben stehen");

        var list = await new ListRolesHandler(_repository, Editor()).Handle(new ListRoles(), default);
        var single = await new GetRoleHandler(_repository, Editor()).Handle(new GetRole(role.Id.Value), default);
        list.Value.Should().BeEmpty();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validator_verlangt_Namen_und_begrenzt_die_Laengen()
    {
        var validator = new CreateRoleValidator();

        validator.Validate(new CreateRole("Disposition", null)).IsValid.Should().BeTrue();
        validator.Validate(new CreateRole(new string('a', Role.NameMaxLength), new string('b', Role.DescriptionMaxLength)))
            .IsValid.Should().BeTrue();
        validator.Validate(new CreateRole("  ", null))
            .Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateRole.Name))
            .Which.ErrorMessage.Should().Be(RoleRules.NameRequiredMessage);
        validator.Validate(new CreateRole(new string('a', Role.NameMaxLength + 1), null))
            .Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateRole.Name));
        validator.Validate(new CreateRole("Disposition", new string('b', Role.DescriptionMaxLength + 1)))
            .Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateRole.Description));
    }

    [Fact]
    public void Validator_fuer_Aendern_und_Loeschen_verlangt_die_Id()
    {
        var update = new UpdateRoleValidator();
        var delete = new DeleteRoleValidator();

        update.Validate(new UpdateRole(Guid.NewGuid(), 0, "Disposition", null)).IsValid.Should().BeTrue();
        update.Validate(new UpdateRole(Guid.Empty, 0, "Disposition", null))
            .Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(UpdateRole.Id));
        update.Validate(new UpdateRole(Guid.NewGuid(), 0, "", null))
            .Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(UpdateRole.Name));
        delete.Validate(new DeleteRole(Guid.NewGuid(), 0)).IsValid.Should().BeTrue();
        delete.Validate(new DeleteRole(Guid.Empty, 0)).IsValid.Should().BeFalse();
    }
}
