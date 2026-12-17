#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.SystemAdmin.Application.Navigation;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskRights;

/// <summary>
/// Probelauf des Bericht-Befehls <c>xslager-desk-rights</c> mit erfundenen Exporten (Paket OW, Entwurf WMS Teil 2, 7.4);
/// alle Werte erfunden, der Befehl schreibt nie in die Datenbank.
/// </summary>
public sealed class XsLagerDeskRightsTests : IDisposable
{
    private const string Wms = "XS_WMS_DATA_Welti";
    private const string Mandant = "3ec316d8-cc70-4ea3-84ef-4890668ba77b";
    private const string Lager = "64b9f589-00ec-4914-84bf-066f14cf6274";
    private const string Offerte = "1dc839e1-6499-4e1b-abb6-2b2a51b725f5";
    private const string Schnellerfassung = "6654c00a-6acb-4e35-89a6-0efe0989cdaa";
    private const string AppLager = "11111111-2222-3333-4444-555555555555";
    private const string AppDispo = "AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE";
    private static readonly Guid _userA = new("00000000-0000-7000-8000-000000000001");
    private static readonly Guid _userB = new("00000000-0000-7000-8000-000000000002");
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "helios-ow-" + Guid.NewGuid().ToString("N"));

    public XsLagerDeskRightsTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Bericht_bildet_Rollen_Benutzer_und_Rechte_ab()
    {
        WriteAll();

        var report = await XsLagerDeskRightsFlow.BuildAsync(_folder, HeliosUsers(), CancellationToken.None);

        report.DryRun.Should().BeTrue();
        report.Roles.Select(role => (role.LegacyRoleId, role.RoleName)).Should().Equal((1, "Lager"));
        var role = report.Roles[0];
        role.Users.Select(user => (user.LegacyUserId, user.Match, user.HeliosUserId)).Should().Equal(
            (10, "Personal-Nr.", _userA), (11, "Benutzername", _userB), (12, "keine", null));
        role.Users[0].LegacyClientIds.Should().Equal(4, 8);
        role.Users[0].IsAdministrator.Should().BeTrue();

        Mask(role, "WmsClient").Permissions.Should().Equal("warehouse.wms.clients.view");
        Mask(role, "WmsItem").FromEntry.Should().BeFalse();
        Mask(role, "WmsItem").Permissions.Should().Equal("warehouse.wms.items.view", "warehouse.wms.items.edit", "warehouse.wms.items.delete");
        Mask(role, "Warehouse").Permissions.Should().Equal("warehouse.stock.view", "warehouse.stock.edit", "warehouse.stock.wmsbins", "warehouse.stock.wmsclosetask");
        Mask(role, "WmsDeskBooking").Permissions.Should().Equal("warehouse.wms.deskbookings.view", "warehouse.wms.deskbookings.edit");
        Mask(role, "OrderAdd").Permissions.Should().Contain("warehouse.wms.quickorders.edit");
        Mask(role, "Order").Permissions.Should().Contain("order.orders.view");
        Mask(role, "ContextAccessWeb").Permissions.Should().Equal("warehouse.wms.portalaccess.view", "warehouse.wms.portalaccess.edit", "warehouse.wms.portalaccess.delete");
        role.Masks.Should().HaveCount(10);
        report.Issues.Should().Contain(issue => issue.StartsWith("«WmsReports»", StringComparison.Ordinal) && issue.Contains("nur ihr eigenes Recht", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("«WmsClient»", StringComparison.Ordinal) && issue.Contains("Auftrag Schnellerfassung", StringComparison.Ordinal));

        report.UnmappedContexts.Should().ContainSingle().Which.ContextId.Should().Be(Offerte);
        report.UsersWithoutHeliosAccount.Select(user => user.LegacyUserId).Should().Equal(12);
        report.Counts["Rollen des Kundenportals (IsWebAPI, Teil 4; nicht abgebildet)"].Should().Be(1);
        report.Counts["Zuordnungen zu Rollen des Kundenportals (Teil 4)"].Should().Be(1);
        report.Counts["Zuordnungen zu gelöschten oder unbekannten Benutzern"].Should().Be(1);
        report.Counts["Rechte-Zeilen doppelt je Rolle und Context (die letzte gilt)"].Should().Be(1);

        var path = Path.Combine(_folder, "out", "xslager-desk-rights-report.json");
        await XsLagerDeskRightsFlow.WriteAsync(report, path, CancellationToken.None);
        var json = await File.ReadAllTextAsync(path);
        json.Should().NotContain("Anna").And.NotContain("Muster").And.Contain("\"DryRun\": true").And.Contain("\"RoleName\": \"Lager\"");
        report.Summary().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Nur_die_Zeilen_der_AppID_von_XS_Lager_zaehlen()
    {
        // Die Zeile der fremden AppID (XS:Dispo) steht zuletzt; ohne Filter gälte sie (voller Zugriff).
        WriteAll(access:
        [
            Access(Wms, 1, Mandant, enabled: 1, visible: 1, readOnly: 1, delete: 0),
            Access(Wms, 1, Schnellerfassung, enabled: 1, visible: 1, readOnly: 0, delete: 0),
            Access(Wms, 1, Mandant, enabled: 1, visible: 1, readOnly: 0, delete: 1, app: AppDispo),
        ]);

        var report = await XsLagerDeskRightsFlow.BuildAsync(_folder, HeliosUsers(), CancellationToken.None);

        Mask(report.Roles[0], "WmsClient").Permissions.Should().Equal("warehouse.wms.clients.view");
        report.Counts["Rechte-Zeilen anderer AppID (vom Programm nie gelesen)"].Should().Be(1);
        report.Counts.Should().NotContainKey("Rechte-Zeilen doppelt je Rolle und Context (die letzte gilt)");
    }

    [Fact]
    public async Task Zwei_AppID_auf_den_Contexts_von_XS_Lager_brechen_ab()
    {
        WriteAll(access:
        [
            Access(Wms, 1, Schnellerfassung, enabled: 1, visible: 1, readOnly: 0, delete: 0),
            Access(Wms, 1, Schnellerfassung, enabled: 1, visible: 1, readOnly: 0, delete: 0, app: AppDispo),
        ]);

        var act = () => XsLagerDeskRightsFlow.BuildAsync(_folder, HeliosUsers(), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*nicht eindeutig*");
    }

    [Fact]
    public async Task Zwei_AppID_ohne_Context_von_XS_Lager_brechen_ab()
    {
        WriteAll(access:
        [
            Access(Wms, 1, Mandant, enabled: 1, visible: 1, readOnly: 0, delete: 0),
            Access(Wms, 1, Lager, enabled: 1, visible: 1, readOnly: 0, delete: 0, app: AppDispo),
        ]);

        var act = () => XsLagerDeskRightsFlow.BuildAsync(_folder, HeliosUsers(), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*nicht bestimmen*");
    }

    [Theory]
    [InlineData("WmsClient", "warehouse.wms.clients", true)]
    [InlineData("ItemPriceModel", "warehouse.wms.pricemodels", true)]
    [InlineData("OrderAdd", "warehouse.wms.quickorders", true)]
    [InlineData("WmsScanner", "warehouse.wms.scanner", true)]
    [InlineData("ContextAccessWeb", "warehouse.wms.portalaccess", true)]
    [InlineData("SignInDevices", "systemadmin.devices", true)]
    [InlineData("Warehouse", "warehouse.stock", false)]
    [InlineData("RentAccount", "warehouse.rentaccounts", false)]
    [InlineData("Currency", "finance.currencies", false)]
    [InlineData("Dashboard", null, false)]
    public void Masken_die_XS_Dispo_nicht_kannte(string key, string? prefix, bool unknownToErp)
    {
        var screen = new ScreenDefinition(key, key, Guid.NewGuid(), prefix);

        XsLagerDeskRightsScreens.IsUnknownToErp(screen).Should().Be(unknownToErp);
    }

    [Fact]
    public void Im_heutigen_Katalog_sind_Handbuchung_und_Handgeraete_dem_ERP_fremd()
    {
        var unknown = MenuCatalog.Default.Screens.Where(XsLagerDeskRightsScreens.IsUnknownToErp).Select(screen => screen.Key).ToList();

        unknown.Should().Contain(new[] { "WmsDeskBooking", "SignInDevices" });
        unknown.Should().NotContain(new[] { "Warehouse", "Order", "Currency", "ContextAccess" });
    }

    [Fact]
    public async Task Fremde_Datenbank_bricht_ab()
    {
        WriteAll(source: "XS_ERP_V250_Welti");

        var act = () => XsLagerDeskRightsFlow.BuildAsync(_folder, HeliosUsers(), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*WMS-Datenbank*");
    }

    [Fact]
    public async Task Spalte_mit_Zugangsdaten_bricht_ab()
    {
        WriteAll(extraUserColumn: "strPsw");

        var act = () => XsLagerDeskRightsFlow.BuildAsync(_folder, HeliosUsers(), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*strPsw*");
    }

    [Fact]
    public async Task Fehlender_Export_bricht_ab()
    {
        WriteAll();
        File.Delete(Path.Combine(_folder, XsLagerDeskRights.UserFile));

        var act = () => XsLagerDeskRightsFlow.BuildAsync(_folder, HeliosUsers(), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*WMS_RightsUser.json*");
    }

    private static XsLagerMaskRights Mask(XsLagerRoleRights role, string screenKey) => role.Masks.Single(mask => mask.ScreenKey == screenKey);

    private static List<(Guid Id, int? AbacusNumber, string UserName)> HeliosUsers() => [(_userA, 4711, "a.muster"), (_userB, null, "Anna")];

    private void WriteAll(string source = Wms, string? extraUserColumn = null, IReadOnlyList<Dictionary<string, object?>>? access = null)
    {
        Write(XsLagerDeskRights.RoleFile,
        [
            Row(source, ("intRoleID", 1), ("strRoleName", "Lager"), ("IsWebAPI", 0), ("dbStatus", "A")),
            Row(source, ("intRoleID", 2), ("strRoleName", "Portal"), ("IsWebAPI", 1), ("dbStatus", "A")),
            Row(source, ("intRoleID", 3), ("strRoleName", "Alt"), ("IsWebAPI", 0), ("dbStatus", "D")),
        ]);
        Write(XsLagerDeskRights.ContextAccessFile, access ??
        [
            Access(source, 1, Mandant, enabled: 1, visible: 1, readOnly: 0, delete: 1),
            Access(source, 1, Mandant, enabled: 1, visible: 1, readOnly: 1, delete: 0),
            Access(source, 1, Lager, enabled: 1, visible: 1, readOnly: 0, delete: 0),
            Access(source, 1, Offerte, enabled: 1, visible: 1, readOnly: 0, delete: 1),
            Access(source, 2, Mandant, enabled: 1, visible: 1, readOnly: 0, delete: 1),
        ]);
        Write(XsLagerDeskRights.UserCompanyFile,
        [
            Membership(source, 1, user: 10, client: 4, role: 1, admin: 1),
            Membership(source, 2, user: 10, client: 8, role: 1, admin: 0),
            Membership(source, 3, user: 11, client: 4, role: 1, admin: 0),
            Membership(source, 4, user: 12, client: 4, role: 1, admin: 0),
            Membership(source, 5, user: 13, client: 4, role: 1, admin: 0),
            Membership(source, 6, user: 11, client: 4, role: 2, admin: 0),
        ]);
        var users = new List<Dictionary<string, object?>>
        {
            Row(source, ("intUserID", 10), ("intAbacusID", 4711), ("strUserName", "Muster"), ("dbStatus", "A")),
            Row(source, ("intUserID", 11), ("intAbacusID", 0), ("strUserName", "Anna"), ("dbStatus", "A")),
            Row(source, ("intUserID", 12), ("intAbacusID", 999), ("strUserName", "Beispiel"), ("dbStatus", "A")),
            Row(source, ("intUserID", 13), ("intAbacusID", 13), ("strUserName", "Weg"), ("dbStatus", "D")),
        };
        if (extraUserColumn is not null)
        {
            users[0][extraUserColumn] = "x";
        }

        Write(XsLagerDeskRights.UserFile, users);
    }

    private static Dictionary<string, object?> Access(string source, int role, string context, int enabled, int visible, int readOnly, int delete, string app = AppLager) =>
        Row(source, ("intRoleID", role), ("ContextID", context), ("IsEnabled", enabled), ("IsVisible", visible), ("IsReadonly", readOnly), ("IsDelete", delete),
            ("AppID", app), ("intCompanyID", 1), ("dbStatus", "A"));

    private static Dictionary<string, object?> Membership(string source, int id, int user, int client, int role, int admin) =>
        Row(source, ("intUserCompanyID", id), ("intUserID", user), ("intCompDepID", client), ("intRoleID", role), ("IsAdministrator", admin), ("intCompanyID", 1), ("dbStatus", "A"));

    private static Dictionary<string, object?> Row(string source, params (string Column, object? Value)[] values)
    {
        var row = new Dictionary<string, object?> { ["strSourceDb"] = source };
        foreach (var (column, value) in values)
        {
            row[column] = value;
        }

        return row;
    }

    private void Write(string file, IEnumerable<Dictionary<string, object?>> rows) =>
        File.WriteAllText(Path.Combine(_folder, file), JsonSerializer.Serialize(rows.ToList()));
}
#endif
