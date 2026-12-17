#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Accounts;

/// <summary>
/// «Passwort vergessen», Passwort über den Link setzen, Einladung annehmen, eigenes Passwort ändern (WR-P02, WR-P04,
/// WR-P05, WR-P08; Fehler S3 und WF-P19 des Originals).
/// </summary>
public sealed class PortalPasswordTests
{
    private const string NewPassword = "Neues-Passwort-2027!";

    private readonly PortalAccountsTestKit _kit = new();

    private RequestPortalPasswordResetHandler Request() => new(_kit.Store, _kit.Clock);

    private ConfirmPortalPasswordResetHandler Confirm() => new(_kit.Store, _kit.Hasher, _kit.Clock, _kit.Settings);

    private AcceptPortalInvitationHandler Accept() => new(_kit.Store, _kit.Hasher, _kit.Clock, _kit.Settings);

    private static string? Code(FluentResults.IResultBase result) => PortalAccountsTestKit.CodeOf(result);

    [Fact]
    public async Task Passwort_vergessen_mit_unbekannter_E_Mail_antwortet_wie_mit_bekannter()
    {
        // Original WF-P19: Fehler 500 bei unbekannter E-Mail; S3: Token in der Antwort.
        var result = await Request().Handle(new RequestPortalPasswordReset("niemand@example.test"), default);

        result.IsSuccess.Should().BeTrue();
        _kit.Store.Notifications.Should().BeEmpty();
        _kit.Store.Tokens.Should().BeEmpty();
    }

    [Fact]
    public async Task Passwort_vergessen_legt_nur_eine_Mail_in_die_Ausgangsliste_der_Link_entsteht_beim_Versand()
    {
        var account = _kit.Account("anna@example.test");

        var result = await Request().Handle(new RequestPortalPasswordReset("Anna@Example.test"), default);

        result.IsSuccess.Should().BeTrue();
        var mail = _kit.Store.Notifications.Should().ContainSingle().Subject;
        mail.Kind.Should().Be(PortalNotificationKind.PasswordReset);
        mail.AccountId.Should().Be(account.Id);
        _kit.Store.Tokens.Should().BeEmpty("kein Klartext-Token vor dem Versand (E-P5)");
        _kit.EventKinds(account).Should().Contain(PortalEventKinds.PasswordResetRequested);
    }

    [Fact]
    public async Task Hoechstens_drei_Anfragen_je_Stunde_und_Konto()
    {
        _kit.Account("anna@example.test");

        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await Request().Handle(new RequestPortalPasswordReset("anna@example.test"), default)).IsSuccess.Should().BeTrue();
        }

        _kit.Store.Notifications.Should().HaveCount(PortalAccountLimits.PasswordResetRequestsPerHour);

        _kit.Clock.UtcNow = PortalAccountsTestKit.Now.AddHours(1).AddMinutes(1);
        await Request().Handle(new RequestPortalPasswordReset("anna@example.test"), default);
        _kit.Store.Notifications.Should().HaveCount(PortalAccountLimits.PasswordResetRequestsPerHour + 1);
    }

    [Fact]
    public async Task Eingeladenes_Konto_erhaelt_statt_des_Links_eine_neue_Einladung()
    {
        _kit.Account("neu@example.test", withPassword: false);

        await Request().Handle(new RequestPortalPasswordReset("neu@example.test"), default);

        _kit.Store.Notifications.Should().ContainSingle().Which.Kind.Should().Be(PortalNotificationKind.Invitation);
    }

    [Fact]
    public async Task Gesperrtes_Konto_und_gesperrtes_Portal_erhalten_keine_Mail()
    {
        var locked = _kit.Account("gesperrt@example.test");
        locked.Lock();
        _kit.Account("anderer@example.test", clientId: PortalAccountsTestKit.OtherClientId);
        _kit.EnablePortal(PortalAccountsTestKit.OtherClientId, enabled: false);

        await Request().Handle(new RequestPortalPasswordReset("gesperrt@example.test"), default);
        await Request().Handle(new RequestPortalPasswordReset("anderer@example.test"), default);

        _kit.Store.Notifications.Should().BeEmpty();
    }

    [Fact]
    public async Task Link_setzt_das_Passwort_beendet_alle_Sitzungen_und_verfaellt()
    {
        var account = _kit.Account("anna@example.test");
        var (_, session) = _kit.Session(account);
        var (token, link) = _kit.Link(account, PortalTokenPurpose.PasswordReset);
        var (_, older) = _kit.Link(account, PortalTokenPurpose.PasswordReset, PortalAccountsTestKit.Now.AddMinutes(-5));

        var result = await Confirm().Handle(new ConfirmPortalPasswordReset(token, NewPassword), default);

        result.IsSuccess.Should().BeTrue();
        _kit.Hasher.Verify(account.PasswordHash!, NewPassword).Should().BeTrue();
        link.UsedAt.Should().Be(PortalAccountsTestKit.Now);
        older.RevokedAt.Should().Be(PortalAccountsTestKit.Now);
        session.EndReason.Should().Be(PortalSessionEndReasons.PasswordChanged);
        _kit.Store.Notifications.Should().ContainSingle(mail => mail.Kind == PortalNotificationKind.PasswordChanged);

        var again = await Confirm().Handle(new ConfirmPortalPasswordReset(token, "Noch-ein-Passwort-99"), default);
        Code(again).Should().Be(PortalErrors.Code(PortalResultCodes.InvalidLink));
    }

    [Fact]
    public async Task Abgelaufener_Link_und_Einladungslink_gelten_nicht_fuer_das_Zuruecksetzen()
    {
        var account = _kit.Account("anna@example.test");
        var (expired, _) = _kit.Link(account, PortalTokenPurpose.PasswordReset, PortalAccountsTestKit.Now.AddDays(-1));
        var (invitation, _) = _kit.Link(account, PortalTokenPurpose.Invitation);

        (await Confirm().Handle(new ConfirmPortalPasswordReset(expired, NewPassword), default)).IsFailed.Should().BeTrue();
        (await Confirm().Handle(new ConfirmPortalPasswordReset(invitation, NewPassword), default)).IsFailed.Should().BeTrue();
        (await Confirm().Handle(new ConfirmPortalPasswordReset("kein-token", NewPassword), default)).IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Zu_kurzes_Passwort_verbraucht_den_Link_nicht()
    {
        // WR-P05: mindestens 12 Zeichen (Original 6 Zeichen mit Zeichenklassen, A-P03).
        var account = _kit.Account("anna@example.test");
        var (token, link) = _kit.Link(account, PortalTokenPurpose.PasswordReset);

        var result = await Confirm().Handle(new ConfirmPortalPasswordReset(token, "kurz"), default);

        Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.PasswordRule));
        link.UsedAt.Should().BeNull();
    }

    [Fact]
    public async Task Einladungslink_zeigt_die_E_Mail_nur_verdeckt()
    {
        var account = _kit.Account("hans.muster@example.test", withPassword: false);
        var (token, _) = _kit.Link(account, PortalTokenPurpose.Invitation);

        var result = await new CheckPortalInvitationHandler(_kit.Store, _kit.Clock, _kit.Settings).Handle(new CheckPortalInvitation(token), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.MaskedEmail.Should().Be("ha***@e***.test");
        result.Value.PasswordMinLength.Should().Be(_kit.Settings.PasswordMinLength);
    }

    [Fact]
    public async Task Einladung_annehmen_setzt_das_Passwort_und_meldet_an()
    {
        // WR-P02: das Passwort kennt nur der Inhaber (Original: der Anlegende setzte es, AC:233-238).
        var account = _kit.Account("neu@example.test", withPassword: false);
        var (token, link) = _kit.Link(account, PortalTokenPurpose.Invitation);

        var result = await Accept().Handle(new AcceptPortalInvitation(token, NewPassword, "10.0.0.1", "Browser"), default);

        result.IsSuccess.Should().BeTrue();
        account.Status.Should().Be(PortalAccountStatus.Active);
        link.UsedAt.Should().NotBeNull();
        _kit.Store.Sessions.Should().ContainSingle();
        result.Value.Session.Email.Should().Be("neu@example.test");
    }

    [Fact]
    public async Task Einladung_bei_gesperrtem_Portal_bleibt_unverbraucht()
    {
        var account = _kit.Account("neu@example.test", withPassword: false);
        var (token, link) = _kit.Link(account, PortalTokenPurpose.Invitation);
        _kit.EnablePortal(PortalAccountsTestKit.ClientId, enabled: false);

        var result = await Accept().Handle(new AcceptPortalInvitation(token, NewPassword, "10.0.0.1", "Browser"), default);

        result.IsFailed.Should().BeTrue();
        link.UsedAt.Should().BeNull();
        account.Status.Should().Be(PortalAccountStatus.Invited);
    }

    [Fact]
    public async Task Falsches_bisheriges_Passwort_zaehlt_als_Fehlversuch()
    {
        var account = _kit.Account("anna@example.test");
        _kit.SignInAs(account);
        var handler = new ChangeMyPortalPasswordHandler(_kit.Guard, _kit.Store, _kit.Hasher, _kit.Clock, _kit.Settings);

        var result = await handler.Handle(new ChangeMyPortalPassword("falsch-falsch-falsch", NewPassword), default);

        Code(result).Should().Be(PortalAccountErrors.CurrentPasswordCode);
        account.FailedSignIns.Should().Be(1);
        _kit.Store.Saves.Should().Be(1);
    }

    [Fact]
    public async Task Gesperrtes_Konto_aendert_das_Passwort_auch_mit_dem_richtigen_bisherigen_nicht()
    {
        // WR-P06: die zeitliche Sperre beendet die Sitzung nicht; über «Mein Konto» liess sich sonst weiter raten, und ein
        // Treffer hob die Sperre auf.
        var account = _kit.Account("anna@example.test");
        var oldHash = account.PasswordHash;
        _kit.SignInAs(account);
        var handler = new ChangeMyPortalPasswordHandler(_kit.Guard, _kit.Store, _kit.Hasher, _kit.Clock, _kit.Settings);
        for (var attempt = 0; attempt < _kit.Settings.MaxFailedSignIns; attempt++)
        {
            await handler.Handle(new ChangeMyPortalPassword("falsch-falsch-falsch", NewPassword), default);
        }

        account.IsLockedOut(PortalAccountsTestKit.Now).Should().BeTrue();
        var lockedUntil = account.LockedOutUntil;
        var failed = account.FailedSignIns;
        var saves = _kit.Store.Saves;

        var right = await handler.Handle(new ChangeMyPortalPassword(PortalAccountsTestKit.Password, NewPassword), default);
        var wrong = await handler.Handle(new ChangeMyPortalPassword("falsch-falsch-falsch", NewPassword), default);

        Code(right).Should().Be(PortalAccountErrors.CurrentPasswordCode);
        Code(wrong).Should().Be(PortalAccountErrors.CurrentPasswordCode);
        account.PasswordHash.Should().Be(oldHash);
        account.LockedOutUntil.Should().Be(lockedUntil);
        account.FailedSignIns.Should().Be(failed);
        _kit.Store.Saves.Should().Be(saves, "während der Sperre wird nichts gezählt");
        _kit.Store.Notifications.Should().BeEmpty();

        _kit.Clock.UtcNow = lockedUntil!.Value.AddSeconds(1);
        var after = await handler.Handle(new ChangeMyPortalPassword(PortalAccountsTestKit.Password, NewPassword), default);
        after.IsSuccess.Should().BeTrue();
        _kit.Hasher.Verify(account.PasswordHash!, NewPassword).Should().BeTrue();
    }

    [Fact]
    public async Task Eigenes_Passwort_aendern_beendet_die_anderen_Sitzungen()
    {
        var account = _kit.Account("anna@example.test");
        var (_, current) = _kit.Session(account);
        var (_, other) = _kit.Session(account);
        var context = new PortalRequestContext();
        context.Set(_kit.SignInAs(account) with { SessionId = current.Id });
        var handler = new ChangeMyPortalPasswordHandler(new PortalAccessGuard(context), _kit.Store, _kit.Hasher, _kit.Clock, _kit.Settings);

        var result = await handler.Handle(new ChangeMyPortalPassword(PortalAccountsTestKit.Password, NewPassword), default);

        result.IsSuccess.Should().BeTrue();
        current.EndedAt.Should().BeNull();
        other.EndReason.Should().Be(PortalSessionEndReasons.PasswordChanged);
    }
}
#endif
