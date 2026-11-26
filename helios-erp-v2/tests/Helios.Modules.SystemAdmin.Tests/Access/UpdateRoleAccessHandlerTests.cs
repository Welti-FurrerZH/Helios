using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Access;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Access;

public sealed class UpdateRoleAccessHandlerTests
{
    private static readonly AccessRights EditWithoutDelete = new(IsEnabled: true, IsVisible: true, IsReadOnly: false, CanDelete: false);

    private readonly AccessWorld _world = new();

    private UpdateRoleAccessHandler Handler(ICurrentUser currentUser) =>
        new(_world.Repository, currentUser, _world.SessionContext);

    private static UpdateRoleAccess Command(Role role, params AccessEntryDto[] entries) =>
        new(role.Id.Value, role.Version, entries);

    private static AccessEntryDto Entry(string screenKey, AccessRights rights) => AccessWorld.Entry(screenKey, rights);

    // ---- Berechtigung ----------------------------------------------------

    [Fact]
    public async Task Update_ohne_Recht_die_Maske_zu_bearbeiten_wird_abgelehnt()
    {
        var reader = _world.SignIn(SystemAdminPermissions.Access.View, SystemAdminPermissions.Access.Delete, SystemAdminPermissions.Administrator);

        var result = await Handler(reader).Handle(Command(_world.OtherRole, Entry(AccessWorld.Currency, AccessRights.Full)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Access.Edit);
        _world.OtherRole.AccessFor(AccessWorld.Currency).Should().Be(AccessWorld.ReadOnly);
        _world.Repository.Changed.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_ohne_Sitzung_wird_abgelehnt()
    {
        var withoutSession = new StubCurrentUser(_world.CompanyId, SystemAdminPermissions.Access.Edit, SystemAdminPermissions.Administrator);

        var result = await Handler(withoutSession).Handle(Command(_world.OtherRole, Entry(AccessWorld.Currency, AccessRights.Full)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _world.OtherRole.AccessFor(AccessWorld.Currency).Should().Be(AccessWorld.ReadOnly);
    }

    // ---- Eingabe ---------------------------------------------------------

    [Fact]
    public async Task Update_mit_unbekannter_Maske_meldet_einen_Eingabefehler_und_aendert_nichts()
    {
        var command = Command(
            _world.OtherRole,
            Entry(AccessWorld.Currency, AccessRights.Full),
            Entry("GibtEsNicht", AccessRights.Full),
            Entry("currency", AccessRights.Full));

        var result = await Handler(_world.SignInAsAdministrator()).Handle(command, default);

        result.Errors.Should().HaveCount(2).And.AllBeOfType<ValidationError>();
        result.Errors.Cast<ValidationError>().Select(error => error.AttemptedValue)
            .Should().BeEquivalentTo(new object[] { "GibtEsNicht", "currency" }, "Schlüssel werden buchstabengetreu verglichen");
        result.Errors.Cast<ValidationError>().Should().OnlyContain(error => error.PropertyName == nameof(UpdateRoleAccess.Entries));
        _world.OtherRole.AccessFor(AccessWorld.Currency).Should().Be(AccessWorld.ReadOnly, "auch die gültigen Angaben desselben Befehls gelten nicht");
        _world.OtherRole.Access.Should().ContainSingle();
        _world.Repository.Changed.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_mit_doppelt_genannter_Maske_meldet_einen_Eingabefehler()
    {
        var command = Command(
            _world.OtherRole,
            Entry(AccessWorld.Currency, AccessRights.Full),
            Entry(AccessWorld.Currency, AccessRights.None));

        var result = await Handler(_world.SignInAsAdministrator()).Handle(command, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        _world.OtherRole.AccessFor(AccessWorld.Currency).Should().Be(AccessWorld.ReadOnly);
    }

    [Fact]
    public void Validator_verlangt_Rolle_Eintraege_und_Schluessel()
    {
        var validator = new UpdateRoleAccessValidator();
        var role = Guid.NewGuid();
        var valid = Entry(AccessWorld.Currency, AccessRights.Full);

        validator.Validate(new UpdateRoleAccess(role, 0, [valid])).IsValid.Should().BeTrue();
        validator.Validate(new UpdateRoleAccess(role, 0, [])).IsValid.Should().BeTrue("ohne Einträge ändert der Befehl nichts");
        validator.Validate(new UpdateRoleAccess(Guid.Empty, 0, [valid]))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(UpdateRoleAccess.RoleId));
        validator.Validate(new UpdateRoleAccess(role, 0, null!))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(UpdateRoleAccess.Entries));
        validator.Validate(new UpdateRoleAccess(role, 0, [valid, Entry(" ", AccessRights.Full)]))
            .Errors.Should().ContainSingle(e => e.PropertyName.StartsWith(nameof(UpdateRoleAccess.Entries), StringComparison.Ordinal));
    }

    // ---- Rolle und Versionsmarke -----------------------------------------

    [Fact]
    public async Task Update_unbekannter_Rolle_meldet_nicht_gefunden()
    {
        var command = new UpdateRoleAccess(Guid.NewGuid(), 0, [Entry(AccessWorld.Currency, AccessRights.Full)]);

        var result = await Handler(_world.SignInAsAdministrator()).Handle(command, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_einer_Rolle_einer_anderen_Firma_meldet_nicht_gefunden()
    {
        var foreign = _world.AddRole(TenantId.New(), "Fremde Rolle", (AccessWorld.Currency, AccessWorld.ReadOnly));

        var result = await Handler(_world.SignInAsAdministrator())
            .Handle(Command(foreign, Entry(AccessWorld.Currency, AccessRights.Full)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreign.AccessFor(AccessWorld.Currency).Should().Be(AccessWorld.ReadOnly);
    }

    [Fact]
    public async Task Update_einer_geloeschten_Rolle_meldet_nicht_gefunden()
    {
        _world.OtherRole.MarkDeleted(IdentityWorld.Start, "test");

        var result = await Handler(_world.SignInAsAdministrator())
            .Handle(Command(_world.OtherRole, Entry(AccessWorld.Currency, AccessRights.Full)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        FakeAccessAdminRepository.SetVersion(_world.OtherRole, 12);
        var command = new UpdateRoleAccess(_world.OtherRole.Id.Value, 11, [Entry(AccessWorld.Currency, AccessRights.Full)]);

        var result = await Handler(_world.SignInAsAdministrator()).Handle(command, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        _world.OtherRole.AccessFor(AccessWorld.Currency).Should().Be(AccessWorld.ReadOnly, "die Rolle bleibt unverändert");
        _world.Repository.Changed.Should().BeEmpty();
    }

    [Fact]
    public async Task Nach_dem_Speichern_gilt_die_zuvor_gelesene_Version_als_veraltet()
    {
        var handler = Handler(_world.SignInAsAdministrator());
        var first = Command(_world.OtherRole, Entry(AccessWorld.Currency, AccessRights.Full));
        var second = first with { Entries = [Entry(AccessWorld.Customer, AccessRights.Full)] };

        var saved = await handler.Handle(first, default);
        var stale = await handler.Handle(second, default);

        saved.IsSuccess.Should().BeTrue();
        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _world.OtherRole.AccessFor(AccessWorld.Customer).Should().Be(AccessRights.None);
    }

    // ---- Speichern -------------------------------------------------------

    [Fact]
    public async Task Update_aendert_bestehende_Eintraege_und_legt_fehlende_an_ohne_einen_zu_verdoppeln()
    {
        var command = Command(
            _world.OtherRole,
            Entry(AccessWorld.Currency, AccessRights.Full),
            Entry(AccessWorld.Customer, EditWithoutDelete));
        var existing = _world.OtherRole.Access.Single();

        var result = await Handler(_world.SignInAsEditor()).Handle(command, default);

        result.IsSuccess.Should().BeTrue();
        _world.OtherRole.AccessFor(AccessWorld.Currency).Should().Be(AccessRights.Full);
        _world.OtherRole.AccessFor(AccessWorld.Customer).Should().Be(EditWithoutDelete);
        _world.OtherRole.Access.Select(entry => entry.ScreenKey).Should().BeEquivalentTo(new[] { AccessWorld.Currency, AccessWorld.Customer });
        _world.OtherRole.Access.Should().Contain(existing, "der bestehende Eintrag wird geändert, nicht ersetzt");
        _world.Repository.Changed.Should().Equal(_world.OtherRole);
    }

    [Fact]
    public async Task Wiederholtes_Update_derselben_Maske_fuehrt_nie_zu_zwei_Eintraegen()
    {
        var handler = Handler(_world.SignInAsEditor());

        foreach (var rights in new[] { AccessRights.Full, AccessWorld.ReadOnly, AccessRights.None, EditWithoutDelete })
        {
            var result = await handler.Handle(Command(_world.OtherRole, Entry(AccessWorld.Customer, rights)), default);
            result.IsSuccess.Should().BeTrue();
        }

        _world.OtherRole.Access.Where(entry => entry.ScreenKey == AccessWorld.Customer).Should().ContainSingle()
            .Which.Rights.Should().Be(EditWithoutDelete);
    }

    [Fact]
    public async Task Update_laesst_nicht_genannte_Masken_unveraendert()
    {
        var result = await Handler(_world.SignInAsEditor())
            .Handle(Command(_world.OtherRole, Entry(AccessWorld.Customer, AccessRights.Full)), default);

        result.IsSuccess.Should().BeTrue();
        _world.OtherRole.AccessFor(AccessWorld.Currency).Should().Be(AccessWorld.ReadOnly);
    }

    [Fact]
    public async Task Update_ohne_tatsaechliche_Aenderung_speichert_nichts_und_legt_keinen_leeren_Eintrag_an()
    {
        var command = Command(
            _world.OtherRole,
            Entry(AccessWorld.Currency, AccessWorld.ReadOnly),
            Entry(AccessWorld.Customer, AccessRights.None));

        var result = await Handler(_world.SignInAsEditor()).Handle(command, default);

        result.IsSuccess.Should().BeTrue();
        _world.OtherRole.Access.Should().ContainSingle("«kein Zugriff» ist dasselbe wie kein Eintrag");
        _world.OtherRole.Version.Should().Be(0);
        _world.Repository.Changed.Should().BeEmpty();
    }

    // ---- Schutz vor Selbstbedienung --------------------------------------

    [Fact]
    public async Task Rechte_der_eigenen_Rolle_aendert_nur_ein_Administrator()
    {
        var command = Command(_world.OwnRole, Entry(AccessWorld.Customer, AccessRights.Full));

        var refused = await Handler(_world.SignInAsEditor()).Handle(command, default);

        var error = refused.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Administrator);
        _world.OwnRole.AccessFor(AccessWorld.Customer).Should().Be(AccessRights.None);
        _world.Repository.Changed.Should().BeEmpty();

        var allowed = await Handler(_world.SignInAsAdministrator()).Handle(command, default);

        allowed.IsSuccess.Should().BeTrue();
        _world.OwnRole.AccessFor(AccessWorld.Customer).Should().Be(AccessRights.Full);
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Role")]
    [InlineData("UserCompany")]
    [InlineData("ContextAccess")]
    public async Task Rechte_auf_den_Masken_der_Benutzer_und_Rechteverwaltung_vergibt_nur_ein_Administrator(string screenKey)
    {
        // Zusammen mit einer unverfänglichen Maske: der Befehl gilt ganz oder gar nicht.
        var command = Command(
            _world.OtherRole,
            Entry(AccessWorld.Customer, AccessRights.Full),
            Entry(screenKey, AccessWorld.ReadOnly));

        var refused = await Handler(_world.SignInAsEditor()).Handle(command, default);

        var error = refused.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Administrator);
        _world.OtherRole.AccessFor(screenKey).Should().Be(AccessRights.None);
        _world.OtherRole.AccessFor(AccessWorld.Customer).Should().Be(AccessRights.None);
        _world.Repository.Changed.Should().BeEmpty();

        var allowed = await Handler(_world.SignInAsAdministrator()).Handle(command, default);

        allowed.IsSuccess.Should().BeTrue();
        _world.OtherRole.AccessFor(screenKey).Should().Be(AccessWorld.ReadOnly);
    }

    [Fact]
    public async Task Auch_das_Entziehen_von_Rechten_auf_einer_geschuetzten_Maske_verlangt_einen_Administrator()
    {
        _world.OtherRole.SetAccess("User", AccessRights.Full);

        var result = await Handler(_world.SignInAsEditor())
            .Handle(Command(_world.OtherRole, Entry("User", AccessRights.None)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.OtherRole.AccessFor("User").Should().Be(AccessRights.Full);
    }

    [Fact]
    public async Task Unveraenderte_Angaben_zu_einer_geschuetzten_Maske_brauchen_keinen_Administrator()
    {
        _world.OtherRole.SetAccess("User", AccessWorld.ReadOnly);
        var command = Command(
            _world.OtherRole,
            Entry("User", AccessWorld.ReadOnly),
            Entry(AccessWorld.Customer, AccessRights.Full));

        var result = await Handler(_world.SignInAsEditor()).Handle(command, default);

        result.IsSuccess.Should().BeTrue();
        _world.OtherRole.AccessFor(AccessWorld.Customer).Should().Be(AccessRights.Full);
    }

    // ---- Schutz vor dem Aussperren ---------------------------------------

    // Spalten: Berechtigt, Sichtbar, Nur Lesen.
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    public async Task Der_eigenen_Rolle_laesst_sich_die_Maske_Zugriffsberechtigung_nicht_nehmen(bool isEnabled, bool isVisible, bool isReadOnly)
    {
        var rights = new AccessRights(isEnabled, isVisible, isReadOnly, CanDelete: true);
        var command = Command(
            _world.OwnRole,
            Entry(AccessWorld.Customer, AccessRights.Full),
            Entry(AccessWorld.AccessScreen, rights));

        var result = await Handler(_world.SignInAsAdministrator()).Handle(command, default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(AccessRules.OwnAccessRequiredRule);
        error.Message.Should().Contain("Zugriffsberechtigung");
        _world.OwnRole.AccessFor(AccessWorld.AccessScreen).Should().Be(AccessRights.Full);
        _world.OwnRole.AccessFor(AccessWorld.Customer).Should().Be(AccessRights.None, "der Befehl gilt ganz oder gar nicht");
        _world.Repository.Changed.Should().BeEmpty();
    }

    [Fact]
    public async Task Die_eigene_Rolle_darf_auf_der_Maske_Zugriffsberechtigung_das_Loeschen_verlieren()
    {
        var result = await Handler(_world.SignInAsAdministrator())
            .Handle(Command(_world.OwnRole, Entry(AccessWorld.AccessScreen, EditWithoutDelete)), default);

        result.IsSuccess.Should().BeTrue("berechtigt, sichtbar und nicht schreibgeschützt genügt, um die Maske zu bedienen");
        _world.OwnRole.AccessFor(AccessWorld.AccessScreen).Should().Be(EditWithoutDelete);
    }

    [Fact]
    public async Task Einer_anderen_Rolle_darf_ein_Administrator_die_Maske_Zugriffsberechtigung_nehmen()
    {
        _world.OtherRole.SetAccess(AccessWorld.AccessScreen, AccessRights.Full);

        var result = await Handler(_world.SignInAsAdministrator())
            .Handle(Command(_world.OtherRole, Entry(AccessWorld.AccessScreen, AccessRights.None)), default);

        result.IsSuccess.Should().BeTrue();
        _world.OtherRole.AccessFor(AccessWorld.AccessScreen).Should().Be(AccessRights.None);
    }

    [Fact]
    public async Task Andere_Masken_der_eigenen_Rolle_darf_ein_Administrator_sperren()
    {
        var result = await Handler(_world.SignInAsAdministrator())
            .Handle(Command(_world.OwnRole, Entry(AccessWorld.Currency, AccessRights.None)), default);

        result.IsSuccess.Should().BeTrue();
        _world.OwnRole.AccessFor(AccessWorld.Currency).Should().Be(AccessRights.None);
        _world.OwnRole.AccessFor(AccessWorld.AccessScreen).Should().Be(AccessRights.Full);
    }
}
