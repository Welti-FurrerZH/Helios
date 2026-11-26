using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.SystemAdmin.Tests.Application;

/// <summary>Abfragen der Oberfläche zur laufenden Sitzung und zur Auswahl der Firma.</summary>
public sealed class SessionQueryTests
{
    // ---- Angaben zur Sitzung ---------------------------------------------

    [Fact]
    public async Task GetSessionInfo_ohne_Sitzung_wird_abgelehnt()
    {
        var handler = new GetSessionInfoHandler(new SessionContext(), new AuthOptions());

        var result = await handler.Handle(new GetSessionInfo(), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task GetSessionInfo_gibt_die_Angaben_der_Sitzung_wieder()
    {
        var principal = TestPrincipals.Create(isAdministrator: true);
        var context = new SessionContext();
        context.Set(principal);
        var options = new AuthOptions { EnvironmentLabel = "Test", PasswordMinLength = 14 };

        var result = await new GetSessionInfoHandler(context, options).Handle(new GetSessionInfo(), default);

        result.IsSuccess.Should().BeTrue();
        var info = result.Value;
        info.UserName.Should().Be(principal.UserName);
        info.DisplayName.Should().Be(principal.DisplayName);
        info.CompanyId.Should().Be(principal.CompanyId.Value);
        info.CompanyName.Should().Be(principal.CompanyName);
        info.RoleName.Should().Be(principal.RoleName);
        info.IsAdministrator.Should().BeTrue();
        info.MustChangePassword.Should().BeFalse();
        info.LanguageCode.Should().Be("de-CH");
        info.ExpiresAt.Should().Be(TestPrincipals.ExpiresAt);
        info.EnvironmentLabel.Should().Be("Test");
        info.PasswordMinLength.Should().Be(14);
        info.Department.Should().BeNull("eine Sitzung ohne Bereich nennt keinen");
        info.CurrencyId.Should().BeNull();
        info.IsInvoiceValueDateEditable.Should().BeFalse();
        info.Printer1.Should().BeEmpty();
    }

    [Fact]
    public async Task GetSessionInfo_gibt_Bereich_Waehrung_Valutaschalter_und_Drucker_wieder()
    {
        var departmentId = Helios.Modules.SystemAdmin.Domain.Departments.DepartmentId.New();
        var currency = Guid.NewGuid();
        var principal = TestPrincipals.Create() with
        {
            Department = new SessionDepartment(departmentId, 20, "TR", "Transport"),
            CurrencyId = currency,
            IsInvoiceValueDateEditable = true,
            PeriodClosingDate = new DateOnly(2026, 9, 30),
            Printer1 = "Rot",
            Printer2 = "Blau",
            Printer3 = "Rechnung",
            ExportPath = "/srv/export",
        };
        var context = new SessionContext();
        context.Set(principal);

        var result = await new GetSessionInfoHandler(context, new AuthOptions()).Handle(new GetSessionInfo(), default);

        result.IsSuccess.Should().BeTrue();
        var info = result.Value;
        info.Department.Should().Be(new SessionDepartmentDto(departmentId.Value, 20, "TR", "Transport"));
        info.CurrencyId.Should().Be(currency);
        info.IsInvoiceValueDateEditable.Should().BeTrue();
        info.Printer1.Should().Be("Rot");
        info.Printer2.Should().Be("Blau");
        info.Printer3.Should().Be("Rechnung");
        System.Text.Json.JsonSerializer.Serialize(info).Should().NotContain("/srv/export", "das Verzeichnis bleibt auf dem Server");
    }

    [Fact]
    public async Task GetSessionInfo_liefert_die_Berechtigungen_sortiert()
    {
        var principal = TestPrincipals.Create(permissions:
        [
            "systemadmin.users.view",
            "finance.currencies.view",
            "Zeta.view",
            "system.administrator",
            "finance.currencies.edit",
        ]);
        var context = new SessionContext();
        context.Set(principal);

        var result = await new GetSessionInfoHandler(context, new AuthOptions()).Handle(new GetSessionInfo(), default);

        // Ordinal sortiert: Grossbuchstaben stehen vor Kleinbuchstaben.
        result.Value.Permissions.Should().Equal(
            "Zeta.view",
            "finance.currencies.edit",
            "finance.currencies.view",
            "system.administrator",
            "systemadmin.users.view");
    }

    [Fact]
    public async Task GetSessionInfo_meldet_die_Pflicht_zum_Passwortwechsel()
    {
        var context = new SessionContext();
        context.Set(TestPrincipals.Create(mustChangePassword: true));

        var result = await new GetSessionInfoHandler(context, new AuthOptions()).Handle(new GetSessionInfo(), default);

        result.Value.MustChangePassword.Should().BeTrue();
        result.Value.Permissions.Should().BeEmpty();
    }

    // ---- Firmen der Anmeldung --------------------------------------------

    [Fact]
    public async Task GetLoginCompanies_liefert_nur_Firmen_mit_erlaubter_Anmeldung()
    {
        var world = new IdentityWorld();
        var second = world.AddCompany("Alpha Logistik AG");
        world.AddCompany("Archiv GmbH", isLoginAllowed: false);

        var result = await new GetLoginCompaniesHandler(world.Store).Handle(new GetLoginCompanies(), default);

        result.IsSuccess.Should().BeTrue();
        LoginCompanyDto[] expected =
        [
            new(second.Id.Value, "Alpha Logistik AG"),
            new(world.Company.Id.Value, IdentityWorld.CompanyName),
        ];
        result.Value.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task GetLoginCompanies_ohne_Firmen_liefert_eine_leere_Liste()
    {
        var result = await new GetLoginCompaniesHandler(new FakeIdentityStore()).Handle(new GetLoginCompanies(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    // ---- Hauptmenü -------------------------------------------------------

    [Fact]
    public async Task GetMenu_ohne_Sitzung_wird_abgelehnt()
    {
        var result = await new GetMenuHandler(new SessionContext()).Handle(new GetMenu(), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task GetMenu_ist_leer_solange_die_Sitzung_keine_Rechte_auf_Masken_hat()
    {
        // So sieht die Sitzung eines Benutzers aus, der zuerst sein Passwort ersetzen muss.
        var context = new SessionContext();
        context.Set(TestPrincipals.Create(mustChangePassword: true));

        var result = await new GetMenuHandler(context).Handle(new GetMenu(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Menu.Should().BeEmpty();
    }

    // ---- Sitzung der Anfrage ---------------------------------------------

    [Fact]
    public void SessionContext_haelt_die_Sitzung_bis_sie_geloescht_wird()
    {
        var context = new SessionContext();
        var principal = TestPrincipals.Create();

        context.Current.Should().BeNull();
        context.Set(principal);
        context.Current.Should().BeSameAs(principal);
        context.Clear();
        context.Current.Should().BeNull();
    }

    [Fact]
    public void SessionContext_nimmt_keine_fehlende_Sitzung_an()
    {
        var context = new SessionContext();

        var act = () => context.Set(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void SessionCurrentUser_ohne_Sitzung_ist_nicht_angemeldet_und_hat_keine_Berechtigung()
    {
        var currentUser = new SessionCurrentUser(new SessionContext());

        currentUser.IsAuthenticated.Should().BeFalse();
        currentUser.Id.Should().BeNull();
        currentUser.UserName.Should().BeNull();
        currentUser.TenantId.Should().BeNull();
        currentUser.Permissions.Should().BeEmpty();
        currentUser.HasPermission("systemadmin.users.view").Should().BeFalse();
    }

    [Fact]
    public void SessionCurrentUser_liest_Benutzer_Firma_und_Berechtigungen_aus_der_Sitzung()
    {
        var access = new Dictionary<string, AccessRights>(StringComparer.Ordinal) { ["User"] = AccessRights.Full };
        var principal = TestPrincipals.Create(permissions: ["systemadmin.users.view", "systemadmin.users.edit"], screenAccess: access);
        var context = new SessionContext();
        context.Set(principal);
        var currentUser = new SessionCurrentUser(context);

        currentUser.IsAuthenticated.Should().BeTrue();
        currentUser.Id.Should().Be(principal.UserId);
        currentUser.UserName.Should().Be(principal.UserName);
        currentUser.TenantId.Should().Be(principal.CompanyId);
        string[] expected = ["systemadmin.users.view", "systemadmin.users.edit"];
        currentUser.Permissions.Should().BeEquivalentTo(expected);
        currentUser.HasPermission("systemadmin.users.edit").Should().BeTrue();
        currentUser.HasPermission("systemadmin.users.delete").Should().BeFalse();
        currentUser.HasPermission("SYSTEMADMIN.USERS.EDIT").Should().BeFalse("Berechtigungen werden genau verglichen");
    }

    [Fact]
    public void SessionCurrentUser_folgt_der_Sitzung_der_Anfrage()
    {
        var context = new SessionContext();
        var currentUser = new SessionCurrentUser(context);

        context.Set(TestPrincipals.Create(permissions: ["systemadmin.users.view"]));
        var whileSignedIn = currentUser.HasPermission("systemadmin.users.view");
        context.Clear();

        whileSignedIn.Should().BeTrue();
        currentUser.IsAuthenticated.Should().BeFalse();
        currentUser.HasPermission("systemadmin.users.view").Should().BeFalse();
    }
}
