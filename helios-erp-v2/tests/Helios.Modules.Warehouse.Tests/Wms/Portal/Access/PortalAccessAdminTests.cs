#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Portal.Access;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Tests.Wms.Portal.Accounts;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Access;

/// <summary>
/// Interne Verwaltung des Portals: Rechte je Lagerkunde, Rollen, Einstellungen, Konten (WR-P07, WR-P13, WR-P16, WR-P20,
/// WR-P22; Original <c>WCTX/ContextAccessWeb</c>, <c>WCTX/CompanyDepartment:258-262</c>).
/// </summary>
public sealed class PortalAccessAdminTests
{
    private readonly PortalAccountsTestKit _kit = new();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();

    public PortalAccessAdminTests()
    {
        _clients.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => _kit.Store.Clients.TryGetValue(call.Arg<Guid>(), out var client)
                ? new WmsClientInfo(call.Arg<Guid>(), client.Number, "MU", client.Name, string.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), string.Empty, true, client.IsDeleted, null)
                : null);
    }

    private static AccountsAdminUser Admin(params string[] permissions) =>
        new(PortalAccountsTestKit.TenantId, permissions.Length == 0 ? [PortalAdminPermissions.View, PortalAdminPermissions.Edit, PortalAdminPermissions.Delete] : permissions);

    private static string? Code(FluentResults.IResultBase result) => PortalAccountsTestKit.CodeOf(result);

    [Fact]
    public async Task Rechte_lesen_schreibt_nie_auch_ohne_Rechte_Kopf()
    {
        // WR-P16: das Original fügte beim Lesen fehlende Zeilen «nicht berechtigt» ein (xsp_WMS_SYST_GetWMSContextAccess).
        _kit.Store.Profiles.RemoveAll(profile => profile.WmsClientId == PortalAccountsTestKit.OtherClientId);

        var result = await new GetPortalAccessMatrixHandler(Admin(PortalAdminPermissions.View), _clients, _kit.Store, _kit.Store)
            .Handle(new GetPortalAccessMatrix(PortalAccountsTestKit.OtherClientId), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Version.Should().Be(0);
        result.Value.Cells.Should().BeEmpty();
        result.Value.Roles.Select(role => role.Name).Should().Equal("Administrator", "Benutzer");
        result.Value.Functions.Should().HaveCount(PortalFunctions.All.Count);
        _kit.Store.Profiles.Should().NotContain(profile => profile.WmsClientId == PortalAccountsTestKit.OtherClientId);
        _kit.Store.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Rechte_speichern_legt_den_Kopf_an_und_protokolliert()
    {
        var handler = new SavePortalAccessMatrixHandler(Admin(), _clients, _kit.Store, _kit.Store, _kit.Store, _kit.Clock);

        var result = await handler.Handle(
            new SavePortalAccessMatrix(
                PortalAccountsTestKit.OtherClientId,
                null,
                [new PortalAccessCell(_kit.UserRole.Id.Value, PortalFunctions.OrdersRead, true), new PortalAccessCell(_kit.UserRole.Id.Value, PortalFunctions.OrdersEdit, false)]),
            default);

        result.IsSuccess.Should().BeTrue();
        var profile = _kit.Store.Profiles.Single(entry => entry.WmsClientId == PortalAccountsTestKit.OtherClientId);
        profile.EnabledFunctions(_kit.UserRole.Id).Should().BeEquivalentTo([PortalFunctions.OrdersRead]);
        _kit.Store.Events.Should().ContainSingle(entry => entry.Kind == PortalEventKinds.PermissionsChanged && entry.Detail == "1");
    }

    [Fact]
    public async Task Rechte_speichern_mit_veralteter_Versionsmarke_ergibt_409()
    {
        var handler = new SavePortalAccessMatrixHandler(Admin(), _clients, _kit.Store, _kit.Store, _kit.Store, _kit.Clock);

        var result = await handler.Handle(
            new SavePortalAccessMatrix(PortalAccountsTestKit.ClientId, 7, [new PortalAccessCell(_kit.UserRole.Id.Value, PortalFunctions.OrdersEdit, true)]),
            default);

        result.Errors.Single().Should().BeOfType<ConflictError>();
        Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.VersionConflict));
    }

    [Fact]
    public async Task Rechte_speichern_ohne_Recht_bearbeiten_ist_verboten()
    {
        // WR-P22: im Original prüfte nur das Menü.
        var handler = new SavePortalAccessMatrixHandler(Admin(PortalAdminPermissions.View), _clients, _kit.Store, _kit.Store, _kit.Store, _kit.Clock);

        var result = await handler.Handle(new SavePortalAccessMatrix(PortalAccountsTestKit.ClientId, 0, []), default);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Rolle_mit_aktiven_Konten_laesst_sich_nicht_deaktivieren()
    {
        _kit.Account("anna@example.test");
        var role = _kit.UserRole;

        var result = await new SavePortalRoleHandler(Admin(), _kit.Store, _kit.Store)
            .Handle(new SavePortalRole(role.Id.Value, role.Version, role.Number, role.Name, string.Empty, false), default);

        Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.RoleInUse));
        role.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Neue_Rolle_braucht_eine_freie_Nummer()
    {
        var handler = new SavePortalRoleHandler(Admin(), _kit.Store, _kit.Store);

        var taken = await handler.Handle(new SavePortalRole(null, null, 2, "Doppelt", string.Empty, true), default);
        var created = await handler.Handle(new SavePortalRole(null, null, 3, "Lager", "Nur Aufträge", true), default);

        taken.Errors.Single().Should().BeOfType<ConflictError>();
        created.IsSuccess.Should().BeTrue();
        _kit.Store.Roles.Should().Contain(role => role.Number == 3 && role.Name == "Lager" && role.TenantId == PortalAccountsTestKit.TenantId);
    }

    [Fact]
    public async Task Portal_sperren_beendet_alle_Sitzungen_und_bricht_Kontomails_ab()
    {
        // WR-P07: im Original wirkte «Portal freigegeben» erst bei der nächsten Anmeldung.
        var anna = _kit.Account("anna@example.test");
        var (_, session) = _kit.Session(anna);
        var invitation = PortalNotification.ForAccount(PortalAccountsTestKit.TenantId, PortalAccountsTestKit.ClientId, PortalNotificationKind.Invitation, anna.Id, PortalAccountsTestKit.Now);
        _kit.Store.Notifications.Add(invitation);
        var settings = _kit.Store.Settings.Single(entry => entry.WmsClientId == PortalAccountsTestKit.ClientId);

        var result = await new SavePortalClientSettingsHandler(Admin(), _clients, _kit.Store, _kit.Store, _kit.Clock)
            .Handle(new SavePortalClientSettings(PortalAccountsTestKit.ClientId, settings.Version, false, ["dispo@example.test"], "<p>Danke</p>", true), default);

        result.IsSuccess.Should().BeTrue();
        settings.IsEnabled.Should().BeFalse();
        settings.ConfirmationRecipients.Should().Equal("dispo@example.test");
        settings.ShowItemPrices.Should().BeTrue();
        session.EndReason.Should().Be(PortalSessionEndReasons.AccessRevoked);
        invitation.Status.Should().Be(PortalNotificationStatus.Cancelled);
    }

    [Fact]
    public async Task Einstellungen_lesen_ohne_Eintrag_ergibt_gesperrtes_Portal()
    {
        _kit.Store.Settings.Clear();

        var result = await new GetPortalClientSettingsHandler(Admin(PortalAdminPermissions.View), _clients, _kit.Store)
            .Handle(new GetPortalClientSettings(PortalAccountsTestKit.ClientId), default);

        result.Value.Should().BeEquivalentTo(new PortalClientSettingsDto(PortalAccountsTestKit.ClientId, 0, false, [], null, false));
        _kit.Store.Settings.Should().BeEmpty();
    }

    [Fact]
    public async Task Unbekannter_Lagerkunde_ergibt_404()
    {
        var result = await new GetPortalClientSettingsHandler(Admin(), _clients, _kit.Store)
            .Handle(new GetPortalClientSettings(Guid.NewGuid()), default);

        result.Errors.Single().Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Deaktivieren_braucht_das_Recht_loeschen_und_beendet_alles()
    {
        // WR-P13, E-P8: nie gelöscht, nur deaktiviert.
        var anna = _kit.Account("anna@example.test");
        var (_, session) = _kit.Session(anna);
        var (_, link) = _kit.Link(anna, PortalTokenPurpose.PasswordReset);

        var denied = await new DeactivatePortalAccountHandler(Admin(PortalAdminPermissions.View, PortalAdminPermissions.Edit), _kit.Store, _kit.Store, _kit.Clock)
            .Handle(new DeactivatePortalAccount(anna.Id.Value, anna.Version), default);
        var done = await new DeactivatePortalAccountHandler(Admin(), _kit.Store, _kit.Store, _kit.Clock)
            .Handle(new DeactivatePortalAccount(anna.Id.Value, anna.Version), default);

        denied.Errors.Single().Should().BeOfType<ForbiddenError>();
        done.IsSuccess.Should().BeTrue();
        anna.Status.Should().Be(PortalAccountStatus.Deactivated);
        _kit.Store.Accounts.Should().Contain(anna);
        session.EndReason.Should().Be(PortalSessionEndReasons.AccessRevoked);
        link.RevokedAt.Should().NotBeNull();
        _kit.EventKinds(anna).Should().Contain(PortalEventKinds.AccountDeactivated);
    }

    [Fact]
    public async Task Intern_darf_das_Hauptkonto_geaendert_und_gesperrt_werden()
    {
        var main = _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);

        var result = await new LockPortalAccountAdminHandler(Admin(), _kit.Store, _kit.Store, _kit.Clock)
            .Handle(new LockPortalAccountAdmin(main.Id.Value, main.Version), default);

        result.IsSuccess.Should().BeTrue();
        main.Status.Should().Be(PortalAccountStatus.Locked);
    }

    [Fact]
    public async Task Ein_zweites_Hauptkonto_wird_abgelehnt()
    {
        _kit.Account("admin@example.test", _kit.AdminRole, isMain: true);

        var result = await new InvitePortalAccountAdminHandler(Admin(), _clients, _kit.Store, _kit.Store, _kit.Store, _kit.Clock)
            .Handle(
                new InvitePortalAccountAdmin(
                    PortalAccountsTestKit.ClientId,
                    new PortalUserInput("zweit@example.test", PortalAccountsTestKit.Contact(), _kit.AdminRole.Id.Value),
                    IsMainAccount: true),
                default);

        Code(result).Should().Be(PortalErrors.Code(PortalResultCodes.StatusInvalid));
    }

    [Fact]
    public async Task Intern_einladen_legt_das_Konto_mit_Einladung_an()
    {
        var result = await new InvitePortalAccountAdminHandler(Admin(), _clients, _kit.Store, _kit.Store, _kit.Store, _kit.Clock)
            .Handle(
                new InvitePortalAccountAdmin(
                    PortalAccountsTestKit.ClientId,
                    new PortalUserInput("haupt@example.test", PortalAccountsTestKit.Contact(), _kit.AdminRole.Id.Value),
                    IsMainAccount: true),
                default);

        result.IsSuccess.Should().BeTrue();
        var account = _kit.Store.Accounts.Single(entry => entry.Id.Value == result.Value);
        account.IsMainAccount.Should().BeTrue();
        account.InvitedBy.Should().Be("disponent");
        _kit.Store.Notifications.Should().ContainSingle(mail => mail.AccountId == account.Id && mail.Kind == PortalNotificationKind.Invitation);
    }

    [Fact]
    public async Task Liste_intern_zeigt_offene_Einladungen()
    {
        var open = _kit.Account("offen@example.test", withPassword: false);
        _kit.Link(open, PortalTokenPurpose.Invitation);
        _kit.Account("ohne@example.test", withPassword: false);

        var result = await new ListPortalAccountsAdminHandler(Admin(), _clients, _kit.Store, _kit.Store, _kit.Store, _kit.Clock)
            .Handle(new ListPortalAccountsAdmin(PortalAccountsTestKit.ClientId), default);

        result.Value.Single(entry => entry.Email == "offen@example.test").HasOpenInvitation.Should().BeTrue();
        result.Value.Single(entry => entry.Email == "ohne@example.test").HasOpenInvitation.Should().BeFalse();
    }

    [Fact]
    public async Task Stichtag_laedt_nur_Konten_ohne_offene_Einladung_bei_freigegebenem_Portal_ein()
    {
        var open = _kit.Account("offen@example.test", withPassword: false);
        _kit.Link(open, PortalTokenPurpose.Invitation);
        var pending = _kit.Account("wartend@example.test", withPassword: false);
        _kit.Account("gesperrt@example.test", withPassword: false, clientId: PortalAccountsTestKit.OtherClientId);
        _kit.EnablePortal(PortalAccountsTestKit.OtherClientId, enabled: false);

        var result = await new SendPendingPortalInvitationsHandler(Admin(), _kit.Store, _kit.Store, _kit.Clock)
            .Handle(new SendPendingPortalInvitations(null), default);

        result.Value.Should().Be(1);
        _kit.Store.Notifications.Should().ContainSingle().Which.AccountId.Should().Be(pending.Id);
    }

    [Fact]
    public async Task Protokoll_eines_Kontos_neueste_zuerst()
    {
        var anna = _kit.Account("anna@example.test");
        _kit.Store.Events.Add(PortalEvent.Create(PortalAccountsTestKit.TenantId, PortalAccountsTestKit.ClientId, anna.Id, PortalEventKinds.SignIn, PortalAccountsTestKit.Now.AddHours(-2), "portal:x", null, null));
        _kit.Store.Events.Add(PortalEvent.Create(PortalAccountsTestKit.TenantId, PortalAccountsTestKit.ClientId, anna.Id, PortalEventKinds.AccountLocked, PortalAccountsTestKit.Now, "disponent", null, null));

        var result = await new ListPortalAccountEventsHandler(Admin(PortalAdminPermissions.View), _kit.Store, _kit.Store)
            .Handle(new ListPortalAccountEvents(anna.Id.Value), default);

        result.Value.Select(entry => entry.Kind).Should().Equal(PortalEventKinds.AccountLocked, PortalEventKinds.SignIn);
    }
}
#endif
