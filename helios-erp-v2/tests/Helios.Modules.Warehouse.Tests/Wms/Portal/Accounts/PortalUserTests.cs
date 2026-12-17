#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Accounts;

/// <summary>
/// Benutzer im Portal und «Mein Konto» (WR-P03, WR-P09, WR-P10, WR-P12, WR-P23; Fehler S11, WF-P12, WF-P13 des Originals).
/// </summary>
public sealed class PortalUserTests
{
    private readonly PortalAccountsTestKit _kit = new();

    private static string? Code(FluentResults.IResultBase result) => PortalAccountsTestKit.CodeOf(result);

    private static PortalUserInput Input(string email, PortalRole role) => new(email, PortalAccountsTestKit.Contact("Neu", "Person"), role.Id.Value);

    [Fact]
    public async Task Liste_ohne_Hauptkonto_ohne_deaktivierte_und_ohne_fremde_Lagerkunden()
    {
        // WR-P12, WF-P12: das Hauptkonto erscheint nicht in der Liste des Portals.
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        _kit.Account("anna@example.test");
        _kit.Account("berta@example.test").Deactivate();
        _kit.Account("fremd@example.test", clientId: PortalAccountsTestKit.OtherClientId);
        _kit.SignInAs(admin);

        var result = await new ListPortalUsersHandler(_kit.Guard, _kit.Store).Handle(new ListPortalUsers(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Items.Select(user => user.Email).Should().Equal("anna@example.test");
    }

    [Fact]
    public async Task Liste_ohne_Funktion_ist_verboten()
    {
        var account = _kit.Account("anna@example.test", _kit.Role(3, "Ohne Rechte"));
        _kit.Grant(PortalAccountsTestKit.ClientId, _kit.Store.Roles.Last(), PortalFunctions.OrdersRead);
        _kit.SignInAs(account);

        var result = await new ListPortalUsersHandler(_kit.Guard, _kit.Store).Handle(new ListPortalUsers(), default);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Konto_eines_anderen_Lagerkunden_ist_unbekannt()
    {
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        var foreign = _kit.Account("fremd@example.test", clientId: PortalAccountsTestKit.OtherClientId);
        _kit.SignInAs(admin);

        var result = await new GetPortalUserHandler(_kit.Guard, _kit.Store).Handle(new GetPortalUser(foreign.Id.Value), default);

        result.Errors.Single().Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Einladen_legt_ein_eingeladenes_Konto_ohne_Passwort_im_Mandanten_des_Kontos_an()
    {
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        _kit.SignInAs(admin);

        var result = await new InvitePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new InvitePortalUser(Input("neu@example.test", _kit.UserRole)), default);

        result.IsSuccess.Should().BeTrue();
        var created = _kit.Store.Accounts.Single(account => account.Id.Value == result.Value);
        created.Status.Should().Be(PortalAccountStatus.Invited);
        created.PasswordHash.Should().BeNull();
        created.TenantId.Should().Be(PortalAccountsTestKit.TenantId);
        created.WmsClientId.Should().Be(PortalAccountsTestKit.ClientId, "der Lagerkunde kommt aus der Sitzung (WR-P01)");
        _kit.Store.Notifications.Should().ContainSingle(mail => mail.Kind == PortalNotificationKind.Invitation && mail.AccountId == created.Id);
    }

    [Fact]
    public async Task Eine_Rolle_mit_mehr_Funktionen_als_das_eigene_Konto_darf_nicht_vergeben_werden()
    {
        // WR-P03; Original S11: jeder Benutzer mit «Register» konnte die Admin-Rolle vergeben.
        _kit.Grant(PortalAccountsTestKit.ClientId, _kit.UserRole, PortalFunctions.UsersCreate);
        var user = _kit.Account("anna@example.test");
        _kit.SignInAs(user);

        var result = await new InvitePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new InvitePortalUser(Input("neu@example.test", _kit.AdminRole)), default);

        Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.RoleNotAssignable));
        _kit.Store.Accounts.Should().HaveCount(1);
    }

    [Fact]
    public async Task Konto_mit_weniger_Rechten_aendert_E_Mail_und_Sperre_eines_maechtigeren_Kontos_nicht()
    {
        // WR-P03, WR-P09: ohne Wechsel der Rolle wurde die Rolle des Zielkontos nicht geprüft. Über eine eigene E-Mail
        // (neue Einladung) liess sich so ein Konto mit der Admin-Rolle übernehmen, und mächtigere Konten liessen sich
        // sperren, entsperren und neu einladen.
        _kit.Grant(PortalAccountsTestKit.ClientId, _kit.UserRole, PortalFunctions.UsersEdit);
        var user = _kit.Account("anna@example.test");
        var chef = _kit.Account("chef@example.test", _kit.AdminRole);
        var locked = _kit.Account("gesperrt@example.test", _kit.AdminRole);
        locked.Lock();
        var invited = _kit.Account("eingeladen@example.test", _kit.AdminRole, withPassword: false);
        var (_, session) = _kit.Session(chef);
        _kit.SignInAs(user);
        var update = new UpdatePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock);

        var results = new List<FluentResults.Result>
        {
            await update.Handle(new UpdatePortalUser(chef.Id.Value, chef.Version, Input("anna.privat@example.test", _kit.AdminRole)), default),
            await update.Handle(new UpdatePortalUser(chef.Id.Value, chef.Version, Input("chef@example.test", _kit.AdminRole)), default),
            await new LockPortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock).Handle(new LockPortalUser(chef.Id.Value, chef.Version), default),
            await new UnlockPortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock).Handle(new UnlockPortalUser(locked.Id.Value, locked.Version), default),
            await new ResendPortalInvitationHandler(_kit.Guard, _kit.Store, _kit.Clock).Handle(new ResendPortalInvitation(invited.Id.Value), default),
        };

        foreach (var result in results)
        {
            result.Errors.Single().Should().BeOfType<ForbiddenError>();
            Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.RoleNotAssignable));
        }

        chef.NormalizedEmail.Should().Be("chef@example.test");
        chef.Status.Should().Be(PortalAccountStatus.Active);
        chef.PasswordHash.Should().NotBeNull();
        chef.Contact.FirstName.Should().Be("Anna", "auch die Kontaktdaten eines mächtigeren Kontos bleiben");
        session.EndedAt.Should().BeNull();
        locked.Status.Should().Be(PortalAccountStatus.Locked);
        _kit.Store.Notifications.Should().BeEmpty();
        _kit.Store.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task Konto_mit_users_edit_aendert_und_sperrt_Konten_mit_gleicher_Rolle()
    {
        // Gegenprobe zu WR-P03: die Prüfung verlangt eine Teilmenge, nicht mehr.
        _kit.Grant(PortalAccountsTestKit.ClientId, _kit.UserRole, PortalFunctions.UsersEdit);
        var user = _kit.Account("anna@example.test");
        var berta = _kit.Account("berta@example.test");
        var carla = _kit.Account("carla@example.test");
        _kit.SignInAs(user);

        var update = await new UpdatePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new UpdatePortalUser(berta.Id.Value, berta.Version, Input("berta.neu@example.test", _kit.UserRole)), default);
        var locked = await new LockPortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new LockPortalUser(carla.Id.Value, carla.Version), default);

        update.IsSuccess.Should().BeTrue();
        berta.Status.Should().Be(PortalAccountStatus.Invited);
        locked.IsSuccess.Should().BeTrue();
        carla.Status.Should().Be(PortalAccountStatus.Locked);
    }

    [Fact]
    public async Task Einladung_erneut_senden_hoechstens_dreimal_je_Stunde_und_Konto()
    {
        // WR-P08: jede Einladung ist eine Mail und widerruft den vorherigen Link; die erste Einladung zählt mit.
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        _kit.SignInAs(admin);
        var invited = await new InvitePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new InvitePortalUser(Input("neu@example.test", _kit.UserRole)), default);
        var created = _kit.Store.Accounts.Single(account => account.Id.Value == invited.Value);
        var resend = new ResendPortalInvitationHandler(_kit.Guard, _kit.Store, _kit.Clock);

        var results = new List<FluentResults.Result>();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            results.Add(await resend.Handle(new ResendPortalInvitation(created.Id.Value), default));
        }

        _kit.EventKinds(created).Should().HaveCount(PortalAccountLimits.InvitationsPerHour).And.OnlyContain(kind => kind == PortalEventKinds.Invited);
        _kit.EventKinds(admin).Should().BeEmpty("die Einladung steht im Protokoll des eingeladenen Kontos");
        results.Take(PortalAccountLimits.InvitationsPerHour - 1).Should().OnlyContain(result => result.IsSuccess);
        results.Skip(PortalAccountLimits.InvitationsPerHour - 1).Should().OnlyContain(result =>
            Code(result) == PortalErrors.Code(PortalResultCodes.StatusInvalid) && result.Errors.Single() is ConflictError);
        _kit.Store.Notifications.Count(mail => mail.Kind == PortalNotificationKind.Invitation).Should().Be(PortalAccountLimits.InvitationsPerHour);

        _kit.Clock.UtcNow = PortalAccountsTestKit.Now.AddHours(1).AddMinutes(1);
        (await resend.Handle(new ResendPortalInvitation(created.Id.Value), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Vergebene_E_Mail_ergibt_einen_Konflikt_auch_in_einem_anderen_Mandanten()
    {
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        _kit.Account("doppelt@example.test", tenantId: PortalAccountsTestKit.OtherTenantId);
        _kit.SignInAs(admin);

        var result = await new InvitePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new InvitePortalUser(Input("Doppelt@Example.test", _kit.UserRole)), default);

        Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.EmailTaken));
    }

    [Fact]
    public async Task Hauptkonto_ist_im_Portal_geschuetzt()
    {
        var main = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        var other = _kit.Account("zweit@example.test", _kit.AdminRole);
        _kit.SignInAs(other);

        var update = await new UpdatePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new UpdatePortalUser(main.Id.Value, main.Version, Input("admin@example.test", _kit.AdminRole)), default);
        var locked = await new LockPortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new LockPortalUser(main.Id.Value, main.Version), default);

        Code(update).Should().Be(PortalErrors.Code(PortalResultCodes.MainAccountProtected));
        Code(locked).Should().Be(PortalErrors.Code(PortalResultCodes.MainAccountProtected));
        main.Status.Should().Be(PortalAccountStatus.Active);
    }

    [Fact]
    public async Task Das_eigene_Konto_laesst_sich_nicht_sperren()
    {
        var admin = _kit.Account("admin@example.test", _kit.AdminRole);
        _kit.SignInAs(admin);

        var result = await new LockPortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new LockPortalUser(admin.Id.Value, admin.Version), default);

        Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.OwnAccount));
    }

    [Fact]
    public async Task Sperren_beendet_Sitzungen_und_widerruft_offene_Links()
    {
        // WR-P09: im Original blieb ein gesperrter Benutzer mit seinem Token angemeldet.
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        var anna = _kit.Account("anna@example.test");
        var (_, session) = _kit.Session(anna);
        var (_, link) = _kit.Link(anna, PortalTokenPurpose.PasswordReset);
        _kit.SignInAs(admin);

        var result = await new LockPortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new LockPortalUser(anna.Id.Value, anna.Version), default);

        result.IsSuccess.Should().BeTrue();
        anna.Status.Should().Be(PortalAccountStatus.Locked);
        session.EndReason.Should().Be(PortalSessionEndReasons.AccessRevoked);
        link.RevokedAt.Should().NotBeNull();
        _kit.EventKinds(anna).Should().Contain(PortalEventKinds.AccountLocked);
    }

    [Fact]
    public async Task Neue_E_Mail_ist_ein_neuer_Anmeldename_mit_neuer_Einladung()
    {
        // WF-P13: im Original blieb der alte Anmeldename, die neue E-Mail galt nur für Mails.
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        var anna = _kit.Account("anna@example.test");
        var (_, session) = _kit.Session(anna);
        _kit.SignInAs(admin);

        var result = await new UpdatePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new UpdatePortalUser(anna.Id.Value, anna.Version, Input("anna.neu@example.test", _kit.UserRole)), default);

        result.IsSuccess.Should().BeTrue();
        anna.NormalizedEmail.Should().Be("anna.neu@example.test");
        anna.Status.Should().Be(PortalAccountStatus.Invited);
        anna.PasswordHash.Should().BeNull();
        session.EndReason.Should().Be(PortalSessionEndReasons.AccountChanged);
        _kit.Store.Notifications.Should().ContainSingle(mail => mail.Kind == PortalNotificationKind.Invitation && mail.AccountId == anna.Id);
    }

    [Fact]
    public async Task Nur_andere_Schreibweise_der_E_Mail_behaelt_Passwort_und_Sitzung()
    {
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        var anna = _kit.Account("anna@example.test");
        var (_, session) = _kit.Session(anna);
        _kit.SignInAs(admin);

        var result = await new UpdatePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new UpdatePortalUser(anna.Id.Value, anna.Version, Input("Anna@Example.test", _kit.UserRole)), default);

        result.IsSuccess.Should().BeTrue();
        anna.Email.Should().Be("Anna@Example.test");
        anna.Status.Should().Be(PortalAccountStatus.Active);
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Veraltete_Versionsmarke_ergibt_einen_Konflikt()
    {
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        var anna = _kit.Account("anna@example.test");
        _kit.SignInAs(admin);

        var result = await new UpdatePortalUserHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new UpdatePortalUser(anna.Id.Value, anna.Version + 1, Input("anna@example.test", _kit.UserRole)), default);

        Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.VersionConflict));
    }

    [Fact]
    public async Task Mein_Konto_aendert_nur_die_Kontodaten()
    {
        var anna = _kit.Account("anna@example.test");
        _kit.SignInAs(anna);
        var contact = PortalAccountsTestKit.Contact("Anna", "Neuname") with { Mobile = "079 000 00 00", Language = "fr" };

        var result = await new UpdateMyPortalAccountHandler(_kit.Guard, _kit.Store, _kit.Clock)
            .Handle(new UpdateMyPortalAccount(anna.Version, contact), default);

        result.IsSuccess.Should().BeTrue();
        anna.LastName.Should().Be("Neuname");
        anna.Mobile.Should().Be("079 000 00 00", "Mobile im eigenen Feld statt im Fax (WR-P11)");
        anna.Language.Should().Be("fr");
        anna.Email.Should().Be("anna@example.test");
    }

    [Fact]
    public async Task Rollen_im_Portal_nur_aktive()
    {
        var admin = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);
        _kit.Role(9, "Alt").Deactivate(hasActiveAccounts: false);
        _kit.SignInAs(admin);

        var result = await new ListPortalRolesHandler(_kit.Guard, _kit.Store).Handle(new ListPortalRoles(), default);

        result.Value.Select(role => role.Name).Should().Equal("Administrator", "Benutzer");
    }
}
#endif
