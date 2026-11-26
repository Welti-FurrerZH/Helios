using System.Text.Json;
using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Modules.SystemAdmin.Tests.Memberships;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.SystemAdmin.Tests.Users;

/// <summary>
/// Auswahlliste der Benutzer für andere Masken. Benutzer und Zuordnungen stehen in beiden
/// Datenzugriffen (Maske «Benutzer» und Maske «Firmenbenutzer»), wie in der Datenbank.
/// </summary>
public sealed class UserOptionQueryTests
{
    private readonly UserAdminWorld _world = new();
    private readonly InMemoryMembershipAdminRepository _memberships;
    private readonly Role _role;

    public UserOptionQueryTests()
    {
        _memberships = new InMemoryMembershipAdminRepository(_world.Company);
        _role = Role.Create(RoleId.New(), "Disposition", description: null);
        _role.SetTenant(_world.Company);
        _memberships.Roles.Add(_role);
    }

    // ---- Hilfen ----------------------------------------------------------

    /// <summary>Angemeldet in der eigenen Firma, ohne jede Berechtigung.</summary>
    private ICurrentUser SignedIn() => new StubCurrentUser(_world.Company);

    private ListUserOptionsHandler Handler(ICurrentUser currentUser) => new(_world.Repository, currentUser);

    private async Task<IReadOnlyList<UserOptionDto>> ListAsync(bool includeInactive = false)
    {
        var result = await Handler(SignedIn()).Handle(new ListUserOptions(includeInactive), default);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    private User AddUser(string userName, string? firstName = null, string? lastName = null, int? legacyId = null)
    {
        var user = User.Create(UserId.New(), userName, firstName, lastName, "person@example.ch", legacyId: legacyId);
        _world.Repository.Users.Add(user);
        _memberships.Users.Add(user);
        return user;
    }

    private Membership Assign(User user, TenantId? company = null, Department? department = null)
    {
        var membership = Membership.Create(
            MembershipId.New(),
            user.Id,
            _role.Id,
            isAdministrator: false,
            departmentId: department?.Id);
        membership.SetTenant(company ?? _world.Company);
        _world.Repository.Memberships.Add(membership);
        _memberships.Memberships.Add(membership);
        return membership;
    }

    private User AddMember(
        string userName,
        string? firstName = null,
        string? lastName = null,
        Department? department = null,
        int? legacyId = null)
    {
        var user = AddUser(userName, firstName, lastName, legacyId);
        Assign(user, department: department);
        return user;
    }

    private Department AddDepartment(int number, string abbreviation, string name)
    {
        var department = Department.Create(DepartmentId.New(), new DepartmentSettings(number, abbreviation, name));
        department.SetTenant(_world.Company);
        _memberships.Departments.Add(department);
        return department;
    }

    // ---- Berechtigung ----------------------------------------------------

    [Fact]
    public async Task Options_verlangt_nur_eine_Anmeldung()
    {
        var member = AddMember("m.muster", "Maria", "Muster");

        var result = await Handler(SignedIn()).Handle(new ListUserOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Id.Should().Be(member.Id.Value);
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_wird_abgelehnt()
    {
        AddMember("m.muster");
        var anonymous = Substitute.For<ICurrentUser>();
        anonymous.IsAuthenticated.Returns(false);

        var result = await Handler(anonymous).Handle(new ListUserOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_ohne_Firma_der_Sitzung_ist_leer()
    {
        AddMember("m.muster");

        var result = await Handler(new StubCurrentUser(null)).Handle(new ListUserOptions(IncludeInactive: true), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    // ---- Wer erscheint ---------------------------------------------------

    [Fact]
    public async Task Options_liefert_nur_Benutzer_der_eigenen_Firma()
    {
        var member = AddMember("a.eigen");
        AddUser("b.frei");
        var stranger = AddUser("c.fremd");
        Assign(stranger, _world.OtherCompany);
        var shared = AddMember("d.beide");
        Assign(shared, _world.OtherCompany);

        var list = await ListAsync(includeInactive: true);

        list.Select(option => option.Id).Should().BeEquivalentTo(new[] { member.Id.Value, shared.Id.Value });
    }

    [Fact]
    public async Task Options_ohne_geloeschte_Benutzer_und_ohne_geloeschte_Zuordnungen()
    {
        var deletedUser = AddMember("a.weg");
        deletedUser.MarkDeleted(UserAdminWorld.Start, "test");
        var formerMember = AddUser("b.ehemalig");
        Assign(formerMember).MarkDeleted(UserAdminWorld.Start, "test");
        var member = AddMember("c.bleibt");

        var list = await ListAsync(includeInactive: true);

        list.Should().ContainSingle().Which.Id.Should().Be(member.Id.Value);
    }

    [Fact]
    public async Task Options_liefert_gesperrte_Benutzer_nur_auf_Verlangen()
    {
        var active = AddMember("a.aktiv");
        var locked = AddMember("b.gesperrt");
        locked.Lock();

        var withoutLocked = await ListAsync();
        var withLocked = await ListAsync(includeInactive: true);

        withoutLocked.Should().ContainSingle().Which.Id.Should().Be(active.Id.Value);
        withLocked.Select(option => option.Id).Should().BeEquivalentTo(new[] { active.Id.Value, locked.Id.Value });
        withLocked.Single(option => option.Id == locked.Id.Value).IsLocked.Should().BeTrue();
        withLocked.Single(option => option.Id == active.Id.Value).IsLocked.Should().BeFalse();
    }

    // ---- Inhalt ----------------------------------------------------------

    [Fact]
    public async Task Options_liefert_Name_Kuerzel_Bereich_und_alten_Schluessel()
    {
        var zurich = AddDepartment(3, "ZH", "Umzug Zürich");
        var withDepartment = AddMember("m.muster", "Maria", "Muster", zurich, legacyId: 178);
        withDepartment.ChangeEmployment(abacusNumber: null, initials: "MM", jobFunction: null, managementLevel: null);
        var withoutName = AddMember("z.ohne");

        var list = await ListAsync();

        list.Single(option => option.Id == withDepartment.Id.Value).Should().Be(
            new UserOptionDto(withDepartment.Id.Value, "Maria Muster", "m.muster", "MM", false, zurich.Id.Value, 178));
        list.Single(option => option.Id == withoutName.Id.Value).Should().Be(
            new UserOptionDto(withoutName.Id.Value, "z.ohne", "z.ohne", string.Empty, false, null, null));
    }

    [Fact]
    public async Task Options_sortiert_nach_dem_Benutzernamen_wie_das_Original()
    {
        // Eine Person hat im Altsystem je Standort ein Konto; die Auswahl zeigt den Benutzernamen
        // («Zimmer Anna Bern»), der mit dem Nachnamen beginnt (usp_COMM_GetUser: Nachname, Vorname).
        AddMember("Zimmer Anna Bern", "Anna", "Zimmer");
        AddMember("Abt Zoe", "Zoe", "Abt");
        AddMember("Zimmer Anna", "Anna", "Zimmer");
        AddMember("mitte");

        var list = await ListAsync();

        list.Select(option => option.UserName).Should().Equal("Abt Zoe", "mitte", "Zimmer Anna", "Zimmer Anna Bern");
    }

    [Fact]
    public async Task Options_enthaelt_weder_Adresse_noch_Kontakt_noch_Rechte()
    {
        var member = AddMember("m.muster", "Maria", "Muster");
        member.ChangeContact("031 000 00 00", null, null, "Musterweg 1", "3000", "Bern");

        var json = JsonSerializer.Serialize(await ListAsync());

        json.Should().NotContain("example.ch").And.NotContain("000 00 00").And.NotContain("Musterweg");
        typeof(UserOptionDto).GetProperties().Select(property => property.Name).Should().BeEquivalentTo(
            "Id", "DisplayName", "UserName", "Initials", "IsLocked", "DepartmentId", "LegacyId",
            "IsFieldStaff", "IsMiddleman", "CanLockCustomers", "CanTransferOrders", "IsDeleted", "IsCompanyMember");
    }
}
