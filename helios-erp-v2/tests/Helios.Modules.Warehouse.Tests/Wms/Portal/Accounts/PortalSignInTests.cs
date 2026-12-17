#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Security;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Accounts;

/// <summary>Anmelden, Sperre nach Fehlversuchen und Prüfung der Sitzung (WR-P06, WR-P07; Fehler S5, S10 des Originals).</summary>
public sealed class PortalSignInTests
{
    private readonly PortalAccountsTestKit _kit = new();

    private SignInPortalHandler Handler() => new(_kit.Store, _kit.Hasher, _kit.Clock, _kit.Settings);

    private PortalSessionAuthenticator Authenticator() => new(_kit.Store, _kit.Clock, _kit.Settings);

    private static string? Code(FluentResults.IResultBase result) => PortalAccountsTestKit.CodeOf(result);

    [Fact]
    public async Task Anmelden_mit_richtigem_Passwort_startet_eine_Sitzung_und_liefert_das_Token_nur_einmal()
    {
        var account = _kit.Account("anna@example.test");

        var result = await Handler().Handle(new SignInPortal("ANNA@example.test ", PortalAccountsTestKit.Password, "10.0.0.1", "Browser"), default);

        result.IsSuccess.Should().BeTrue();
        SessionTokens.HasValidFormat(result.Value.SessionToken).Should().BeTrue();
        var session = _kit.Store.Sessions.Should().ContainSingle().Subject;
        session.TokenHash.Should().Be(SessionTokens.Hash(result.Value.SessionToken), "gespeichert wird nur der Hash (S5)");
        session.TenantId.Should().Be(PortalAccountsTestKit.TenantId);
        result.Value.Session.ClientNumber.Should().Be(4711);
        result.Value.Session.Functions.Should().Contain(PortalFunctions.UsersList);
        account.LastSignInAt.Should().Be(PortalAccountsTestKit.Now);
        _kit.EventKinds(account).Should().Contain(PortalEventKinds.SignIn);
        _kit.Store.Saves.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Unbekannte_E_Mail_und_falsches_Passwort_ergeben_dieselbe_Antwort()
    {
        _kit.Account("anna@example.test");

        var unknown = await Handler().Handle(new SignInPortal("niemand@example.test", PortalAccountsTestKit.Password, "10.0.0.1", "Browser"), default);
        var wrong = await Handler().Handle(new SignInPortal("anna@example.test", "falsch-falsch-falsch", "10.0.0.1", "Browser"), default);

        unknown.IsFailed.Should().BeTrue();
        wrong.IsFailed.Should().BeTrue();
        unknown.Errors.Single().Should().BeOfType<UnauthorizedError>();
        wrong.Errors.Single().Should().BeOfType<UnauthorizedError>();
        unknown.Errors.Single().Message.Should().Be(wrong.Errors.Single().Message);
        Code(unknown).Should().Be(Code(wrong));
    }

    [Fact]
    public async Task Nach_fuenf_Fehlversuchen_ist_das_Konto_gesperrt_auch_fuer_das_richtige_Passwort()
    {
        // Original S10: der Endpunkt /Token prüfte die Sperre nicht; hier gilt sie für jeden Weg der Anmeldung.
        var account = _kit.Account("anna@example.test");

        for (var attempt = 0; attempt < _kit.Settings.MaxFailedSignIns; attempt++)
        {
            await Handler().Handle(new SignInPortal("anna@example.test", "falsch-falsch-falsch", "10.0.0.1", "Browser"), default);
        }

        account.LockedOutUntil.Should().Be(PortalAccountsTestKit.Now.Add(_kit.Settings.LockoutDuration));
        _kit.EventKinds(account).Should().Contain(PortalEventKinds.LockedOut);

        var correct = await Handler().Handle(new SignInPortal("anna@example.test", PortalAccountsTestKit.Password, "10.0.0.1", "Browser"), default);

        correct.IsFailed.Should().BeTrue();
        _kit.Store.Sessions.Should().BeEmpty();

        _kit.Clock.UtcNow = PortalAccountsTestKit.Now.Add(_kit.Settings.LockoutDuration).AddSeconds(1);
        var later = await Handler().Handle(new SignInPortal("anna@example.test", PortalAccountsTestKit.Password, "10.0.0.1", "Browser"), default);
        later.IsSuccess.Should().BeTrue("die Sperre nach Fehlversuchen ist zeitlich");
    }

    [Fact]
    public async Task Ein_Fehlversuch_wird_sofort_gespeichert_weil_der_gescheiterte_Befehl_nichts_speichert()
    {
        var account = _kit.Account("anna@example.test");

        await Handler().Handle(new SignInPortal("anna@example.test", "falsch-falsch-falsch", "10.0.0.1", "Browser"), default);

        account.FailedSignIns.Should().Be(1);
        _kit.Store.Saves.Should().Be(1);
    }

    [Fact]
    public async Task Ein_Versionskonflikt_beim_Zaehlen_wird_wiederholt()
    {
        var account = _kit.Account("anna@example.test");
        _kit.Store.FailNextSaves = 1;

        var result = await Handler().Handle(new SignInPortal("anna@example.test", "falsch-falsch-falsch", "10.0.0.1", "Browser"), default);

        result.IsFailed.Should().BeTrue();
        _kit.Store.Saves.Should().Be(1);
        account.FailedSignIns.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Gesperrtes_Portal_des_Lagerkunden_verhindert_die_Anmeldung_mit_derselben_Meldung()
    {
        _kit.Account("anna@example.test");
        _kit.EnablePortal(PortalAccountsTestKit.ClientId, enabled: false);

        var result = await Handler().Handle(new SignInPortal("anna@example.test", PortalAccountsTestKit.Password, "10.0.0.1", "Browser"), default);

        result.IsFailed.Should().BeTrue();
        Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.SignInFailed));
        _kit.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task Eingeladenes_Konto_ohne_Passwort_kann_sich_nicht_anmelden()
    {
        _kit.Account("neu@example.test", withPassword: false);

        var result = await Handler().Handle(new SignInPortal("neu@example.test", string.Empty, "10.0.0.1", "Browser"), default);

        result.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Deaktivierte_Rolle_verhindert_die_Anmeldung()
    {
        _kit.Account("anna@example.test");
        _kit.UserRole.Deactivate(hasActiveAccounts: false);

        var result = await Handler().Handle(new SignInPortal("anna@example.test", PortalAccountsTestKit.Password, "10.0.0.1", "Browser"), default);

        result.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Gueltige_Sitzung_ergibt_das_Konto_mit_Mandant_und_Funktionen_aus_der_Sitzung()
    {
        var account = _kit.Account("anna@example.test");
        var (token, session) = _kit.Session(account);
        _kit.Clock.UtcNow = PortalAccountsTestKit.Now.AddMinutes(5);

        var principal = await Authenticator().AuthenticateAsync(token, countAsActivity: true, default);

        principal.Should().NotBeNull();
        principal!.TenantId.Should().Be(PortalAccountsTestKit.TenantId);
        principal.WmsClientId.Should().Be(PortalAccountsTestKit.ClientId);
        principal.SessionId.Should().Be(session.Id);
        principal.Functions.Should().Contain(PortalFunctions.UsersRead).And.NotContain(PortalFunctions.UsersCreate);
        session.LastSeenAt.Should().Be(PortalAccountsTestKit.Now.AddMinutes(5));
    }

    [Fact]
    public async Task Abfrage_der_Sitzung_verlaengert_sie_nicht()
    {
        var account = _kit.Account("anna@example.test");
        var (token, session) = _kit.Session(account);
        _kit.Clock.UtcNow = PortalAccountsTestKit.Now.AddMinutes(5);

        await Authenticator().AuthenticateAsync(token, countAsActivity: false, default);

        session.LastSeenAt.Should().Be(PortalAccountsTestKit.Now);
    }

    [Fact]
    public async Task Untaetige_Sitzung_endet_nach_der_eingestellten_Zeit()
    {
        // Original S5: Bearer-Token ohne Ablauf.
        var account = _kit.Account("anna@example.test");
        var (token, session) = _kit.Session(account);
        _kit.Clock.UtcNow = PortalAccountsTestKit.Now.Add(_kit.Settings.SessionIdleTimeout).AddMinutes(1);

        var principal = await Authenticator().AuthenticateAsync(token, countAsActivity: true, default);

        principal.Should().BeNull();
        session.EndReason.Should().Be(PortalSessionEndReasons.Expired);
    }

    [Fact]
    public async Task Gesperrtes_Konto_beendet_die_laufende_Sitzung_bei_der_naechsten_Anfrage()
    {
        var account = _kit.Account("anna@example.test");
        var (token, session) = _kit.Session(account);
        account.Lock();

        var principal = await Authenticator().AuthenticateAsync(token, countAsActivity: true, default);

        principal.Should().BeNull();
        session.EndReason.Should().Be(PortalSessionEndReasons.AccessRevoked);
    }

    [Fact]
    public async Task Zeitliche_Sperre_nach_Fehlversuchen_beendet_laufende_Sitzungen_nicht()
    {
        var account = _kit.Account("anna@example.test");
        var (token, session) = _kit.Session(account);
        for (var attempt = 0; attempt < _kit.Settings.MaxFailedSignIns; attempt++)
        {
            account.RecordFailedSignIn(PortalAccountsTestKit.Now, _kit.Settings.MaxFailedSignIns, _kit.Settings.LockoutDuration);
        }

        var principal = await Authenticator().AuthenticateAsync(token, countAsActivity: true, default);

        principal.Should().NotBeNull("sonst könnte jeder mit der E-Mail die Sitzung des Inhabers beenden");
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Token_in_falscher_Form_liest_nichts()
    {
        var principal = await Authenticator().AuthenticateAsync("kein-token", countAsActivity: true, default);

        principal.Should().BeNull();
        _kit.Store.Reads.Should().Be(0);
    }

    [Fact]
    public async Task Abmelden_beendet_die_Sitzung_und_gelingt_auch_ohne_Sitzung()
    {
        var account = _kit.Account("anna@example.test");
        var (_, session) = _kit.Session(account);
        var principal = _kit.SignInAs(account) with { SessionId = session.Id };
        var context = new PortalRequestContext();
        context.Set(principal);

        var signedOut = await new SignOutPortalHandler(context, _kit.Store, _kit.Clock).Handle(new SignOutPortal(), default);
        var anonymous = await new SignOutPortalHandler(new PortalRequestContext(), _kit.Store, _kit.Clock).Handle(new SignOutPortal(), default);

        signedOut.IsSuccess.Should().BeTrue();
        anonymous.IsSuccess.Should().BeTrue();
        session.EndReason.Should().Be(PortalSessionEndReasons.SignedOut);
    }
}
#endif
