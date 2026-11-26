using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.SystemAdmin.Tests.Users;

/// <summary>
/// Benutzer für Offerte, Dossier und Auftrag (Vertrag 5, VA-1): Kennzeichen, gelöschte Benutzer
/// auf Verlangen, der einzelne Benutzer nach Id und mehrere Benutzer gebündelt nach Ids.
/// </summary>
public sealed class UserOptionLookupTests
{
    private readonly UserAdminWorld _world = new();

    private ICurrentUser SignedIn() => new StubCurrentUser(_world.Company);

    private static ICurrentUser Anonymous()
    {
        var anonymous = Substitute.For<ICurrentUser>();
        anonymous.IsAuthenticated.Returns(false);
        return anonymous;
    }

    private User AddUser(string userName, string? firstName = null, string? lastName = null)
    {
        var user = User.Create(UserId.New(), userName, firstName, lastName, "person@example.ch");
        _world.Repository.Users.Add(user);
        return user;
    }

    private Membership Assign(User user, TenantId company, DepartmentId? department = null)
    {
        var membership = Membership.Create(MembershipId.New(), user.Id, RoleId.New(), isAdministrator: false, departmentId: department);
        membership.SetTenant(company);
        _world.Repository.Memberships.Add(membership);
        return membership;
    }

    private User AddMember(string userName, DepartmentId? department = null)
    {
        var user = AddUser(userName);
        Assign(user, _world.Company, department);
        return user;
    }

    private Task<FluentResults.Result<IReadOnlyList<UserOptionDto>>> ListAsync(ListUserOptions query) =>
        new ListUserOptionsHandler(_world.Repository, SignedIn()).Handle(query, default);

    private Task<FluentResults.Result<UserOptionDto>> GetAsync(Guid id, ICurrentUser? currentUser = null) =>
        new GetUserOptionHandler(_world.Repository, currentUser ?? SignedIn()).Handle(new GetUserOption(id), default);

    private Task<FluentResults.Result<IReadOnlyList<UserOptionDto>>> ByIdsAsync(IReadOnlyList<Guid> ids, ICurrentUser? currentUser = null) =>
        new ListUserOptionsByIdsHandler(_world.Repository, currentUser ?? SignedIn()).Handle(new ListUserOptionsByIds(ids), default);

    // ---- Kennzeichen und gelöschte Benutzer in der Liste ------------------

    [Fact]
    public async Task Liste_liefert_die_Kennzeichen_der_Zustaendigen_mit_einem_Zugriff()
    {
        var consultant = AddMember("b.berater");
        consultant.ChangeFlags(new UserFlags(
            IsFieldStaff: true,
            CanTransferOrders: true,
            IsMiddleman: true,
            CanLockCustomers: true,
            CanEditInvoiceValueDate: true));
        var clerk = AddMember("s.sachbearbeiter");

        var list = (await ListAsync(new ListUserOptions())).Value;

        var flagged = list.Single(option => option.Id == consultant.Id.Value);
        (flagged.IsFieldStaff, flagged.IsMiddleman, flagged.CanLockCustomers, flagged.CanTransferOrders)
            .Should().Be((true, true, true, true));
        flagged.IsDeleted.Should().BeFalse();
        flagged.IsCompanyMember.Should().BeTrue();
        var plain = list.Single(option => option.Id == clerk.Id.Value);
        (plain.IsFieldStaff, plain.IsMiddleman, plain.CanLockCustomers, plain.CanTransferOrders)
            .Should().Be((false, false, false, false));
        _world.Repository.OptionQueries.Should().Be(1);
    }

    [Fact]
    public async Task Liste_liefert_geloeschte_Benutzer_der_Firma_nur_auf_Verlangen()
    {
        var active = AddMember("a.aktiv");
        var deleted = AddMember("b.geloescht");
        deleted.MarkDeleted(UserAdminWorld.Start, "test");
        var deletedAndLocked = AddMember("c.beides");
        deletedAndLocked.Lock();
        deletedAndLocked.MarkDeleted(UserAdminWorld.Start, "test");
        var formerMember = AddUser("d.ehemalig");
        formerMember.MarkDeleted(UserAdminWorld.Start, "test");
        Assign(formerMember, _world.Company).MarkDeleted(UserAdminWorld.Start, "test");

        var standard = (await ListAsync(new ListUserOptions())).Value;
        var withDeleted = (await ListAsync(new ListUserOptions(IncludeDeleted: true))).Value;
        var everything = (await ListAsync(new ListUserOptions(IncludeInactive: true, IncludeDeleted: true))).Value;

        standard.Select(option => option.Id).Should().Equal(active.Id.Value);
        withDeleted.Select(option => (option.UserName, option.IsDeleted)).Should().Equal(("a.aktiv", false), ("b.geloescht", true));
        everything.Select(option => option.UserName).Should().Equal("a.aktiv", "b.geloescht", "c.beides");
    }

    // ---- Einzelner Benutzer nach Id ----------------------------------------

    [Fact]
    public async Task Einzelner_Benutzer_verlangt_eine_Anmeldung_und_meldet_Unbekannte()
    {
        var member = AddMember("m.muster");

        var anonymous = await GetAsync(member.Id.Value, Anonymous());
        var missing = await GetAsync(Guid.NewGuid());
        var found = await GetAsync(member.Id.Value);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        found.IsSuccess.Should().BeTrue();
        found.Value.UserName.Should().Be("m.muster");
        _world.Repository.OptionQueries.Should().Be(2, "ohne Anmeldung wird nichts gelesen");
    }

    [Fact]
    public async Task Einzelner_Benutzer_mit_Bereich_Kennzeichen_und_altem_Schluessel()
    {
        var zurich = DepartmentId.New();
        var user = User.Create(UserId.New(), "m.muster", "Maria", "Muster", "maria@example.ch", legacyId: 178);
        user.ChangeEmployment(abacusNumber: null, initials: "MM", jobFunction: null, managementLevel: null);
        user.ChangeFlags(new UserFlags(IsFieldStaff: true, CanTransferOrders: false, IsMiddleman: false, CanLockCustomers: true, CanEditInvoiceValueDate: false));
        user.Lock();
        _world.Repository.Users.Add(user);
        Assign(user, _world.Company, zurich);

        var result = await GetAsync(user.Id.Value);

        result.Value.Should().Be(
            new UserOptionDto(user.Id.Value, "Maria Muster", "m.muster", "MM", true, zurich.Value, 178)
            {
                IsFieldStaff = true,
                CanLockCustomers = true,
            });
    }

    [Fact]
    public async Task Einzelner_Benutzer_auch_geloescht_oder_nicht_mehr_in_der_Firma_gekennzeichnet()
    {
        var deleted = AddMember("a.geloescht", DepartmentId.New());
        deleted.MarkDeleted(UserAdminWorld.Start, "test");
        var former = AddUser("b.ehemalig");
        Assign(former, _world.Company, DepartmentId.New()).MarkDeleted(UserAdminWorld.Start, "test");
        var otherCompany = AddUser("c.fremd");
        Assign(otherCompany, _world.OtherCompany, DepartmentId.New());

        var deletedResult = (await GetAsync(deleted.Id.Value)).Value;
        var formerResult = (await GetAsync(former.Id.Value)).Value;
        var otherResult = (await GetAsync(otherCompany.Id.Value)).Value;

        (deletedResult.IsDeleted, deletedResult.IsCompanyMember).Should().Be((true, true));
        deletedResult.DepartmentId.Should().NotBeNull();
        (formerResult.IsDeleted, formerResult.IsCompanyMember, formerResult.DepartmentId).Should().Be((false, false, (Guid?)null));
        (otherResult.IsCompanyMember, otherResult.DepartmentId).Should().Be((false, (Guid?)null));
    }

    [Fact]
    public async Task Einzelner_Benutzer_ohne_Firma_der_Sitzung_ist_keiner_Firma_zugeordnet()
    {
        var member = AddMember("m.muster", DepartmentId.New());

        var result = await GetAsync(member.Id.Value, new StubCurrentUser(null));

        result.IsSuccess.Should().BeTrue();
        (result.Value.IsCompanyMember, result.Value.DepartmentId).Should().Be((false, (Guid?)null));
    }

    // ---- Mehrere Benutzer nach Ids -----------------------------------------

    [Fact]
    public async Task Nach_Ids_verlangt_eine_Anmeldung()
    {
        var member = AddMember("m.muster");

        var result = await ByIdsAsync([member.Id.Value], Anonymous());

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _world.Repository.OptionQueries.Should().Be(0);
    }

    [Fact]
    public async Task Nach_Ids_mit_leerer_Liste_ohne_Datenbankzugriff()
    {
        AddMember("m.muster");

        var result = await ByIdsAsync([]);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        _world.Repository.OptionQueries.Should().Be(0);
    }

    [Fact]
    public async Task Nach_Ids_jeder_Benutzer_einmal_in_der_Reihenfolge_der_Anfrage_mit_einem_Zugriff()
    {
        var first = AddMember("a.erste");
        var second = AddMember("b.zweite");
        var third = AddMember("c.dritte");

        var result = await ByIdsAsync([third.Id.Value, first.Id.Value, third.Id.Value, second.Id.Value, first.Id.Value]);

        result.Value.Select(option => option.UserName).Should().Equal("c.dritte", "a.erste", "b.zweite");
        _world.Repository.OptionQueries.Should().Be(1);
        _world.Repository.LastOptionIds.Should().BeEquivalentTo(new[] { third.Id, first.Id, second.Id });
    }

    [Fact]
    public async Task Nach_Ids_fehlen_unbekannte_und_leere_Ids_ohne_Fehler()
    {
        var member = AddMember("m.muster");

        var result = await ByIdsAsync([Guid.NewGuid(), Guid.Empty, member.Id.Value]);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Id.Should().Be(member.Id.Value);
    }

    [Fact]
    public async Task Nach_Ids_auch_gesperrte_geloeschte_und_ehemalige_Benutzer_gekennzeichnet()
    {
        var locked = AddMember("a.gesperrt");
        locked.Lock();
        var deleted = AddMember("b.geloescht");
        deleted.MarkDeleted(UserAdminWorld.Start, "test");
        var former = AddUser("c.ehemalig");
        Assign(former, _world.Company).MarkDeleted(UserAdminWorld.Start, "test");

        var result = await ByIdsAsync([locked.Id.Value, deleted.Id.Value, former.Id.Value]);

        result.Value.Select(option => (option.UserName, option.IsLocked, option.IsDeleted, option.IsCompanyMember)).Should().Equal(
            ("a.gesperrt", true, false, true),
            ("b.geloescht", false, true, true),
            ("c.ehemalig", false, false, false));
    }

    [Fact]
    public async Task Nach_Ids_mehr_als_die_Obergrenze_wird_abgelehnt_ohne_Datenbankzugriff()
    {
        var member = AddMember("m.muster");
        var tooMany = Enumerable.Range(0, ListUserOptionsByIds.MaxIds).Select(_ => Guid.NewGuid()).Append(member.Id.Value).ToList();
        var exactlyMax = tooMany.Skip(1).ToList();

        var rejected = await ByIdsAsync(tooMany);
        var accepted = await ByIdsAsync(exactlyMax);

        ListUserOptionsByIds.MaxIds.Should().Be(200);
        rejected.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(ListUserOptionsByIds.Ids));
        accepted.Value.Should().ContainSingle().Which.Id.Should().Be(member.Id.Value);
        _world.Repository.OptionQueries.Should().Be(1, "nur die zulässige Anfrage liest");
    }
}
