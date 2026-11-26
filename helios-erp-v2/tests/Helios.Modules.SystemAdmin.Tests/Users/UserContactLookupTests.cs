using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.SystemAdmin.Tests.Users;

/// <summary>Kontaktangaben der Benutzer für Dokumente (Reg. C-051): nur Anmeldung, gebündelt nach Ids.</summary>
public sealed class UserContactLookupTests
{
    private readonly UserAdminWorld _world = new();

    private ICurrentUser SignedIn() => new StubCurrentUser(_world.Company);

    private User AddMember(string userName, string firstName, string lastName, string email)
    {
        var user = User.Create(UserId.New(), userName, firstName, lastName, email);
        _world.Repository.Users.Add(user);
        var membership = Membership.Create(MembershipId.New(), user.Id, RoleId.New(), isAdministrator: false, departmentId: null);
        membership.SetTenant(_world.Company);
        _world.Repository.Memberships.Add(membership);
        return user;
    }

    private Task<FluentResults.Result<IReadOnlyList<UserContactDto>>> ByIdsAsync(IReadOnlyList<Guid> ids, ICurrentUser? currentUser = null) =>
        new ListUserContactsByIdsHandler(_world.Repository, currentUser ?? SignedIn()).Handle(new ListUserContactsByIds(ids), default);

    [Fact]
    public async Task Liefert_Name_und_E_Mail_in_der_Reihenfolge_der_Anfrage_ohne_Doppel()
    {
        var anna = AddMember("anna", "Anna", "Beispiel", "anna@example.ch");
        var beat = AddMember("beat", "Beat", "Muster", "beat@example.ch");

        var result = await ByIdsAsync([beat.Id.Value, anna.Id.Value, beat.Id.Value, Guid.NewGuid(), Guid.Empty]);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(contact => contact.Id).Should().Equal(beat.Id.Value, anna.Id.Value);
        result.Value[1].FirstName.Should().Be("Anna");
        result.Value[1].LastName.Should().Be("Beispiel");
        result.Value[1].Email.Should().Be("anna@example.ch");
        result.Value[1].IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Liefert_Kuerzel_und_Funktion_ohne_Kuerzel_leer()
    {
        var anna = AddMember("anna", "Anna", "Beispiel", "anna@example.ch");
        anna.ChangeEmployment(abacusNumber: null, initials: "AB", jobFunction: "Umzugsberaterin", managementLevel: null);
        var beat = AddMember("beat", "Beat", "Muster", "beat@example.ch");

        var result = await ByIdsAsync([anna.Id.Value, beat.Id.Value]);

        result.IsSuccess.Should().BeTrue();
        result.Value[0].Initials.Should().Be("AB");
        result.Value[0].JobFunction.Should().Be("Umzugsberaterin");
        result.Value[1].Initials.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Anmeldung_abgelehnt()
    {
        var anonymous = Substitute.For<ICurrentUser>();
        anonymous.IsAuthenticated.Returns(false);

        var result = await ByIdsAsync([Guid.NewGuid()], anonymous);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Mehr_als_200_Ids_sind_ein_Eingabefehler_leere_Liste_ergibt_nichts()
    {
        var tooMany = Enumerable.Range(0, ListUserContactsByIds.MaxIds + 1).Select(_ => Guid.NewGuid()).ToList();

        var rejected = await ByIdsAsync(tooMany);
        var empty = await ByIdsAsync([]);

        rejected.IsFailed.Should().BeTrue();
        rejected.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        empty.IsSuccess.Should().BeTrue();
        empty.Value.Should().BeEmpty();
    }
}
