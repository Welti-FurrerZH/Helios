#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Tests.Wms.Import;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Import;

/// <summary>
/// Abläufe der Übernahme des Portals ohne Datenbank (Paket WP6; Entwurf «Kundenportal» 7). Alle Namen, Adressen und
/// Nummern sind frei erfunden.
/// </summary>
public sealed class PortalImportFlowTests : IDisposable
{
    private static readonly Guid _client4 = Id(40);
    private static readonly Guid _client5 = Id(50);

    private readonly WmsImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    private static Dictionary<int, PortalClientRef> Clients() => new()
    {
        [4] = new(_client4, 301, "lager@example.test"),
        [5] = new(_client5, 302, string.Empty),
    };

    // ---- portal-access ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Rechte_nur_berechtigt_mit_Hersteller_lesen_und_Rollen_nur_IsWebAPI()
    {
        var (rolePath, functionPath) = WriteRolesAndFunctions();
        var permissionPath = _files.Write(PortalImportFiles.Permissions,
        [
            Permission(100, function: 10, role: 3, client: 4, enabled: true, readOnly: true),
            Permission(101, function: 11, role: 3, client: 4, enabled: true),
            Permission(102, function: 10, role: 3, client: 5, enabled: false),
            Permission(103, function: 12, role: 3, client: 4, enabled: true),
            Permission(104, function: 10, role: 4, client: 4, enabled: true),
            Permission(105, function: 10, role: 3, client: 99, enabled: true),
            Permission(106, function: 10, role: 9, client: 4, enabled: true),
            Permission(107, function: 10, role: 3, client: 4, enabled: true, deleted: true),
        ]);
        var (flow, saved, report) = AccessFlow();

        await flow.RunAsync(rolePath, functionPath, permissionPath, null, CancellationToken.None);

        var roles = saved.OfType<PortalRole>().ToList();
        roles.Select(role => (role.Number, role.IsActive)).Should().BeEquivalentTo(new[] { (3, true), (4, false) },
            "nur IsWebAPI; die gelöschte Rolle 4 hat Rechte und wird inaktiv übernommen, die gelöschte Rolle 7 ohne Verweis nicht");
        var profile = saved.OfType<PortalAccessProfile>().Single();
        profile.WmsClientId.Should().Be(_client4);
        var role3 = roles.Single(role => role.Number == 3).Id;
        profile.EnabledFunctions(role3).Should().BeEquivalentTo(
            new[] { PortalFunctions.OrdersRead, PortalFunctions.ManufacturersEdit, PortalFunctions.ManufacturersRead },
            "«Hersteller lesen» wo «Hersteller bearbeiten» (WR-P17)");
        profile.EnabledFunctions(roles.Single(role => role.Number == 4).Id).Should().Equal(PortalFunctions.OrdersRead);
        profile.Permissions.Should().OnlyContain(permission => permission.IsEnabled && permission.TenantId == Tenant, "Zeilen «nicht berechtigt» braucht Helios nicht");
        report.Imported.Should().Be(3);
        report.Counts[PortalAccessImportFlow.ManufacturersRead].Should().Be(1);
        report.Counts["IsReadOnly gesetzt; entfällt (WR-P15)"].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains(PortalAccessImportFlow.MethodUnknown, StringComparison.Ordinal) && issue.Contains("intWMSContextID: 12", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intCompDepID:", StringComparison.Ordinal) && issue.Contains("intCompDepID: 99", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intRoleID:", StringComparison.Ordinal) && issue.Contains("intRoleID: 9", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rechte_ein_spaeterer_Lauf_schaltet_entzogene_Rechte_ab()
    {
        var (rolePath, functionPath) = WriteRolesAndFunctions();
        var first = _files.Write(PortalImportFiles.Permissions, [Permission(101, function: 11, role: 3, client: 4, enabled: true)]);
        var (flow, saved, _) = AccessFlow();
        await flow.RunAsync(rolePath, functionPath, first, null, CancellationToken.None);
        var profile = saved.OfType<PortalAccessProfile>().Single();
        var role = saved.OfType<PortalRole>().Single(entry => entry.Number == 3);

        var second = _files.Write(PortalImportFiles.Permissions, [Permission(101, function: 11, role: 3, client: 4, enabled: false)]);
        var (rerun, added, report) = AccessFlow(
            roles: saved.OfType<PortalRole>().ToDictionary(entry => entry.LegacyId!.Value),
            profiles: new Dictionary<Guid, PortalAccessProfile> { [_client4] = profile });
        await rerun.RunAsync(rolePath, functionPath, second, null, CancellationToken.None);

        added.Should().BeEmpty();
        profile.EnabledFunctions(role.Id).Should().BeEmpty("«Hersteller bearbeiten» entzogen, damit auch «Hersteller lesen»");
        report.Counts[PortalAccessImportFlow.Disabled].Should().Be(2);
    }

    [Fact]
    public async Task Rechte_ein_spaeterer_Lauf_laesst_in_Helios_geaenderte_Rechte_eines_Lagerkunden_stehen()
    {
        var (rolePath, functionPath) = WriteRolesAndFunctions();
        var first = _files.Write(PortalImportFiles.Permissions,
        [
            Permission(101, function: 11, role: 3, client: 4, enabled: true),
            Permission(102, function: 11, role: 3, client: 5, enabled: true),
        ]);
        var (flow, saved, _) = AccessFlow();
        await flow.RunAsync(rolePath, functionPath, first, null, CancellationToken.None);
        var profiles = saved.OfType<PortalAccessProfile>().ToDictionary(profile => profile.WmsClientId);
        var role = saved.OfType<PortalRole>().Single(entry => entry.Number == 3);

        // In Helios von Hand: Lagerkunde 4 bekommt «Aufträge lesen» dazu; das Speichern schreibt den Kopf mit (erfundener Benutzer).
        profiles[_client4].Set(role.Id, PortalFunctions.OrdersRead, true).IsSuccess.Should().BeTrue();
        profiles[_client4].SetModified(DateTimeOffset.UnixEpoch, "m.muster");

        var second = _files.Write(PortalImportFiles.Permissions,
        [
            Permission(101, function: 11, role: 3, client: 4, enabled: false),
            Permission(102, function: 11, role: 3, client: 5, enabled: false),
        ]);
        var (rerun, added, report) = AccessFlow(
            roles: saved.OfType<PortalRole>().ToDictionary(entry => entry.LegacyId!.Value),
            profiles: profiles);
        await rerun.RunAsync(rolePath, functionPath, second, null, CancellationToken.None);

        added.Should().BeEmpty();
        profiles[_client4].EnabledFunctions(role.Id).Should().BeEquivalentTo(
            new[] { PortalFunctions.ManufacturersEdit, PortalFunctions.ManufacturersRead, PortalFunctions.OrdersRead },
            "die Rechte von Lagerkunde 4 gehören seit der Änderung in Helios Helios");
        profiles[_client5].EnabledFunctions(role.Id).Should().BeEmpty("Lagerkunde 5 ist unberührt und folgt dem Altsystem");
        report.Counts[PortalAccessImportFlow.RightsChangedInHelios].Should().Be(1);
        report.Counts[PortalAccessImportFlow.Disabled].Should().Be(2);
    }

    [Fact]
    public async Task Rechte_nur_nicht_berechtigt_halten_eine_geloeschte_Rolle_nicht()
    {
        // Das Original legt beim Öffnen der Maske für jede Rolle mit IsWebAPI = 1 Zeilen «nicht berechtigt» an, auch für
        // gelöschte (xsp_WMS_SYST_GetWMSContextAccess.sql:31-63); solche Zeilen sind kein Verweis auf die Rolle (7.1).
        var (rolePath, functionPath) = WriteRolesAndFunctions();
        var permissionPath = _files.Write(PortalImportFiles.Permissions,
        [
            Permission(110, function: 10, role: 4, client: 4, enabled: false),
            Permission(111, function: 10, role: 7, client: 4, enabled: true, deleted: true),
            Permission(112, function: 10, role: 3, client: 4, enabled: true),
        ]);
        var accountPath = _files.Write(PortalImportFiles.Accounts,
            [AccountRow("id-a", user: 1, assignment: 11, client: 4, role: 7, userName: "annalena@example.test")]);
        var (flow, saved, report) = AccessFlow();

        await flow.RunAsync(rolePath, functionPath, permissionPath, accountPath, CancellationToken.None);

        saved.OfType<PortalRole>().Select(role => (role.Number, role.IsActive)).Should().BeEquivalentTo(new[] { (3, true), (7, false) },
            "Rolle 4 hat nur eine Zeile «nicht berechtigt»; Rolle 7 nur ein gelöschtes Recht, aber ein Konto");
        report.Counts[PortalAccessImportFlow.DeletedUnused].Should().Be(1);
    }

    [Fact]
    public async Task Rollen_ein_spaeterer_Lauf_laesst_Name_und_Status_aus_Helios_stehen()
    {
        var (rolePath, functionPath) = WriteRolesAndFunctions();
        var first = _files.Write(PortalImportFiles.Permissions, [Permission(104, function: 10, role: 4, client: 4, enabled: true)]);
        var (flow, saved, _) = AccessFlow();
        await flow.RunAsync(rolePath, functionPath, first, null, CancellationToken.None);
        var roles = saved.OfType<PortalRole>().ToDictionary(role => role.LegacyId!.Value);
        roles[3].IsActive.Should().BeTrue();
        roles[4].IsActive.Should().BeFalse();

        // In Helios von Hand: Rolle 3 deaktiviert und umbenannt, Rolle 4 wieder aktiviert (erfundener Benutzer).
        roles[3].Deactivate(hasActiveAccounts: false).IsSuccess.Should().BeTrue();
        roles[3].Update("Portal Leitung", "Alles");
        roles[3].SetModified(DateTimeOffset.UnixEpoch, "m.muster");
        roles[4].Activate();
        roles[4].SetModified(DateTimeOffset.UnixEpoch, "m.muster");

        var second = _files.Write(PortalImportFiles.Permissions, [Permission(104, function: 10, role: 4, client: 4, enabled: true)]);
        var (rerun, added, report) = AccessFlow(roles: roles);
        await rerun.RunAsync(rolePath, functionPath, second, null, CancellationToken.None);

        added.OfType<PortalRole>().Should().BeEmpty();
        roles[3].IsActive.Should().BeFalse("in Helios deaktiviert; das Altsystem führt Name und Status nur unberührter Rollen nach");
        roles[3].Name.Should().Be("Portal Leitung");
        roles[4].IsActive.Should().BeTrue("in Helios wieder aktiviert");
        report.Counts[PortalAccessImportFlow.ChangedInHelios].Should().Be(2);
    }

    [Fact]
    public async Task Fremde_Datenbank_bricht_ab()
    {
        var rolePath = _files.Write(PortalImportFiles.Roles, [With(Row("intRoleID", 3, source: WmsImportSource.ErpDatabase), ("IsWebAPI", 1), ("strRoleName", "Portal"))]);
        var functionPath = _files.Write(PortalImportFiles.Functions, [With(Row("intWMSContextID", 10), ("strMethod", "GetOrder"))]);
        var permissionPath = _files.Write(PortalImportFiles.Permissions, []);
        var (flow, _, _) = AccessFlow();

        var act = () => flow.RunAsync(rolePath, functionPath, permissionPath, null, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>();
    }

    // ---- portal-accounts ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Konten_ohne_Passwort_eingeladen_gesperrt_oder_Master_deaktiviert()
    {
        var accountPath = _files.Write(PortalImportFiles.Accounts,
        [
            AccountRow("id-a", user: 1, assignment: 11, client: 4, role: 3, userName: "annalena@example.test", created: "2020-01-01T08:00:00", language: 3),
            AccountRow("id-b", user: 2, assignment: 12, client: 4, role: 3, userName: "AnnaLena@Example.test", created: "2021-01-01T08:00:00"),
            AccountRow("id-c", user: 3, assignment: 13, client: 4, role: 3, userName: "lager@example.test"),
            AccountRow("id-d", user: 4, assignment: 14, client: 0, role: 3, userName: "dora@example.test", identityRole: "302", locked: true),
            AccountRow("id-e", user: null, assignment: null, client: 0, role: 0, userName: "erik@example.test"),
            AccountRow("id-f", user: 6, assignment: 16, client: 4, role: 3, userName: "fabio@example.test", identityRole: "999"),
            AccountRow("id-f", user: 6, assignment: 17, client: 5, role: 3, userName: "fabio@example.test", identityRole: "999"),
            AccountRow("id-g", user: 7, assignment: 18, client: 4, role: 8, userName: "gina@example.test"),
            AccountRow("id-h", user: 8, assignment: 19, client: 4, role: 3, userName: "kein-mail"),
            AccountRow("id-i", user: 9, assignment: 20, client: 4, role: 3, userName: "belegt@example.test"),
        ]);
        var identityRolePath = _files.Write(PortalImportFiles.IdentityRoles, [IdentityRole("301"), IdentityRole("303")]);
        var (flow, saved, report) = AccountFlow(owners: new Dictionary<string, PortalEmailOwner> { ["belegt@example.test"] = new(Id(9), "fremd") });

        await flow.RunAsync(accountPath, identityRolePath, CancellationToken.None);

        var accounts = saved.OfType<PortalAccount>().ToDictionary(account => account.LegacyIdentityId!);
        accounts.Keys.Should().BeEquivalentTo(["id-a", "id-c", "id-d"]);
        accounts.Values.Should().OnlyContain(account => account.PasswordHash == null && account.PasswordChangedAt == null, "Passwörter und Hashes werden nie übernommen");
        accounts["id-a"].Status.Should().Be(PortalAccountStatus.Invited);
        accounts["id-a"].Language.Should().Be("fr");
        accounts["id-a"].LegacyUserId.Should().Be(1);
        accounts["id-c"].Status.Should().Be(PortalAccountStatus.Deactivated);
        accounts["id-c"].IsMainAccount.Should().BeTrue("Anmeldename = E-Mail des Lagerkunden");
        accounts["id-d"].Status.Should().Be(PortalAccountStatus.Locked);
        accounts["id-d"].WmsClientId.Should().Be(_client5, "ohne Zuordnung zum Lagerkunden über die Identity-Rolle 302");
        accounts.Values.Should().OnlyContain(account => account.RoleId == PortalRoleId.From(Id(300)));

        report.Imported.Should().Be(3);
        report.Issues.Should().Contain(issue => issue.Contains(PortalAccountImportFlow.DuplicateEmail, StringComparison.Ordinal) && issue.Contains("intUserID: 2", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(PortalAccountImportFlow.NoUser, StringComparison.Ordinal) && issue.Contains("id-e", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(PortalImportRules.AmbiguousClient, StringComparison.Ordinal) && issue.Contains("intUserID: 6", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intRoleID:", StringComparison.Ordinal) && issue.Contains("intRoleID: 8", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(PortalAccountImportFlow.LoginInvalid, StringComparison.Ordinal) && issue.Contains("intUserID: 8", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(PortalAccountImportFlow.EmailTaken, StringComparison.Ordinal) && issue.Contains("intUserID: 9", StringComparison.Ordinal));

        var json = JsonSerializer.Serialize(report);
        json.Should().NotContain("example.test", "der Bericht nennt keine E-Mail-Adressen");
        json.Should().NotContain("Vorname").And.NotContain("Nachname", "und keine Namen");
    }

    [Fact]
    public async Task Konten_mit_nicht_uebernommenem_Lagerkunden_im_Bericht_die_uebrigen_gespeichert()
    {
        // Lagerkunde 99 hat wms-clients nicht übernommen (gelöscht, ohne Kunde oder Bereich).
        var accountPath = _files.Write(PortalImportFiles.Accounts,
        [
            AccountRow("id-a", user: 1, assignment: 11, client: 4, role: 3, userName: "annalena@example.test"),
            AccountRow("id-x", user: 10, assignment: 21, client: 99, role: 3, userName: "xaver@example.test"),
            AccountRow("id-y", user: 11, assignment: 22, client: 99, role: 3, userName: "yvonne@example.test", identityRole: "302"),
        ]);
        var identityRolePath = _files.Write(PortalImportFiles.IdentityRoles, []);
        var (flow, saved, report) = AccountFlow();

        await flow.RunAsync(accountPath, identityRolePath, CancellationToken.None);

        saved.OfType<PortalAccount>().Select(account => account.LegacyIdentityId).Should().Equal("id-a");
        report.Imported.Should().Be(1);
        report.NotImported.Should().Be(2);
        report.Issues.Should().Contain(issue => issue.StartsWith("intCompDepID:", StringComparison.Ordinal)
            && issue.Contains(PortalAccountImportFlow.ClientNotTaken, StringComparison.Ordinal)
            && issue.Contains("intCompDepID: 99", StringComparison.Ordinal)
            && issue.Contains("intUserID: 10, 11", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Konten_ein_spaeterer_Lauf_setzt_aktive_Konten_und_Passwort_nie_zurueck()
    {
        var active = PortalAccount.Import(_client4, PortalRoleId.From(Id(300)), "annalena@example.test", PortalContactData.Empty, PortalAccountStatus.Invited, false, "id-a", 1);
        active.SetPassword("hash-erfunden", DateTimeOffset.UnixEpoch).IsSuccess.Should().BeTrue();
        var invited = PortalAccount.Import(_client4, PortalRoleId.From(Id(300)), "bert@example.test", PortalContactData.Empty, PortalAccountStatus.Invited, false, "id-b", 2);
        var accountPath = _files.Write(PortalImportFiles.Accounts,
        [
            AccountRow("id-a", user: 1, assignment: 11, client: 4, role: 3, userName: "annalena@example.test", locked: true, city: "Neustadt"),
            AccountRow("id-b", user: 2, assignment: 12, client: 4, role: 3, userName: "bert@example.test", locked: true),
        ]);
        var identityRolePath = _files.Write(PortalImportFiles.IdentityRoles, []);
        var (flow, saved, report) = AccountFlow(existing: [active, invited]);

        await flow.RunAsync(accountPath, identityRolePath, CancellationToken.None);

        saved.Should().BeEmpty();
        active.Status.Should().Be(PortalAccountStatus.Active, "ein zweiter Lauf setzt «aktiv» nie zurück");
        active.PasswordHash.Should().Be("hash-erfunden");
        active.City.Should().Be("Neustadt", "Stammdaten werden nachgeführt");
        invited.Status.Should().Be(PortalAccountStatus.Locked, "bis zum Stichtag führt das alte Portal");
        report.Updated.Should().Be(2);
    }

    [Fact]
    public async Task Konten_Datei_mit_Spalte_fuer_Zugangsdaten_bricht_vor_dem_Lesen_ab()
    {
        var row = AccountRow("id-a", user: 1, assignment: 11, client: 4, role: 3, userName: "annalena@example.test");
        row["PasswordHash"] = "erfunden";
        var accountPath = _files.Write(PortalImportFiles.Accounts, [row]);
        var identityRolePath = _files.Write(PortalImportFiles.IdentityRoles, []);
        var (flow, saved, _) = AccountFlow();

        var act = () => flow.RunAsync(accountPath, identityRolePath, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidDataException>()).Which.Message.Should().Contain("PasswordHash");
        saved.Should().BeEmpty();
    }

    // ---- portal-addresses ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Adressen_alle_aktiv_Nummer_beibehalten_oder_neu_Land_ueber_alten_Schluessel()
    {
        var path = _files.Write(PortalImportFiles.Addresses,
        [
            AddressRow(500, client: 4, number: 1, name: "Gebäude A", country: 41, active: false),
            AddressRow(501, client: 4, number: 1, name: "Gebäude B", country: 41),
            AddressRow(502, client: 4, number: 0, name: "Gebäude C", country: 77, email: "kaputt"),
            AddressRow(503, client: 99, number: 1, name: "Fremd"),
            AddressRow(504, client: 4, number: 4, name: "Alt", deleted: true),
            AddressRow(505, client: 4, number: 5, name: string.Empty),
        ]);
        var (flow, saved, report) = AddressFlow();

        await flow.RunAsync(path, CancellationToken.None);

        var addresses = saved.OfType<PortalAddress>().ToDictionary(address => address.LegacyId!.Value);
        addresses.Keys.Should().BeEquivalentTo([500, 501, 502]);
        addresses.Values.Should().OnlyContain(address => address.IsActive && address.WmsClientId == _client4, "IsActive wird nicht übernommen (WR-P26)");
        addresses[500].Number.Should().Be(1);
        addresses[501].Number.Should().Be(2, "Nummer 1 ist schon vergeben");
        addresses[502].Number.Should().Be(3);
        addresses[500].CountryId.Should().Be(Id(410));
        addresses[502].CountryId.Should().BeNull();
        addresses[502].Email.Should().BeEmpty();
        addresses[500].BuildingCode.Should().Be("Code 500");
        addresses[500].Mobile.Should().Be("079 000 05 00");
        report.Issues.Should().Contain(issue => issue.Contains(PortalAddressImportFlow.NumberChanged, StringComparison.Ordinal) && issue.Contains("intAddrID: 501, 502", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(PortalAddressImportFlow.CountryMissing, StringComparison.Ordinal) && issue.Contains("intAddrID: 502", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(PortalAddressImportFlow.EmailInvalid, StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(PortalAddressImportFlow.NameMissing, StringComparison.Ordinal) && issue.Contains("intAddrID: 505", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains("intCompDepID: 99", StringComparison.Ordinal));
        report.SkippedDeleted.Should().Be(1);

        var rerunPath = _files.Write(PortalImportFiles.Addresses, [AddressRow(500, client: 4, number: 1, name: "Gebäude A", deleted: true)]);
        var (rerun, added, rerunReport) = AddressFlow(addresses);
        await rerun.RunAsync(rerunPath, CancellationToken.None);

        added.Should().BeEmpty();
        addresses[500].IsActive.Should().BeFalse("im Altsystem inzwischen gelöscht: deaktiviert");
        rerunReport.MarkedDeleted.Should().Be(1);
    }

    [Fact]
    public async Task Adressen_ohne_gueltige_Nummer_nehmen_keiner_spaeteren_die_alte_Nummer_weg()
    {
        var path = _files.Write(PortalImportFiles.Addresses,
        [
            AddressRow(10, client: 4, number: 0, name: "Lager Ost"),
            AddressRow(11, client: 4, number: 1, name: "Lager West"),
            AddressRow(12, client: 5, number: 2, name: "Lager Nord"),
            AddressRow(13, client: 5, number: 2, name: "Lager Süd"),
            AddressRow(14, client: 5, number: 1, name: "Lager Mitte"),
        ]);
        var (flow, saved, report) = AddressFlow();

        await flow.RunAsync(path, CancellationToken.None);

        var addresses = saved.OfType<PortalAddress>().ToDictionary(address => address.LegacyId!.Value);
        addresses[11].Number.Should().Be(1, "die alte Nummer bleibt, auch wenn eine Adresse davor keine gültige hat (3.2)");
        addresses[10].Number.Should().Be(2);
        addresses[12].Number.Should().Be(2);
        addresses[14].Number.Should().Be(1);
        addresses[13].Number.Should().Be(3, "Nummer 2 ist doppelt; die erste Adresse behält sie");
        report.Issues.Should().ContainSingle(issue => issue.Contains(PortalAddressImportFlow.NumberChanged, StringComparison.Ordinal))
            .Which.Should().EndWith("(intAddrID: 10, 13).");

        // Ein späterer Lauf (Stichtag) mit neuen Altadressen: die alte Nummer bleibt, wo sie frei ist.
        var rerunPath = _files.Write(PortalImportFiles.Addresses,
        [
            AddressRow(15, client: 4, number: 0, name: "Lager neu"),
            AddressRow(16, client: 4, number: 3, name: "Lager drei"),
        ]);
        var (rerun, added, _) = AddressFlow(addresses);
        await rerun.RunAsync(rerunPath, CancellationToken.None);

        var created = added.OfType<PortalAddress>().ToDictionary(address => address.LegacyId!.Value);
        created[16].Number.Should().Be(3);
        created[15].Number.Should().Be(4);
    }

    // ---- portal-settings ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Einstellungen_Empfaenger_geprueft_Text_6_Deutsch_aus_RTF_sonst_strNotes()
    {
        var settingsPath = _files.Write(PortalImportFiles.ClientSettings,
        [
            With(Row("intCompDepID", 4), ("intDepNumber", 301), ("strOtherPagesTray", "a@example.test; kaputt; b@example.test"), ("intPriceID", 1), ("intText6_tx_key", 60), ("strNotes", "Notiz")),
            With(Row("intCompDepID", 5), ("intDepNumber", 302), ("strOtherPagesTray", null), ("intPriceID", 0), ("intText6_tx_key", 0), ("strNotes", "Danke für den Auftrag")),
            With(Row("intCompDepID", 99), ("intDepNumber", 399), ("intPriceID", 0)),
        ]);
        var textPath = _files.Write(PortalImportFiles.ClientTexts,
        [
            With(Row("intTxtDID", 600), ("intTxtID", 60), ("intLanguageID", 2), ("strText", "alt")),
            With(Row("intTxtDID", 601), ("intTxtID", 60), ("intLanguageID", 2), ("strText", @"{\rtf1\ansi Hallo \b Welt\b0}")),
            With(Row("intTxtDID", 602), ("intTxtID", 60), ("intLanguageID", 3), ("strText", "Bonjour")),
        ]);
        var saved = new List<object>();
        var (run, report) = NewRun(PortalSettingsImport.Command);
        var flow = new PortalSettingsImportFlow
        {
            Run = run,
            Clients = Clients(),
            Settings = [],
            ClientsWithAccounts = [_client4],
            Persist = (added, _) => { saved.AddRange(added); return Task.CompletedTask; },
        };

        await flow.RunAsync(settingsPath, textPath, CancellationToken.None);

        var settings = saved.OfType<PortalClientSettings>().ToDictionary(entry => entry.WmsClientId);
        settings.Keys.Should().BeEquivalentTo([_client4, _client5]);
        settings[_client4].ConfirmationRecipients.Should().Equal("a@example.test", "b@example.test");
        settings[_client4].ShowItemPrices.Should().BeTrue();
        settings[_client4].IsEnabled.Should().BeTrue("Lagerkunde mit übernommenem Konto");
        settings[_client4].ConfirmationText.Should().Contain("Welt").And.NotContain("rtf", "jüngste deutsche Zeile, aus RTF gewandelt");
        settings[_client4].LegacyId.Should().Be(4);
        settings[_client5].ConfirmationText.Should().Contain("Danke für den Auftrag");
        settings[_client5].IsEnabled.Should().BeFalse();
        settings[_client5].ShowItemPrices.Should().BeFalse();
        report.Issues.Should().Contain(issue => issue.Contains(PortalSettingsImportFlow.RecipientsInvalid, StringComparison.Ordinal) && issue.Contains("intCompDepID: 4", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(PortalSettingsImportFlow.OtherLanguages, StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains("intCompDepID: 99", StringComparison.Ordinal));
        JsonSerializer.Serialize(report).Should().NotContain("example.test");
    }

    // ---- Hilfen -------------------------------------------------------------------------------------------------

    private (string Roles, string Functions) WriteRolesAndFunctions()
    {
        var roles = _files.Write(PortalImportFiles.Roles,
        [
            With(Row("intRoleID", 1), ("strRoleName", "Intern"), ("IsWebAPI", 0)),
            With(Row("intRoleID", 3), ("strRoleName", "Portal Admin"), ("strRoleDesc", "Alles"), ("IsWebAPI", 1)),
            With(Row("intRoleID", 4, deleted: true), ("strRoleName", "Portal alt"), ("IsWebAPI", 1)),
            With(Row("intRoleID", 7, deleted: true), ("strRoleName", "Portal leer"), ("IsWebAPI", 1)),
        ]);
        var functions = _files.Write(PortalImportFiles.Functions,
        [
            With(Row("intWMSContextID", 10), ("strName", "Aufträge"), ("strMethod", "getorder")),
            With(Row("intWMSContextID", 11), ("strName", "Hersteller"), ("strMethod", "EditManufacturer")),
            With(Row("intWMSContextID", 12), ("strName", "Alt"), ("strMethod", "GetSomethingOld")),
        ]);
        return (roles, functions);
    }

    private static Dictionary<string, object?> Permission(int id, int function, int role, int client, bool enabled, bool readOnly = false, bool deleted = false) =>
        With(Row("intWMSContextAccessID", id, deleted), ("intWMSContextID", function), ("intRoleID", role), ("intCompDepID", client),
            ("IsEnabled", enabled ? 1 : 0), ("IsReadOnly", readOnly ? 1 : 0), ("IsDelete", 0));

    private static (PortalAccessImportFlow Flow, List<object> Saved, OrderImportReport Report) AccessFlow(
        Dictionary<int, PortalRole>? roles = null,
        Dictionary<Guid, PortalAccessProfile>? profiles = null)
    {
        var saved = new List<object>();
        var (run, report) = NewRun(PortalAccessImport.Command);
        var known = roles ?? [];
        var flow = new PortalAccessImportFlow
        {
            Run = run,
            Clients = Clients(),
            Roles = known,
            RoleNumbers = known.Values.ToDictionary(role => role.Number, role => role.LegacyId),
            Profiles = profiles ?? [],
            HasActiveAccountsAsync = (_, _) => Task.FromResult(false),
            Persist = (added, _) => { saved.AddRange(added); return Task.CompletedTask; },
        };
        return (flow, saved, report);
    }

    private static Dictionary<string, object?> AccountRow(
        string identity,
        int? user,
        int? assignment,
        int client,
        int role,
        string userName,
        string identityRole = "301",
        string created = "2021-03-04T10:00:00",
        int language = 2,
        bool locked = false,
        string city = "Musterstadt")
    {
        var row = With(Row("intUserCompanyID", assignment ?? 0, created: created),
            ("strIdentityId", identity),
            ("UserName", userName),
            ("Email", userName),
            ("EmailConfirmed", 1),
            ("strIdentityRole", identityRole),
            ("intIdentityRoleCount", 1),
            ("intUserID", user),
            ("strUserFirstName", "Vorname"),
            ("strUserLastName", "Nachname"),
            ("strAddress1", "Musterweg 1"),
            ("strZip", "8000"),
            ("strCity", city),
            ("strState", "ZH"),
            ("strPhone", "044 000 00 00"),
            ("strFax", "079 000 00 00"),
            ("strEMail", userName),
            ("intLanguageID", language),
            ("IsUserLocked", locked ? 1 : 0),
            ("IsUserOnline", 1),
            ("strUserDbStatus", "A"),
            ("intCompDepID", client),
            ("intRoleID", role),
            ("strUserCompanyDbStatus", "A"));
        row.Remove("dbStatus");
        row.Remove("intCompanyID");
        if (assignment is null)
        {
            row["intUserCompanyID"] = null;
        }

        return row;
    }

    private static Dictionary<string, object?> IdentityRole(string name) =>
        new() { [WmsImportSource.Column] = WmsImportSource.WmsDatabase, ["Id"] = "rolle-" + name, ["Name"] = name };

    private static (PortalAccountImportFlow Flow, List<object> Saved, OrderImportReport Report) AccountFlow(
        Dictionary<string, PortalEmailOwner>? owners = null,
        IReadOnlyList<PortalAccount>? existing = null)
    {
        var saved = new List<object>();
        var (run, report) = NewRun(PortalAccountImport.Command);
        var flow = new PortalAccountImportFlow
        {
            Run = run,
            Clients = Clients(),
            Roles = new Dictionary<int, (PortalRoleId Id, bool IsActive)> { [3] = (PortalRoleId.From(Id(300)), true) },
            Accounts = (existing ?? []).ToDictionary(account => account.LegacyIdentityId!, StringComparer.Ordinal),
            EmailOwnersAsync = (_, _) => Task.FromResult(owners ?? new Dictionary<string, PortalEmailOwner>(StringComparer.Ordinal)),
            Persist = (added, _) => { saved.AddRange(added); return Task.CompletedTask; },
        };
        return (flow, saved, report);
    }

    private static Dictionary<string, object?> AddressRow(
        int id,
        int client,
        int number,
        string name,
        int country = 0,
        string email = "",
        bool active = true,
        bool deleted = false) =>
        With(Row("intAddrID", id, deleted),
            ("intAddrNo", number),
            ("intBuildingNo", 2),
            ("strShortName", "K" + id),
            ("strName", name),
            ("strFirstName", null),
            ("strAddress1", "Musterweg " + id),
            ("strAddress2", null),
            ("strAddress3", "2. Stock"),
            ("strAddress4", "Code " + id),
            ("intCountryID", country),
            ("strZip", "8000"),
            ("strCity", "Musterstadt"),
            ("strPhone1", "044 000 05 00"),
            ("strPhone2", "079 000 05 00"),
            ("strEMail", email),
            ("strWeb", null),
            ("IsActive", active ? 1 : 0),
            ("intCompDepID", client));

    private static (PortalAddressImportFlow Flow, List<object> Saved, OrderImportReport Report) AddressFlow(Dictionary<int, PortalAddress>? existing = null)
    {
        var saved = new List<object>();
        var (run, report) = NewRun(PortalAddressImport.Command);
        var addresses = existing ?? [];
        var flow = new PortalAddressImportFlow
        {
            Run = run,
            Clients = Clients(),
            Countries = new Dictionary<int, Guid> { [41] = Id(410) },
            Addresses = addresses,
            Numbers = addresses.Values.GroupBy(address => address.WmsClientId).ToDictionary(group => group.Key, group => group.Select(address => address.Number).ToHashSet()),
            Persist = (added, _) => { saved.AddRange(added); return Task.CompletedTask; },
        };
        return (flow, saved, report);
    }
}
#endif
