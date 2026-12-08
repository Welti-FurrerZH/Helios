using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Companies;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Security;

namespace Helios.Modules.SystemAdmin.Tests.Application;

public sealed class SessionAuthenticatorTests
{
    private readonly IdentityWorld _world = new();
    private readonly SessionAuthenticator _authenticator;

    public SessionAuthenticatorTests()
    {
        _authenticator = _world.CreateAuthenticator();
    }

    private void ShouldBeEnded(Session session, string reason)
    {
        session.EndedAt.Should().Be(_world.Clock.UtcNow);
        session.EndReason.Should().Be(reason);
    }

    // ---- Gültige Sitzung -------------------------------------------------

    [Fact]
    public async Task Gueltiges_Token_liefert_die_Sitzung_mit_Benutzer_Firma_und_Rolle()
    {
        var (session, token) = _world.OpenSession();
        _world.Clock.Advance(TimeSpan.FromSeconds(10));

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        principal!.SessionId.Should().Be(session.Id);
        principal.UserId.Should().Be(_world.User.Id);
        principal.UserName.Should().Be(IdentityWorld.UserName);
        principal.DisplayName.Should().Be("Max Muster");
        principal.CompanyId.Should().Be(_world.Company.Id);
        principal.CompanyName.Should().Be(IdentityWorld.CompanyName);
        principal.RoleId.Should().Be(_world.Role.Id);
        principal.RoleName.Should().Be(IdentityWorld.RoleName);
        principal.IsAdministrator.Should().BeFalse();
        principal.MustChangePassword.Should().BeFalse();
        principal.LanguageCode.Should().Be(User.DefaultLanguageCode);
        principal.ExpiresAt.Should().Be(_world.Clock.UtcNow.Add(_world.Options.SessionIdleTimeout));
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Gueltiges_Token_liefert_Berechtigungen_und_Rechte_je_Maske()
    {
        var (_, token) = _world.OpenSession();

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        string[] expectedPermissions =
        [
            "finance.currencies.view",
            "finance.currencies.edit",
            "finance.currencies.delete",
            "systemadmin.users.view",
        ];
        principal!.Permissions.Should().BeEquivalentTo(expectedPermissions);
        principal.ScreenAccess.Count.Should().Be(2);
        principal.ScreenAccess[IdentityWorld.CurrencyScreen].Should().Be(AccessRights.Full);
        principal.ScreenAccess[IdentityWorld.UserScreen].Should().Be(IdentityWorld.ReadOnlyRights);
    }

    [Fact]
    public async Task Pflicht_zum_Passwortwechsel_nimmt_der_Sitzung_alle_Rechte()
    {
        var (_, token) = _world.OpenSession();
        _world.Membership.Change(_world.Role.Id, isAdministrator: true);
        _world.User.SetPassword(FakePasswordHasher.Current(IdentityWorld.Password), mustChange: true, IdentityWorld.Start);

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        principal!.MustChangePassword.Should().BeTrue();
        principal.Permissions.Should().BeEmpty();
        principal.ScreenAccess.Count.Should().Be(0);
    }

    [Fact]
    public async Task Geaenderte_Rechte_der_Rolle_wirken_bei_der_naechsten_Anfrage()
    {
        var (_, token) = _world.OpenSession();
        _world.Role.SetAccess(IdentityWorld.CurrencyScreen, AccessRights.None);
        _world.Membership.Change(_world.Role.Id, isAdministrator: true);

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        string[] expected = [SystemAdminPermissions.Users.View, SystemAdminPermissions.Administrator];
        principal!.Permissions.Should().BeEquivalentTo(expected);
        principal.IsAdministrator.Should().BeTrue();
    }

    // ---- Unbrauchbares Token ---------------------------------------------

    [Fact]
    public async Task Fehlerhaft_geformtes_Token_liefert_null_ohne_den_Speicher_zu_beruehren()
    {
        _world.OpenSession();
        string?[] malformed =
        [
            null,
            string.Empty,
            " ",
            "kurz",
            new string('A', SessionTokens.TokenLength - 1),
            new string('A', SessionTokens.TokenLength + 1),
            new string('!', SessionTokens.TokenLength),
            new string('A', SessionTokens.TokenLength - 1) + "+",
            new string('A', SessionTokens.TokenLength - 1) + "/",
            new string('A', SessionTokens.TokenLength - 1) + "ä",
        ];

        foreach (var token in malformed)
        {
            var principal = await _authenticator.AuthenticateAsync(token, default);

            principal.Should().BeNull("«{0}» hat nicht die Form eines Tokens", token ?? "(null)");
        }

        _world.Store.Calls.Should().Be(0, "mit einem unförmigen Wert wird gar nicht erst gesucht");
    }

    [Fact]
    public async Task Unbekanntes_Token_liefert_null()
    {
        _world.OpenSession();
        var (unknownToken, _) = SessionTokens.Create();

        var principal = await _authenticator.AuthenticateAsync(unknownToken, default);

        principal.Should().BeNull();
        _world.Store.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task Der_Hash_eines_Tokens_gilt_nicht_selbst_als_Token()
    {
        var (session, _) = _world.OpenSession();

        var principal = await _authenticator.AuthenticateAsync(session.TokenHash, default);

        principal.Should().BeNull("wer die Tabelle lesen kann, darf damit keine Sitzung übernehmen");
    }

    // ---- Beendete und abgelaufene Sitzungen ------------------------------

    [Fact]
    public async Task Beendete_Sitzung_liefert_null_und_bleibt_unveraendert()
    {
        var (session, token) = _world.OpenSession();
        session.End(IdentityWorld.Start.AddMinutes(5), SessionEndReason.SignedOut);
        _world.Clock.Advance(TimeSpan.FromMinutes(10));

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().BeNull();
        session.EndedAt.Should().Be(IdentityWorld.Start.AddMinutes(5));
        session.EndReason.Should().Be(SessionEndReason.SignedOut);
        _world.Store.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task Sitzung_ueber_der_Leerlaufzeit_liefert_null_und_endet_mit_Grund_expired()
    {
        var (session, token) = _world.OpenSession();
        _world.Clock.Advance(_world.Options.SessionIdleTimeout + TimeSpan.FromSeconds(1));

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().BeNull();
        ShouldBeEnded(session, SessionEndReason.Expired);
        _world.Store.SaveCount.Should().Be(1, "das Ende der Sitzung muss gespeichert sein");
    }

    [Fact]
    public async Task Sitzung_kurz_vor_Ablauf_der_Leerlaufzeit_gilt_noch()
    {
        var (session, token) = _world.OpenSession();
        _world.Clock.Advance(_world.Options.SessionIdleTimeout - TimeSpan.FromSeconds(1));

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Abgelaufene_Sitzung_bleibt_auch_bei_weiteren_Anfragen_ungueltig_und_wird_nur_einmal_beendet()
    {
        var (session, token) = _world.OpenSession();
        _world.Clock.Advance(_world.Options.SessionIdleTimeout + TimeSpan.FromSeconds(1));
        await _authenticator.AuthenticateAsync(token, default);
        var endedAt = session.EndedAt;
        _world.Clock.Advance(TimeSpan.FromMinutes(1));

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().BeNull();
        session.EndedAt.Should().Be(endedAt);
        _world.Store.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task Sitzung_nach_dem_spaetesten_Ende_liefert_trotz_Aktivitaet_null_und_endet_mit_Grund_expired()
    {
        var (session, token) = _world.OpenSession();

        // Die Sitzung war bis kurz vor ihrem spätesten Ende in Gebrauch.
        session.Touch(session.ExpiresAt.AddMinutes(-10), TimeSpan.Zero).Should().BeTrue();

        _world.Clock.UtcNow = session.ExpiresAt.AddMinutes(-5);
        var before = await _authenticator.AuthenticateAsync(token, default);
        before.Should().NotBeNull();
        before!.ExpiresAt.Should().Be(session.ExpiresAt, "das späteste Ende liegt vor dem Ende der Leerlaufzeit");
        var saves = _world.Store.SaveCount;

        _world.Clock.UtcNow = session.ExpiresAt.AddSeconds(1);
        var after = await _authenticator.AuthenticateAsync(token, default);

        after.Should().BeNull();
        ShouldBeEnded(session, SessionEndReason.Expired);
        _world.Store.SaveCount.Should().Be(saves + 1);
    }

    // ---- Entzogener Zugang -----------------------------------------------

    [Fact]
    public async Task Nach_der_Anmeldung_gesperrter_Benutzer_verliert_die_Sitzung_mit_Grund_access_revoked()
    {
        var (session, token) = _world.OpenSession();
        _world.Clock.Advance(TimeSpan.FromMinutes(3));
        _world.User.Lock();

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().BeNull();
        ShouldBeEnded(session, SessionEndReason.AccessRevoked);
        _world.Store.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task Entfernte_Zuordnung_zur_Firma_beendet_die_Sitzung_mit_Grund_access_revoked()
    {
        var (session, token) = _world.OpenSession();
        _world.Clock.Advance(TimeSpan.FromMinutes(3));
        _world.Store.Memberships.Remove(_world.Membership);

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().BeNull();
        ShouldBeEnded(session, SessionEndReason.AccessRevoked);
        _world.Store.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task Entfernte_Zuordnung_laesst_die_Sitzung_in_einer_anderen_Firma_bestehen()
    {
        var secondCompany = _world.AddCompany("Muster Lager AG");
        var secondRole = _world.AddRole(secondCompany, "Lager", (IdentityWorld.UserScreen, AccessRights.Full));
        _world.AddMembership(_world.User, secondCompany, secondRole);
        var (first, firstToken) = _world.OpenSession();
        var (second, secondToken) = _world.OpenSession(company: secondCompany);
        _world.Store.Memberships.Remove(_world.Membership);

        var inFirstCompany = await _authenticator.AuthenticateAsync(firstToken, default);
        var inSecondCompany = await _authenticator.AuthenticateAsync(secondToken, default);

        inFirstCompany.Should().BeNull();
        first.EndReason.Should().Be(SessionEndReason.AccessRevoked);
        inSecondCompany.Should().NotBeNull();
        inSecondCompany!.CompanyId.Should().Be(secondCompany.Id);
        inSecondCompany.RoleName.Should().Be("Lager");
        second.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Entfernte_Rolle_beendet_die_Sitzung()
    {
        var (session, token) = _world.OpenSession();
        _world.Store.Roles.Remove(_world.Role);

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().BeNull();
        ShouldBeEnded(session, SessionEndReason.AccessRevoked);
    }

    [Fact]
    public async Task Firma_ohne_erlaubte_Anmeldung_beendet_die_Sitzung()
    {
        var (session, token) = _world.OpenSession();
        _world.Company.Change(IdentityWorld.CompanyName, isLoginAllowed: false);

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().BeNull();
        ShouldBeEnded(session, SessionEndReason.AccessRevoked);
    }

    [Fact]
    public async Task Geloeschter_Benutzer_verliert_die_Sitzung()
    {
        var (session, token) = _world.OpenSession();
        _world.User.MarkDeleted(_world.Clock.UtcNow, "a.admin");

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().BeNull();
        ShouldBeEnded(session, SessionEndReason.AccessRevoked);
    }

    // ---- Letzte Aktivität ------------------------------------------------

    [Fact]
    public async Task Letzte_Aktivitaet_wird_erst_nach_mehr_als_einer_Minute_nachgefuehrt_und_gespeichert()
    {
        var (session, token) = _world.OpenSession();

        _world.Clock.UtcNow = IdentityWorld.Start.AddSeconds(30);
        (await _authenticator.AuthenticateAsync(token, default)).Should().NotBeNull();
        _world.Clock.UtcNow = IdentityWorld.Start.AddSeconds(59);
        (await _authenticator.AuthenticateAsync(token, default)).Should().NotBeNull();

        session.LastSeenAt.Should().Be(IdentityWorld.Start, "innerhalb der ersten Minute wird nicht geschrieben");
        _world.Store.SaveCount.Should().Be(0);

        _world.Clock.UtcNow = IdentityWorld.Start.AddSeconds(61);
        (await _authenticator.AuthenticateAsync(token, default)).Should().NotBeNull();

        session.LastSeenAt.Should().Be(IdentityWorld.Start.AddSeconds(61));
        _world.Store.SaveCount.Should().Be(1);

        // Die Frist beginnt mit dem letzten Vermerk neu.
        _world.Clock.UtcNow = IdentityWorld.Start.AddSeconds(100);
        (await _authenticator.AuthenticateAsync(token, default)).Should().NotBeNull();

        session.LastSeenAt.Should().Be(IdentityWorld.Start.AddSeconds(61));
        _world.Store.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task Regelmaessige_Aktivitaet_haelt_die_Sitzung_ueber_die_Leerlaufzeit_hinaus_offen()
    {
        var (session, token) = _world.OpenSession();
        var step = TimeSpan.FromMinutes(_world.Options.SessionIdleMinutes / 2.0);

        for (var request = 1; request <= 4; request++)
        {
            _world.Clock.Advance(step);

            (await _authenticator.AuthenticateAsync(token, default)).Should().NotBeNull();
        }

        session.EndedAt.Should().BeNull();
        session.LastSeenAt.Should().Be(_world.Clock.UtcNow);
    }

    // ---- Bereich und Vorgaben der Firma ------------------------------------

    [Fact]
    public async Task Sitzung_ohne_Bereich_hat_keinen_und_liest_dafuer_nichts()
    {
        var (session, token) = _world.OpenSession();

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        principal!.Department.Should().BeNull();
        principal.CurrencyId.Should().BeNull();
        principal.IsInvoiceValueDateEditable.Should().BeFalse();
        principal.PeriodClosingDate.Should().BeNull();
        principal.Printer1.Should().BeEmpty();
        principal.Printer2.Should().BeEmpty();
        principal.Printer3.Should().BeEmpty();
        principal.ExportPath.Should().BeEmpty();
        _world.Store.DepartmentReads.Should().Be(0, "eine Zuordnung ohne Bereich kostet keinen Lesezugriff");
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Sitzung_traegt_den_Bereich_der_Zuordnung_und_liest_ihn_genau_einmal()
    {
        var department = _world.AddDepartment(_world.Company, 20, "TR", "Transport");
        _world.Membership.ChangeDepartment(department.Id);
        var (_, token) = _world.OpenSession();

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        principal!.Department.Should().Be(new SessionDepartment(department.Id, 20, "TR", "Transport"));
        _world.Store.DepartmentReads.Should().Be(1);
    }

    [Fact]
    public async Task Sitzung_mit_geloeschtem_Bereich_bleibt_gueltig_und_hat_keinen_Bereich()
    {
        var department = _world.AddDepartment(_world.Company, 20, "TR", "Transport", @"\\server\transport");
        _world.Membership.ChangeDepartment(department.Id);
        department.MarkDeleted(_world.Clock.UtcNow, "test");
        SetCompany(profile => profile with { SavePath = @"\\server\firma" });
        var (session, token) = _world.OpenSession();

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull("ein gelöschter Bereich sperrt niemanden aus");
        principal!.Department.Should().BeNull();
        principal.ExportPath.Should().Be(@"\\server\firma", "ohne Bereich gilt das Verzeichnis der Firma");
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Sitzung_findet_den_Bereich_einer_anderen_Firma_nicht()
    {
        var otherCompany = _world.AddCompany("Muster Lager AG");
        var foreign = _world.AddDepartment(otherCompany, 30, "FR", "Fremd");
        _world.Membership.ChangeDepartment(foreign.Id);
        var (_, token) = _world.OpenSession();

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        principal!.Department.Should().BeNull();
    }

    [Fact]
    public async Task Sitzung_traegt_Waehrung_Valutaschalter_und_Periodenabschluss_der_Firma()
    {
        var currency = Guid.NewGuid();
        var closing = new DateOnly(2026, 9, 30);
        SetCompany(profile => profile with
        {
            CurrencyId = currency,
            IsInvoiceValueDateEditable = true,
            PeriodClosingDate = closing,
        });
        var (_, token) = _world.OpenSession();

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        principal!.CurrencyId.Should().Be(currency);
        principal.IsInvoiceValueDateEditable.Should().BeTrue();
        principal.PeriodClosingDate.Should().Be(closing);
    }

    [Fact]
    public async Task Drucker_der_Zuordnung_gehen_vor_sonst_gilt_je_Drucker_der_der_Firma()
    {
        SetCompany(profile => profile with
        {
            RedPaperPrinter = "Firma Rot",
            BluePaperPrinter = "Firma Blau",
            InvoicePrinter = string.Empty,
        });
        _world.Membership.ChangePrinters("Eigener 1", null, "   ");
        var (_, token) = _world.OpenSession();

        var principal = await _authenticator.AuthenticateAsync(token, default);

        principal.Should().NotBeNull();
        principal!.Printer1.Should().Be("Eigener 1", "der Drucker der Zuordnung geht vor");
        principal.Printer2.Should().Be("Firma Blau", "ohne eigenen Drucker gilt der der Firma");
        principal.Printer3.Should().BeEmpty("weder Zuordnung noch Firma nennen einen");
    }

    [Fact]
    public async Task Verzeichnis_des_Bereichs_geht_vor_sonst_gilt_das_der_Firma()
    {
        SetCompany(profile => profile with { SavePath = @"\\server\firma" });
        var withPath = _world.AddDepartment(_world.Company, 20, "TR", "Transport", @"\\server\transport");
        var withoutPath = _world.AddDepartment(_world.Company, 21, "LA", "Lager");
        var (_, token) = _world.OpenSession();

        _world.Membership.ChangeDepartment(withPath.Id);
        var own = await _authenticator.AuthenticateAsync(token, default);
        _world.Membership.ChangeDepartment(withoutPath.Id);
        var fallback = await _authenticator.AuthenticateAsync(token, default);

        own!.ExportPath.Should().Be(@"\\server\transport");
        fallback!.ExportPath.Should().Be(@"\\server\firma");
        fallback.Department!.Name.Should().Be("Lager", "ein geänderter Bereich wirkt ab der nächsten Anfrage");
    }

    [Fact]
    public async Task Anmeldung_liefert_Bereich_Waehrung_und_Drucker_aber_kein_Verzeichnis()
    {
        var currency = Guid.NewGuid();
        SetCompany(profile => profile with
        {
            CurrencyId = currency,
            IsInvoiceValueDateEditable = true,
            InvoicePrinter = "Firma Rechnung",
            SavePath = @"\\server\firma",
        });
        var department = _world.AddDepartment(_world.Company, 20, "TR", "Transport", @"\\server\transport");
        _world.Membership.ChangeDepartment(department.Id);
        _world.Membership.ChangePrinters("Eigener 1", null, null);

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), default);

        result.IsSuccess.Should().BeTrue();
        var info = result.Value.Session;
        info.Department.Should().Be(new SessionDepartmentDto(department.Id.Value, 20, "TR", "Transport"));
        info.CurrencyId.Should().Be(currency);
        info.IsInvoiceValueDateEditable.Should().BeTrue();
        info.Printer1.Should().Be("Eigener 1");
        info.Printer2.Should().BeEmpty();
        info.Printer3.Should().Be("Firma Rechnung");

        // Pfade des Dateisystems gehen nie an die Oberfläche.
        typeof(SessionInfoDto).GetProperties().Select(property => property.Name)
            .Should().NotContain(name => name.Contains("Path", StringComparison.OrdinalIgnoreCase));
        System.Text.Json.JsonSerializer.Serialize(info).Should().NotContain("server");
    }

    /// <summary>Ändert einzelne Angaben der Firma der Testwelt.</summary>
    private void SetCompany(Func<CompanyProfile, CompanyProfile> change) =>
        _world.Company.ChangeProfile(change(_world.Company.ToProfile()));
}
