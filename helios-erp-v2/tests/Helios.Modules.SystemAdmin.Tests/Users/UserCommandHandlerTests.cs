using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Tests.Users;

public sealed class UserCommandHandlerTests
{
    private const string PasswordHash = "hash-eines-passworts";

    private readonly UserAdminWorld _world = new();

    private CreateUserHandler CreateHandler(ICurrentUser currentUser) => new(_world.Repository, currentUser);

    private UpdateUserHandler UpdateHandler(ICurrentUser currentUser) => new(_world.Repository, currentUser, _world.Clock);

    private DeleteUserHandler DeleteHandler(ICurrentUser currentUser) => new(_world.Repository, currentUser, _world.Clock);

    private static DeleteUser Delete(User user) => new(user.Id.Value, user.Version);

    // =====================================================================
    // Anlegen
    // =====================================================================

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var reader = new StubCurrentUser(
            _world.Company,
            SystemAdminPermissions.Users.View,
            SystemAdminPermissions.Users.Delete,
            SystemAdminPermissions.Administrator);

        var result = await CreateHandler(reader).Handle(UserSamples.Create(), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Users.Edit);
        _world.Repository.Users.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_ohne_Firma_wird_abgelehnt()
    {
        var withoutCompany = new StubCurrentUser(null, SystemAdminPermissions.Users.Edit);

        var result = await CreateHandler(withoutCompany).Handle(UserSamples.Create(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Repository.Users.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_den_Benutzer_mit_allen_Angaben_an()
    {
        var result = await CreateHandler(_world.Manager()).Handle(UserSamples.Create(" N.Neu "), default);

        result.IsSuccess.Should().BeTrue();
        var user = _world.Repository.Users.Should().ContainSingle().Subject;
        user.Id.Value.Should().Be(result.Value);
        user.UserName.Should().Be("N.Neu");
        user.NormalizedUserName.Should().Be("n.neu");
        user.FirstName.Should().Be("Nina");
        user.LastName.Should().Be("Neu");
        user.Initials.Should().Be("NN");
        user.AbacusNumber.Should().Be(4711);
        user.Email.Should().Be("nina.neu@example.ch");
        user.Phone.Should().Be("+41 31 000 00 00");
        user.Fax.Should().Be("+41 31 000 00 01");
        user.Website.Should().Be("https://example.ch");
        user.Street.Should().Be("Musterweg 1");
        user.PostalCode.Should().Be("3000");
        user.City.Should().Be("Bern");
        user.JobFunction.Should().Be("Disponentin");
        user.ManagementLevel.Should().Be("Mitglied des Kaders");
        user.LanguageCode.Should().Be("de-CH");
        user.WorkLanguageCode.Should().Be("fr-CH");
        user.Flags.Should().Be(new UserFlags(
            IsFieldStaff: true,
            CanTransferOrders: false,
            IsMiddleman: true,
            CanLockCustomers: false,
            CanEditInvoiceValueDate: true));
        user.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Create_legt_den_Benutzer_ohne_Passwort_und_ohne_Zuordnung_an()
    {
        var result = await CreateHandler(_world.Manager()).Handle(UserSamples.Create(), default);

        var user = _world.Repository.Users.Single();
        user.HasPassword.Should().BeFalse();
        user.MustChangePassword.Should().BeFalse();
        user.MaySignIn(_world.Clock.UtcNow).Should().BeFalse("ohne Passwort gibt es keine Anmeldung");
        _world.Repository.Memberships.Should().BeEmpty();

        var row = await _world.Repository.FindAsync(user.Id, _world.Company, default);
        row.Should().NotBeNull("ein Benutzer ohne Zuordnung bleibt sichtbar, damit er zugeordnet werden kann");
        row!.Scope.IsMember.Should().BeFalse();
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Create_kann_den_Benutzer_gleich_gesperrt_anlegen()
    {
        await CreateHandler(_world.Manager()).Handle(UserSamples.Create() with { IsLocked = true }, default);

        _world.Repository.Users.Single().IsLocked.Should().BeTrue();
    }

    [Theory]
    [InlineData("m.muster")]
    [InlineData("M.Muster")]
    [InlineData("  m.MUSTER ")]
    public async Task Create_lehnt_einen_vergebenen_Benutzernamen_ab(string userName)
    {
        _world.AddMember("m.muster");

        var result = await CreateHandler(_world.Manager()).Handle(UserSamples.Create(userName), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _world.Repository.Users.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_lehnt_auch_den_Namen_eines_Benutzers_einer_anderen_Firma_ab()
    {
        var stranger = _world.AddUser("c.fremd");
        _world.Assign(stranger, _world.OtherCompany);

        var result = await CreateHandler(_world.Manager()).Handle(UserSamples.Create("C.Fremd"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>(
            "der Benutzername ist über alle Firmen hinweg eindeutig");
    }

    [Fact]
    public async Task Create_darf_den_Namen_eines_geloeschten_Benutzers_wieder_vergeben()
    {
        var former = _world.AddMember("m.muster");
        former.MarkDeleted(_world.Clock.UtcNow, "tester");

        var result = await CreateHandler(_world.Manager()).Handle(UserSamples.Create("m.muster"), default);

        result.IsSuccess.Should().BeTrue();
        _world.Repository.Users.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_meldet_eine_verletzte_Regel_der_Domaene_als_Geschaeftsregel()
    {
        // Am Validator vorbei: der Handler darf sich nicht darauf verlassen, dass er lief.
        var command = UserSamples.Create() with { FirstName = new string('x', User.NameMaxLength + 1) };

        var result = await CreateHandler(_world.Manager()).Handle(command, default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("systemadmin.user.first_name_too_long");
        _world.Repository.Users.Should().BeEmpty();
    }

    // =====================================================================
    // Ändern
    // =====================================================================

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var user = _world.AddMember("m.muster", "Max", "Muster");
        var reader = new StubCurrentUser(
            _world.Company,
            SystemAdminPermissions.Users.View,
            SystemAdminPermissions.Users.Delete,
            SystemAdminPermissions.Administrator);

        var result = await UpdateHandler(reader).Handle(UserSamples.Update(user) with { LastName = "Neu" }, default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Users.Edit);
        user.LastName.Should().Be("Muster");
    }

    [Fact]
    public async Task Update_aendert_alle_Angaben()
    {
        var user = _world.AddMember("m.muster", "Max", "Muster");
        var command = UserSamples.Update(user) with
        {
            UserName = "Max.Muster",
            FirstName = "Maximilian",
            LastName = "Muster-Meier",
            Initials = "MMM",
            AbacusNumber = 815,
            Email = "m.muster@example.ch",
            Phone = "Telefon",
            Fax = "Fax",
            Website = "https://example.ch",
            Street = "Neuweg 2",
            PostalCode = "8000",
            City = "Zürich",
            JobFunction = "Leiter Disposition",
            ManagementLevel = "Direktion",
            LanguageCode = "fr-CH",
            WorkLanguageCode = "it-CH",
            IsFieldStaff = true,
            CanTransferOrders = true,
            IsMiddleman = true,
            CanLockCustomers = true,
            CanEditInvoiceValueDate = true,
        };

        var result = await UpdateHandler(_world.Manager()).Handle(command, default);

        result.IsSuccess.Should().BeTrue();
        user.UserName.Should().Be("Max.Muster");
        user.NormalizedUserName.Should().Be("max.muster");
        user.FirstName.Should().Be("Maximilian");
        user.LastName.Should().Be("Muster-Meier");
        user.Initials.Should().Be("MMM");
        user.AbacusNumber.Should().Be(815);
        user.Email.Should().Be("m.muster@example.ch");
        user.Phone.Should().Be("Telefon");
        user.Fax.Should().Be("Fax");
        user.Website.Should().Be("https://example.ch");
        user.Street.Should().Be("Neuweg 2");
        user.PostalCode.Should().Be("8000");
        user.City.Should().Be("Zürich");
        user.JobFunction.Should().Be("Leiter Disposition");
        user.ManagementLevel.Should().Be("Direktion");
        user.LanguageCode.Should().Be("fr-CH");
        user.WorkLanguageCode.Should().Be("it-CH");
        user.Flags.Should().Be(new UserFlags(true, true, true, true, true));
        user.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Update_aendert_auch_einen_Benutzer_ohne_Zuordnung()
    {
        var unassigned = _world.AddUser("b.frei");

        var result = await UpdateHandler(_world.Manager()).Handle(UserSamples.Update(unassigned) with { LastName = "Frei" }, default);

        result.IsSuccess.Should().BeTrue();
        unassigned.LastName.Should().Be("Frei");
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var user = _world.AddMember("m.muster", "Max", "Muster");
        var command = UserSamples.Update(user) with { ExpectedVersion = user.Version + 5, LastName = "Neu" };

        var result = await UpdateHandler(_world.Manager()).Handle(command, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        user.LastName.Should().Be("Muster");
    }

    [Fact]
    public async Task Update_fuer_unbekannten_Benutzer_meldet_nicht_gefunden()
    {
        var user = _world.AddMember("m.muster");
        var command = UserSamples.Update(user) with { Id = Guid.NewGuid() };

        var result = await UpdateHandler(_world.Manager()).Handle(command, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_fuer_Benutzer_nur_einer_anderen_Firma_meldet_nicht_gefunden()
    {
        var stranger = _world.AddUser("c.fremd", lastName: "Fremd");
        _world.Assign(stranger, _world.OtherCompany);

        var result = await UpdateHandler(_world.Administrator()).Handle(UserSamples.Update(stranger) with { LastName = "Neu" }, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        stranger.LastName.Should().Be("Fremd");
    }

    [Fact]
    public async Task Update_fuer_Benutzer_mit_weiterer_Firma_wird_abgelehnt()
    {
        var shared = _world.AddMember("a.beide", "Anna", "Beide");
        _world.Assign(shared, _world.OtherCompany);
        var session = _world.OpenSession(shared);

        var result = await UpdateHandler(_world.Administrator()).Handle(
            UserSamples.Update(shared) with { LastName = "Neu", IsLocked = true }, default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Be(UserAdminSupport.OtherCompanyMessage);
        shared.LastName.Should().Be("Beide");
        shared.IsLocked.Should().BeFalse();
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Update_eines_Administrators_verlangt_das_Kennzeichen_Administrator()
    {
        var boss = _world.AddMember("c.chef", "Carla", "Chef", isAdministrator: true);
        var command = UserSamples.Update(boss) with { LastName = "Neu" };

        var refused = await UpdateHandler(_world.Manager()).Handle(command, default);

        var error = refused.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Administrator);
        boss.LastName.Should().Be("Chef");

        var allowed = await UpdateHandler(_world.Administrator()).Handle(command, default);

        allowed.IsSuccess.Should().BeTrue();
        boss.LastName.Should().Be("Neu");
    }

    [Fact]
    public async Task Update_zaehlt_das_Kennzeichen_Administrator_einer_geloeschten_Zuordnung_nicht()
    {
        var former = _world.AddUser("e.ehemals", lastName: "Alt");
        _world.Assign(former, _world.Company, isAdministrator: true).MarkDeleted(_world.Clock.UtcNow, "tester");
        _world.Assign(former, _world.Company);

        var result = await UpdateHandler(_world.Manager()).Handle(UserSamples.Update(former) with { LastName = "Neu" }, default);

        result.IsSuccess.Should().BeTrue();
        former.LastName.Should().Be("Neu");
    }

    // ---- Benutzername ----------------------------------------------------

    [Fact]
    public async Task Update_lehnt_einen_vergebenen_Benutzernamen_ab()
    {
        _world.AddMember("a.andere");
        var user = _world.AddMember("m.muster");

        var result = await UpdateHandler(_world.Manager()).Handle(UserSamples.Update(user) with { UserName = " A.Andere " }, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        user.UserName.Should().Be("m.muster");
    }

    [Fact]
    public async Task Update_erlaubt_dem_Benutzer_seinen_eigenen_Namen_in_anderer_Schreibweise()
    {
        var user = _world.AddMember("m.muster");

        var result = await UpdateHandler(_world.Manager()).Handle(UserSamples.Update(user) with { UserName = "M.Muster" }, default);

        result.IsSuccess.Should().BeTrue();
        user.UserName.Should().Be("M.Muster");
        user.NormalizedUserName.Should().Be("m.muster");
    }

    [Fact]
    public async Task Update_meldet_eine_verletzte_Regel_der_Domaene_als_Geschaeftsregel()
    {
        var user = _world.AddMember("m.muster");
        var command = UserSamples.Update(user) with { AbacusNumber = -1, IsLocked = true };

        var result = await UpdateHandler(_world.Manager()).Handle(command, default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("systemadmin.user.abacus_number_invalid");
        user.IsLocked.Should().BeFalse("ein abgelehnter Befehl sperrt niemanden");
    }

    // ---- Sperren und Entsperren (Feld «Gesperrt») ------------------------

    [Fact]
    public async Task Update_sperrt_den_Benutzer_und_beendet_seine_offenen_Sitzungen()
    {
        var user = _world.AddMember("m.muster");
        var first = _world.OpenSession(user);
        var second = _world.OpenSession(user);
        var alreadyEnded = _world.OpenSession(user);
        alreadyEnded.End(UserAdminWorld.Start.AddMinutes(1), SessionEndReason.SignedOut);
        var colleague = _world.AddMember("a.kollege");
        var foreign = _world.OpenSession(colleague);
        _world.Clock.Advance(TimeSpan.FromMinutes(10));

        var result = await UpdateHandler(_world.Manager()).Handle(UserSamples.Update(user) with { IsLocked = true }, default);

        result.IsSuccess.Should().BeTrue();
        user.IsLocked.Should().BeTrue();
        first.EndedAt.Should().Be(_world.Clock.UtcNow);
        first.EndReason.Should().Be(SessionEndReason.AccessRevoked);
        second.EndedAt.Should().Be(_world.Clock.UtcNow);
        alreadyEnded.EndReason.Should().Be(SessionEndReason.SignedOut, "eine beendete Sitzung behält ihren Grund");
        foreign.EndedAt.Should().BeNull("Sitzungen anderer Benutzer sind nicht betroffen");
    }

    [Fact]
    public async Task Update_ohne_Aenderung_der_Sperre_laesst_die_Sitzungen_bestehen()
    {
        var user = _world.AddMember("m.muster");
        var session = _world.OpenSession(user);

        var result = await UpdateHandler(_world.Manager()).Handle(UserSamples.Update(user) with { LastName = "Neu" }, default);

        result.IsSuccess.Should().BeTrue();
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Update_entsperrt_den_Benutzer_und_hebt_die_Sperre_nach_Fehlversuchen_auf()
    {
        var user = _world.AddMember("m.muster");
        user.SetPassword(PasswordHash, mustChange: false, _world.Clock.UtcNow);
        user.RegisterFailedSignIn(_world.Clock.UtcNow, maxAttempts: 1, TimeSpan.FromMinutes(15));
        user.Lock();

        var result = await UpdateHandler(_world.Manager()).Handle(UserSamples.Update(user) with { IsLocked = false }, default);

        result.IsSuccess.Should().BeTrue();
        user.IsLocked.Should().BeFalse();
        user.LockoutEnd.Should().BeNull();
        user.MaySignIn(_world.Clock.UtcNow).Should().BeTrue();
    }

    [Fact]
    public async Task Update_eines_nicht_gesperrten_Benutzers_laesst_die_Sperre_nach_Fehlversuchen_bestehen()
    {
        var user = _world.AddMember("m.muster");
        user.SetPassword(PasswordHash, mustChange: false, _world.Clock.UtcNow);
        user.RegisterFailedSignIn(_world.Clock.UtcNow, maxAttempts: 1, TimeSpan.FromMinutes(15));

        var result = await UpdateHandler(_world.Manager()).Handle(UserSamples.Update(user) with { LastName = "Neu" }, default);

        result.IsSuccess.Should().BeTrue();
        user.IsLockedOut(_world.Clock.UtcNow).Should().BeTrue("Speichern allein hebt die Sperre nach Fehlversuchen nicht auf");
    }

    [Fact]
    public async Task Update_kann_den_eigenen_Benutzer_aendern_aber_nicht_sperren()
    {
        var self = _world.AddMember("a.admin", "Anna", "Admin");
        var session = _world.OpenSession(self);
        var handler = UpdateHandler(_world.ManagerBeing(self));

        var locked = await handler.Handle(UserSamples.Update(self) with { LastName = "Neu", IsLocked = true }, default);

        var error = locked.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Be(UserAdminSupport.OwnLockMessage);
        self.IsLocked.Should().BeFalse();
        self.LastName.Should().Be("Admin", "ein abgelehnter Befehl ändert nichts");
        session.EndedAt.Should().BeNull();

        var changed = await handler.Handle(UserSamples.Update(self) with { LastName = "Neu" }, default);

        changed.IsSuccess.Should().BeTrue();
        self.LastName.Should().Be("Neu");
    }

    // =====================================================================
    // Löschen
    // =====================================================================

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var user = _world.AddMember("m.muster");
        var editor = new StubCurrentUser(
            _world.Company,
            SystemAdminPermissions.Users.View,
            SystemAdminPermissions.Users.Edit,
            SystemAdminPermissions.Administrator);

        var result = await DeleteHandler(editor).Handle(Delete(user), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Users.Delete);
        user.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_loescht_logisch_und_beendet_die_offenen_Sitzungen()
    {
        var user = _world.AddMember("m.muster");
        var first = _world.OpenSession(user);
        var second = _world.OpenSession(user);
        var alreadyEnded = _world.OpenSession(user);
        alreadyEnded.End(UserAdminWorld.Start.AddMinutes(1), SessionEndReason.SignedOut);
        var colleague = _world.AddMember("a.kollege");
        var foreign = _world.OpenSession(colleague);
        _world.Clock.Advance(TimeSpan.FromMinutes(10));

        var result = await DeleteHandler(_world.Manager()).Handle(Delete(user), default);

        result.IsSuccess.Should().BeTrue();
        user.IsDeleted.Should().BeTrue();
        user.DeletedAt.Should().Be(_world.Clock.UtcNow);
        user.DeletedBy.Should().Be("a.admin");
        _world.Repository.Users.Should().Contain(user, "die Zeile bleibt als Historie erhalten");
        first.EndedAt.Should().Be(_world.Clock.UtcNow);
        first.EndReason.Should().Be(SessionEndReason.AccessRevoked);
        second.EndedAt.Should().Be(_world.Clock.UtcNow);
        second.EndReason.Should().Be(SessionEndReason.AccessRevoked);
        alreadyEnded.EndReason.Should().Be(SessionEndReason.SignedOut, "eine beendete Sitzung behält ihren Grund");
        foreign.EndedAt.Should().BeNull("Sitzungen anderer Benutzer sind nicht betroffen");
        colleague.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Nach_Delete_ist_der_Benutzer_weder_in_der_Liste_noch_einzeln_zu_finden_und_sein_Name_frei()
    {
        var user = _world.AddMember("m.muster");
        var manager = _world.Manager();
        await DeleteHandler(manager).Handle(Delete(user), default);

        var list = await new ListUsersHandler(_world.Repository, manager, _world.Clock).Handle(new ListUsers(), default);
        var single = await new GetUserHandler(_world.Repository, manager, _world.Clock).Handle(new GetUser(user.Id.Value), default);
        var again = await DeleteHandler(manager).Handle(Delete(user), default);
        var recreated = await CreateHandler(manager).Handle(UserSamples.Create("m.muster"), default);

        list.Value.Should().BeEmpty();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        again.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        recreated.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Delete_loescht_auch_einen_Benutzer_ohne_Zuordnung()
    {
        var unassigned = _world.AddUser("b.frei");

        var result = await DeleteHandler(_world.Manager()).Handle(Delete(unassigned), default);

        result.IsSuccess.Should().BeTrue();
        unassigned.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_meldet_Konflikt()
    {
        var user = _world.AddMember("m.muster");
        var session = _world.OpenSession(user);

        var result = await DeleteHandler(_world.Manager()).Handle(new DeleteUser(user.Id.Value, user.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        user.IsDeleted.Should().BeFalse();
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Delete_des_eigenen_Benutzers_wird_abgelehnt()
    {
        var self = _world.AddMember("a.admin");
        var session = _world.OpenSession(self);

        var result = await DeleteHandler(_world.ManagerBeing(self)).Handle(Delete(self), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Be(UserAdminSupport.OwnDeleteMessage);
        self.IsDeleted.Should().BeFalse();
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Delete_fuer_unbekannten_Benutzer_und_fuer_Benutzer_nur_einer_anderen_Firma_meldet_nicht_gefunden()
    {
        var stranger = _world.AddUser("c.fremd");
        _world.Assign(stranger, _world.OtherCompany);
        var session = _world.OpenSession(stranger, _world.OtherCompany);

        var unknown = await DeleteHandler(_world.Administrator()).Handle(new DeleteUser(Guid.NewGuid(), 0), default);
        var foreign = await DeleteHandler(_world.Administrator()).Handle(Delete(stranger), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        stranger.IsDeleted.Should().BeFalse();
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Delete_fuer_Benutzer_mit_weiterer_Firma_wird_abgelehnt()
    {
        var shared = _world.AddMember("a.beide");
        _world.Assign(shared, _world.OtherCompany);
        var session = _world.OpenSession(shared, _world.OtherCompany);

        var result = await DeleteHandler(_world.Administrator()).Handle(Delete(shared), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Be(UserAdminSupport.OtherCompanyMessage);
        shared.IsDeleted.Should().BeFalse();
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Delete_eines_Administrators_verlangt_das_Kennzeichen_Administrator()
    {
        var boss = _world.AddMember("c.chef", isAdministrator: true);

        var refused = await DeleteHandler(_world.Manager()).Handle(Delete(boss), default);

        var error = refused.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Administrator);
        boss.IsDeleted.Should().BeFalse();

        var allowed = await DeleteHandler(_world.Administrator()).Handle(Delete(boss), default);

        allowed.IsSuccess.Should().BeTrue();
        boss.IsDeleted.Should().BeTrue();
    }
}
