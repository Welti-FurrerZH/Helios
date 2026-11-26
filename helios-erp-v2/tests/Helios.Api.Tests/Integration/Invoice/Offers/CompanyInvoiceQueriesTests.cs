using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Domain.Companies;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Invoice.Offers;

/// <summary>
/// Angebote der Systemverwaltung an die Rechnung (Entwurf Rechnung 6.3, VR-2): Angaben der Firma ohne
/// das Recht der Maske «Firma», Bereich und Kennzeichen der Benutzer (R-77). Alle Namen sind erfunden.
/// </summary>
public sealed class CompanyInvoiceQueriesTests
{
    private static readonly TenantId CompanyId = new(Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7601"));
    private static readonly DepartmentId Department = DepartmentId.From(Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7602"));

    private readonly ICompanyRepository _companies = Substitute.For<ICompanyRepository>();
    private readonly IUserAdminRepository _users = Substitute.For<IUserAdminRepository>();
    private readonly List<UserOptionRow> _rows = [];

    public CompanyInvoiceQueriesTests()
    {
        _users.ListOptionRowsByIdsAsync(Arg.Any<IReadOnlyCollection<UserId>>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var ids = call.Arg<IReadOnlyCollection<UserId>>();
                return Task.FromResult<IReadOnlyList<UserOptionRow>>(_rows.Where(row => ids.Contains(row.User.Id)).ToList());
            });
    }

    private static ICurrentUser Session(UserId? id, bool authenticated = true, params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(authenticated);
        user.Id.Returns(id);
        user.TenantId.Returns(authenticated ? CompanyId : (TenantId?)null);
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    private User AddUser(string userName, bool canEditValueDate, int? accountingNumber)
    {
        var user = User.Create(UserId.New(), userName, "Vorname", "Muster", $"{userName}@example.org");
        user.ChangeFlags(new UserFlags(false, false, false, false, canEditValueDate));
        user.ChangeEmployment(accountingNumber, null, null, null);
        _rows.Add(new UserOptionRow(user, IsCompanyMember: true, Department));
        return user;
    }

    // ---- Firma -------------------------------------------------------------------------------

    [Fact]
    public async Task Firma_mit_Angaben_fuer_Zahlteil_und_Druck_ohne_Recht_der_Maske_Firma()
    {
        var company = Company.Create(CompanyId, "Muster Transport AG", isLoginAllowed: true);
        company.ChangeProfile(company.ToProfile() with
        {
            Street = " Beispielstrasse ",
            HouseNumber = "7",
            PostalCode = "8000",
            City = "Musterstadt",
            VatNumber = "CHE-000.000.000 MWST",
            PaymentReferencePrefix = "77",
            OmitCustomerInPaymentReference = true,
            IsInvoiceValueDateEditable = true,
        });
        _companies.GetAsync(CompanyId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Company?>(company));
        var handler = new GetCompanyInvoiceProfileHandler(_companies, Session(UserId.New()));

        var profile = await handler.Handle(new GetCompanyInvoiceProfile(), CancellationToken.None);

        profile.Value.Should().BeEquivalentTo(new
        {
            Name = "Muster Transport AG",
            Street = "Beispielstrasse",
            HouseNumber = "7",
            PostalCode = "8000",
            City = "Musterstadt",
            VatNumber = "CHE-000.000.000 MWST",
            QrIban = "",
            PostAccountNumber = (int?)null,
            PaymentReferencePrefix = "77",
            OmitCustomerInPaymentReference = true,
            IsInvoiceValueDateEditable = true,
        });
        profile.Value.ToString().Should().Contain("Muster Transport AG").And.NotContain("QrIban");
    }

    [Fact]
    public async Task Firma_unbekannt_ist_nicht_gefunden_ohne_Anmeldung_abgelehnt()
    {
        var unknown = await new GetCompanyInvoiceProfileHandler(_companies, Session(UserId.New()))
            .Handle(new GetCompanyInvoiceProfile(), CancellationToken.None);
        var anonymous = await new GetCompanyInvoiceProfileHandler(_companies, Session(null, authenticated: false))
            .Handle(new GetCompanyInvoiceProfile(), CancellationToken.None);

        unknown.HasError<NotFoundError>().Should().BeTrue();
        anonymous.HasError<UnauthorizedError>().Should().BeTrue();
    }

    // ---- Benutzer ----------------------------------------------------------------------------

    [Fact]
    public async Task Der_angemeldete_Benutzer_mit_Bereich_Kennzeichen_und_Administrator()
    {
        var anna = AddUser("anna", canEditValueDate: true, accountingNumber: 17);
        var beat = AddUser("beat", canEditValueDate: false, accountingNumber: null);
        var session = Session(anna.Id, true, SystemAdminPermissions.Administrator);

        var own = await new GetUserInvoiceFlagsHandler(_users, session).Handle(new GetUserInvoiceFlags(), CancellationToken.None);
        var other = await new GetUserInvoiceFlagsHandler(_users, session).Handle(new GetUserInvoiceFlags(beat.Id.Value), CancellationToken.None);

        own.Value.Should().Be(new UserInvoiceFlagsDto(anna.Id.Value, Department.Value, IsAdministrator: true, CanEditInvoiceValueDate: true, AbacusNumber: 17));
        other.Value.Should().Be(new UserInvoiceFlagsDto(beat.Id.Value, Department.Value, IsAdministrator: false, CanEditInvoiceValueDate: false, AbacusNumber: null),
            "«Administrator» ist nur für den angemeldeten Benutzer bekannt");
    }

    [Fact]
    public async Task Der_Systembenutzer_eines_Hintergrunddienstes_ist_kein_Benutzer_der_Verwaltung()
    {
        var system = await new GetUserInvoiceFlagsHandler(_users, Session(UserId.Empty)).Handle(new GetUserInvoiceFlags(), CancellationToken.None);
        var unknown = await new GetUserInvoiceFlagsHandler(_users, Session(UserId.New())).Handle(new GetUserInvoiceFlags(), CancellationToken.None);
        var anonymous = await new GetUserInvoiceFlagsHandler(_users, Session(null, authenticated: false)).Handle(new GetUserInvoiceFlags(), CancellationToken.None);

        system.HasError<NotFoundError>().Should().BeTrue("der Adapter macht daraus den leeren Benutzer, statt abzubrechen");
        unknown.HasError<NotFoundError>().Should().BeTrue();
        anonymous.HasError<UnauthorizedError>().Should().BeTrue();
        await _users.DidNotReceive().ListOptionRowsByIdsAsync(
            Arg.Is<IReadOnlyCollection<UserId>>(ids => ids.Contains(UserId.Empty)), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Kennzeichen_mehrerer_Benutzer_gebuendelt_hoechstens_200_Ids()
    {
        var anna = AddUser("anna", canEditValueDate: true, accountingNumber: 17);
        var beat = AddUser("beat", canEditValueDate: false, accountingNumber: 18);
        var handler = new ListUserInvoiceFlagsByIdsHandler(_users, Session(anna.Id, true, SystemAdminPermissions.Administrator));

        var flags = await handler.Handle(new ListUserInvoiceFlagsByIds([beat.Id.Value, Guid.NewGuid(), anna.Id.Value, beat.Id.Value, Guid.Empty]), CancellationToken.None);
        var tooMany = await handler.Handle(new ListUserInvoiceFlagsByIds(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList()), CancellationToken.None);

        flags.Value.Select(flag => (flag.UserId, flag.IsAdministrator, flag.AbacusNumber)).Should().Equal(
            (beat.Id.Value, false, (int?)18),
            (anna.Id.Value, true, (int?)17));
        tooMany.HasError<ValidationError>().Should().BeTrue();
        await _users.Received(1).ListOptionRowsByIdsAsync(Arg.Any<IReadOnlyCollection<UserId>>(), CompanyId, Arg.Any<CancellationToken>());
    }
}
