using System.Text.Json;
using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Users;

public sealed class UserQueryHandlerTests
{
    private const string PasswordHash = "hash-der-nie-nach-aussen-darf";

    private readonly UserAdminWorld _world = new();

    private ListUsersHandler ListHandler(ICurrentUser currentUser) => new(_world.Repository, currentUser, _world.Clock);

    private GetUserHandler GetHandler(ICurrentUser currentUser) => new(_world.Repository, currentUser, _world.Clock);

    private async Task<IReadOnlyList<UserDto>> ListAsync(ICurrentUser? currentUser = null)
    {
        var result = await ListHandler(currentUser ?? _world.Manager()).Handle(new ListUsers(), default);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    // ---- Berechtigung ----------------------------------------------------

    [Fact]
    public async Task ListUsers_ohne_Leserecht_wird_abgelehnt()
    {
        _world.AddMember("m.muster");
        var withoutView = new StubCurrentUser(_world.Company, SystemAdminPermissions.Users.Edit, SystemAdminPermissions.Administrator);

        var result = await ListHandler(withoutView).Handle(new ListUsers(), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Users.View);
    }

    [Fact]
    public async Task ListUsers_ohne_Firma_wird_abgelehnt()
    {
        _world.AddUser("o.zuordnung");
        var withoutCompany = new StubCurrentUser(null, SystemAdminPermissions.Users.View);

        var result = await ListHandler(withoutCompany).Handle(new ListUsers(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task GetUser_ohne_Leserecht_wird_abgelehnt()
    {
        var user = _world.AddMember("m.muster");
        var withoutView = new StubCurrentUser(_world.Company, SystemAdminPermissions.Users.Delete);

        var result = await GetHandler(withoutView).Handle(new GetUser(user.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Trennung nach Firma ---------------------------------------------

    [Fact]
    public async Task ListUsers_zeigt_Benutzer_der_eigenen_Firma_und_Benutzer_ohne_Zuordnung()
    {
        var member = _world.AddMember("a.eigen");
        var unassigned = _world.AddUser("b.frei");
        var stranger = _world.AddUser("c.fremd");
        _world.Assign(stranger, _world.OtherCompany);

        var list = await ListAsync();

        list.Select(user => user.Id).Should().BeEquivalentTo(new[] { member.Id.Value, unassigned.Id.Value });
        list.Single(user => user.Id == member.Id.Value).IsCompanyMember.Should().BeTrue();
        list.Single(user => user.Id == unassigned.Id.Value).IsCompanyMember.Should().BeFalse();
        list.Should().OnlyContain(user => user.Editable && !user.BelongsToOtherCompany);
    }

    [Fact]
    public async Task ListUsers_zeigt_Benutzer_mit_weiterer_Firma_nur_lesbar()
    {
        var shared = _world.AddMember("a.beide");
        _world.Assign(shared, _world.OtherCompany, isAdministrator: true);

        var dto = (await ListAsync(_world.Administrator())).Should().ContainSingle().Subject;

        dto.Id.Should().Be(shared.Id.Value);
        dto.IsCompanyMember.Should().BeTrue();
        dto.BelongsToOtherCompany.Should().BeTrue();
        dto.Editable.Should().BeFalse("eine Änderung würde auch in der anderen Firma wirken");
        dto.IsAdministrator.Should().BeFalse("das Kennzeichen der anderen Firma zählt hier nicht");
    }

    [Fact]
    public async Task ListUsers_laesst_geloeschte_Benutzer_und_geloeschte_Zuordnungen_ausser_Acht()
    {
        var deleted = _world.AddMember("a.weg");
        deleted.MarkDeleted(_world.Clock.UtcNow, "tester");
        var formerMember = _world.AddUser("b.ehemals");
        _world.Assign(formerMember, _world.Company).MarkDeleted(_world.Clock.UtcNow, "tester");
        var formerStranger = _world.AddMember("c.zurueck");
        _world.Assign(formerStranger, _world.OtherCompany).MarkDeleted(_world.Clock.UtcNow, "tester");
        var movedAway = _world.AddUser("d.gewechselt");
        _world.Assign(movedAway, _world.Company).MarkDeleted(_world.Clock.UtcNow, "tester");
        _world.Assign(movedAway, _world.OtherCompany);

        var list = await ListAsync();

        list.Select(user => user.UserName).Should().BeEquivalentTo(new[] { "b.ehemals", "c.zurueck" });
        list.Single(user => user.UserName == "b.ehemals").IsCompanyMember.Should().BeFalse("die Zuordnung ist gelöscht");
        var back = list.Single(user => user.UserName == "c.zurueck");
        back.BelongsToOtherCompany.Should().BeFalse("die Zuordnung zur anderen Firma ist gelöscht");
        back.Editable.Should().BeTrue();
    }

    [Fact]
    public async Task GetUser_fuer_Benutzer_nur_einer_anderen_Firma_meldet_nicht_gefunden()
    {
        var stranger = _world.AddUser("c.fremd");
        _world.Assign(stranger, _world.OtherCompany);

        var result = await GetHandler(_world.Administrator()).Handle(new GetUser(stranger.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task GetUser_fuer_unbekannten_oder_geloeschten_Benutzer_meldet_nicht_gefunden()
    {
        var deleted = _world.AddMember("a.weg");
        deleted.MarkDeleted(_world.Clock.UtcNow, "tester");

        var unknown = await GetHandler(_world.Manager()).Handle(new GetUser(Guid.NewGuid()), default);
        var gone = await GetHandler(_world.Manager()).Handle(new GetUser(deleted.Id.Value), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Sortierung ------------------------------------------------------

    [Fact]
    public async Task ListUsers_sortiert_nach_Nachname_Vorname_und_Benutzername()
    {
        _world.AddMember("z.zuerst", "Anna", "Ammann");
        _world.AddMember("b.zweite", "Zoe", "ammann");
        _world.AddMember("c.dritter", "Beat", "Meier");
        _world.AddMember("a.vierter", "Beat", "Meier");
        _world.AddUser("ohne.namen");

        var list = await ListAsync();

        list.Select(user => user.UserName).Should().Equal("ohne.namen", "z.zuerst", "b.zweite", "a.vierter", "c.dritter");
    }

    // ---- Inhalt ----------------------------------------------------------

    [Fact]
    public async Task GetUser_liefert_alle_Angaben_der_Maske()
    {
        var user = _world.AddMember("m.muster", "Max", "Muster");
        user.ChangeProfile("Max", "Muster", "max.muster@example.ch", "fr-CH", "it-CH");
        user.ChangeEmployment(4711, "MM", "Disponent", "Kader");
        user.ChangeContact("Telefon", "Fax", "https://example.ch", "Musterweg 1", "3000", "Bern");
        user.ChangeFlags(new UserFlags(true, false, true, false, true));

        var result = await GetHandler(_world.Manager()).Handle(new GetUser(user.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.Id.Should().Be(user.Id.Value);
        dto.UserName.Should().Be("m.muster");
        dto.FirstName.Should().Be("Max");
        dto.LastName.Should().Be("Muster");
        dto.DisplayName.Should().Be("Max Muster");
        dto.Initials.Should().Be("MM");
        dto.AbacusNumber.Should().Be(4711);
        dto.Email.Should().Be("max.muster@example.ch");
        dto.Phone.Should().Be("Telefon");
        dto.Fax.Should().Be("Fax");
        dto.Website.Should().Be("https://example.ch");
        dto.Street.Should().Be("Musterweg 1");
        dto.PostalCode.Should().Be("3000");
        dto.City.Should().Be("Bern");
        dto.JobFunction.Should().Be("Disponent");
        dto.ManagementLevel.Should().Be("Kader");
        dto.LanguageCode.Should().Be("fr-CH");
        dto.WorkLanguageCode.Should().Be("it-CH");
        dto.IsLocked.Should().BeFalse();
        dto.IsFieldStaff.Should().BeTrue();
        dto.CanTransferOrders.Should().BeFalse();
        dto.IsMiddleman.Should().BeTrue();
        dto.CanLockCustomers.Should().BeFalse();
        dto.CanEditInvoiceValueDate.Should().BeTrue();
        dto.Version.Should().Be(user.Version);
    }

    [Fact]
    public async Task UserDto_meldet_den_Stand_der_Anmeldung_aber_nie_den_Hash()
    {
        var user = _world.AddMember("m.muster");
        var fresh = (await ListAsync()).Single();
        fresh.HasPassword.Should().BeFalse();
        fresh.MustChangePassword.Should().BeFalse();
        fresh.LastSignInAt.Should().BeNull();
        fresh.IsLockedOut.Should().BeFalse();
        fresh.LockoutEnd.Should().BeNull();

        user.SetPassword(PasswordHash, mustChange: true, _world.Clock.UtcNow);
        user.RegisterSuccessfulSignIn(_world.Clock.UtcNow);
        var signedInAt = _world.Clock.UtcNow;
        _world.Clock.Advance(TimeSpan.FromHours(1));

        var dto = (await ListAsync()).Single();

        dto.HasPassword.Should().BeTrue();
        dto.MustChangePassword.Should().BeTrue();
        dto.LastSignInAt.Should().Be(signedInAt);
        JsonSerializer.Serialize(dto).Should().NotContain(PasswordHash);
        typeof(UserDto).GetProperties()
            .Select(property => property.Name)
            .Where(name => name.Contains("Password", StringComparison.OrdinalIgnoreCase) || name.Contains("Hash", StringComparison.OrdinalIgnoreCase))
            .Should().BeEquivalentTo(new[] { nameof(UserDto.HasPassword), nameof(UserDto.MustChangePassword) });
    }

    [Fact]
    public async Task UserDto_meldet_die_voruebergehende_Sperre_nur_solange_sie_laeuft()
    {
        var user = _world.AddMember("m.muster");
        user.SetPassword(PasswordHash, mustChange: false, _world.Clock.UtcNow);
        user.RegisterFailedSignIn(_world.Clock.UtcNow, maxAttempts: 1, TimeSpan.FromMinutes(15));
        var lockoutEnd = _world.Clock.UtcNow.AddMinutes(15);

        var during = (await ListAsync()).Single();
        _world.Clock.Advance(TimeSpan.FromMinutes(15));
        var after = (await ListAsync()).Single();

        during.IsLockedOut.Should().BeTrue();
        during.LockoutEnd.Should().Be(lockoutEnd);
        during.IsLocked.Should().BeFalse("die Sperre nach Fehlversuchen ist nicht das Feld «Gesperrt»");
        after.IsLockedOut.Should().BeFalse();
        after.LockoutEnd.Should().BeNull();
    }

    [Fact]
    public async Task UserDto_kennzeichnet_den_angemeldeten_Benutzer()
    {
        var self = _world.AddMember("a.admin");
        var colleague = _world.AddMember("b.kollege");

        var list = await ListAsync(_world.ManagerBeing(self));

        list.Single(user => user.Id == self.Id.Value).IsCurrentUser.Should().BeTrue();
        list.Single(user => user.Id == colleague.Id.Value).IsCurrentUser.Should().BeFalse();
    }

    [Fact]
    public async Task UserDto_ist_fuer_Administratoren_nur_durch_Administratoren_aenderbar()
    {
        var boss = _world.AddMember("c.chef", isAdministrator: true);

        var forManager = (await ListAsync(_world.Manager())).Single();
        var forAdministrator = (await ListAsync(_world.Administrator())).Single();

        forManager.Id.Should().Be(boss.Id.Value);
        forManager.IsAdministrator.Should().BeTrue();
        forManager.Editable.Should().BeFalse();
        forAdministrator.IsAdministrator.Should().BeTrue();
        forAdministrator.Editable.Should().BeTrue();
    }

    // ---- Stellung zur Firma ----------------------------------------------

    [Fact]
    public void UserCompanyScope_leitet_Sichtbarkeit_und_Kennzeichen_aus_den_Zuordnungen_ab()
    {
        var own = TenantId.New();
        var other = Guid.NewGuid();

        var none = UserCompanyScope.From(own, []);
        var member = UserCompanyScope.From(own, [(own.Value, false)]);
        var administrator = UserCompanyScope.From(own, [(own.Value, true)]);
        var stranger = UserCompanyScope.From(own, [(other, true)]);
        var both = UserCompanyScope.From(own, [(other, true), (own.Value, false)]);

        none.Should().Be(new UserCompanyScope(IsMember: false, IsAdministrator: false, BelongsToOtherCompany: false));
        none.IsVisible.Should().BeTrue("Benutzer ohne Zuordnung sollen zugeordnet werden können");
        member.Should().Be(new UserCompanyScope(true, false, false));
        member.IsVisible.Should().BeTrue();
        administrator.Should().Be(new UserCompanyScope(true, true, false));
        stranger.Should().Be(new UserCompanyScope(false, false, true));
        stranger.IsVisible.Should().BeFalse("wer nur einer anderen Firma angehört, gilt als nicht vorhanden");
        both.Should().Be(new UserCompanyScope(true, false, true));
        both.IsVisible.Should().BeTrue();
    }
}
