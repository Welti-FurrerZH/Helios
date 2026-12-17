using System.Text.Json;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.Warehouse.Application.Wms.Common;

namespace Helios.LegacyImport;

// Zeilen, Abbildung und Bericht des Befehls «xslager-desk-rights» (Paket OW; Entwurf WMS Teil 2, 7.4). Ohne
// Datenzugriff. Der Bericht nennt Schlüssel und Zahlen: alte Schlüssel, Personal-Nr., Helios-Ids, Masken-Schlüssel
// und Rechte, dazu die Namen der Rollen (keine Personendaten; der Administrator ordnet die Rollen danach zu,
// Entwurf 7.4, 10.1); nie Namen von Benutzern.

/// <summary>Rolle aus <c>WMS_RightsRole.json</c>.</summary>
internal sealed record XsLagerRoleRow : WmsLegacyRow
{
    public const string IdColumn = "intRoleID";

    /// <summary><c>IsWebAPI</c>: Rolle des Kundenportals (Teil 4), nicht des Programms XS:Lager.</summary>
    public bool IsPortalRole { get; init; }

    /// <summary><c>strRoleName</c>, ohne Leerzeichen am Rand; leer, wenn keiner eingetragen ist.</summary>
    public string Name { get; init; } = string.Empty;

    public static XsLagerRoleRow Parse(JsonElement row)
    {
        XsLagerDeskRightsGuard.Check(row);
        return new()
        {
            Id = LegacyJson.ReadRequiredInt(row, IdColumn),
            IsDeleted = OrderJson.IsDeleted(row),
            SourceDb = Source(row),
            IsPortalRole = OrderJson.Flag(row, "IsWebAPI"),
            Name = (OrderJson.Text(row, "strRoleName") ?? string.Empty).Trim(),
        };
    }
}

/// <summary>Rechte einer Rolle auf einem Context aus <c>WMS_RightsContextAccess.json</c> (Tabelle ohne Schlüssel).</summary>
internal sealed record XsLagerContextAccessRow : WmsLegacyRow
{
    public int RoleId { get; init; }

    /// <summary>GUID des Contexts; <c>null</c>, wenn der Wert keine GUID ist.</summary>
    public Guid? ContextId { get; init; }

    /// <summary>Anwendung, für die das Programm die Rechte liest (<c>xsp_SYST_GetContextAccessList</c>).</summary>
    public string AppId { get; init; } = string.Empty;

    public bool IsEnabled { get; init; }

    public bool IsVisible { get; init; }

    public bool IsReadOnly { get; init; }

    public bool CanDelete { get; init; }

    public AccessRights Rights => new(IsEnabled, IsVisible, IsReadOnly, CanDelete);

    public static XsLagerContextAccessRow Parse(JsonElement row)
    {
        XsLagerDeskRightsGuard.Check(row);
        var context = (OrderJson.Text(row, "ContextID") ?? string.Empty).Trim();
        return new()
        {
            CompanyId = OrderJson.Key(row, "intCompanyID"),
            IsDeleted = OrderJson.IsDeleted(row),
            SourceDb = Source(row),
            RoleId = OrderJson.Key(row, "intRoleID"),
            ContextId = Guid.TryParse(context, out var contextId) ? contextId : null,
            AppId = (OrderJson.Text(row, "AppID") ?? string.Empty).Trim().ToUpperInvariant(),
            IsEnabled = OrderJson.Flag(row, "IsEnabled"),
            IsVisible = OrderJson.Flag(row, "IsVisible"),
            IsReadOnly = OrderJson.Flag(row, "IsReadonly"),
            CanDelete = OrderJson.Flag(row, "IsDelete"),
        };
    }
}

/// <summary>Zuordnung Benutzer – Lagerkunde – Rolle aus <c>WMS_RightsUserCompany.json</c>.</summary>
internal sealed record XsLagerUserCompanyRow : WmsLegacyRow
{
    public const string IdColumn = "intUserCompanyID";

    public int UserId { get; init; }

    /// <summary><c>intCompDepID</c>: Lagerkunde («Mandant»).</summary>
    public int ClientId { get; init; }

    public int RoleId { get; init; }

    public bool IsAdministrator { get; init; }

    public static XsLagerUserCompanyRow Parse(JsonElement row)
    {
        XsLagerDeskRightsGuard.Check(row);
        return new()
        {
            Id = LegacyJson.ReadRequiredInt(row, IdColumn),
            CompanyId = OrderJson.Key(row, "intCompanyID"),
            IsDeleted = OrderJson.IsDeleted(row),
            SourceDb = Source(row),
            UserId = OrderJson.Key(row, "intUserID"),
            ClientId = OrderJson.Key(row, "intCompDepID"),
            RoleId = OrderJson.Key(row, "intRoleID"),
            IsAdministrator = OrderJson.Flag(row, "IsAdministrator"),
        };
    }
}

/// <summary>Benutzer aus <c>WMS_RightsUser.json</c>; der Name dient nur der Zuordnung und erscheint nie im Bericht.</summary>
internal sealed record XsLagerUserRow : WmsLegacyRow
{
    public const string IdColumn = "intUserID";

    /// <summary><c>intAbacusID</c>: Personal-Nr.</summary>
    public int PersonnelNumber { get; init; }

    public string? UserName { get; init; }

    public static XsLagerUserRow Parse(JsonElement row)
    {
        XsLagerDeskRightsGuard.Check(row);
        return new()
        {
            Id = LegacyJson.ReadRequiredInt(row, IdColumn),
            IsDeleted = OrderJson.IsDeleted(row),
            SourceDb = Source(row),
            PersonnelNumber = OrderJson.Key(row, "intAbacusID"),
            UserName = OrderJson.Text(row, "strUserName"),
        };
    }
}

/// <summary>Bricht ab, wenn ein Export eine Spalte mit Zugangsdaten trägt (Schutz wie bei <c>identity</c>).</summary>
internal static class XsLagerDeskRightsGuard
{
    private static readonly string[] _blocked = ["password", "passwort", "psw", "signature", "token", "pin"];

    public static void Check(JsonElement row)
    {
        foreach (var property in row.EnumerateObject())
        {
            var name = property.Name;
            if (_blocked.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException($"Spalte «{name}» gehört nicht in den Export von xslager-desk-rights; Befehl abgebrochen.");
            }
        }
    }
}

/// <summary>Helios-Maske mit dem Präfix ihrer Rechte und den Zusatzrechten (wie <c>MenuCatalog.ExtraPermissions</c>).</summary>
internal sealed record XsLagerScreenTarget(string ScreenKey, string Prefix, IReadOnlyList<(string Suffix, Func<AccessRights, bool> Applies)> Extras)
{
    /// <summary>Die Rechte, die eine Rolle mit diesen Schaltern auf der Helios-Maske erhielte (wie <c>MenuCatalog.PermissionsFor</c>).</summary>
    public IReadOnlyList<string> PermissionsFor(AccessRights rights)
    {
        var permissions = new List<string>();
        if (rights.MayView)
        {
            permissions.Add(Prefix + ".view");
        }

        if (rights.MayEdit)
        {
            permissions.Add(Prefix + ".edit");
        }

        if (rights.MayDelete)
        {
            permissions.Add(Prefix + ".delete");
        }

        permissions.AddRange(Extras.Where(extra => extra.Applies(rights)).Select(extra => Prefix + extra.Suffix));
        return permissions;
    }
}

/// <summary>Ein Context von XS:Lager und die Helios-Masken, auf die seine Rechte zeigen.</summary>
internal sealed record XsLagerContextMapping(string Context, Guid ContextId, IReadOnlyList<XsLagerScreenTarget> Targets);

/// <summary>
/// Abbildung der WMS-Contexts auf die Helios-Masken (Entwurf WMS Teil 2, 7.4; Kennungen aus
/// <c>output/sys/XS_WMS_SYS_Welti/context_index.json</c>). Die Präfixe stammen aus <see cref="WmsPermissions"/>.
/// </summary>
internal static class XsLagerContextMappings
{
    public static IReadOnlyList<XsLagerContextMapping> All { get; } =
    [
        Simple("CompanyDepartment", "3ec316d8-cc70-4ea3-84ef-4890668ba77b", "WmsClient", WmsPermissions.ClientsView),
        Simple("Item", "fae290f0-e352-4fa9-b691-2ab319eb285e", "WmsItem", WmsPermissions.ItemsView),
        Simple("ItemGroup", "75cfd48c-2dab-49cd-9798-b7e085486801", "WmsItemGroup", WmsPermissions.ItemGroupsView),
        Simple("ItemCategory", "131ba3eb-3b00-4d6c-848d-4ace7994cb7f", "WmsItemCategory", WmsPermissions.ItemCategoriesView),
        Simple("ItemPriceModel", "d8781172-5413-48c1-bf45-b5a907555470", "ItemPriceModel", WmsPermissions.PriceModelsView),
        Simple("OrderAdd", "6654c00a-6acb-4e35-89a6-0efe0989cdaa", "OrderAdd", WmsPermissions.QuickOrdersEdit),
        // Menü «Extra» → «Zugriffsberechtigung Web» (WCTX/Dispo:186): Portalrechte, in Helios Maske «ContextAccessWeb» (Teil 4).
        Simple("ContextAccessWeb", "4ae5b225-d235-4f4d-9dd2-7e1246ae2966", "ContextAccessWeb", WmsPermissions.PortalAccessView),
        new(
            "Warehouse",
            new Guid("64b9f589-00ec-4914-84bf-066f14cf6274"),
            [
                new XsLagerScreenTarget(
                    "Warehouse",
                    PrefixOf(WmsPermissions.StockView),
                    [
                        (SuffixOf(WmsPermissions.LocationsEdit), rights => rights.MayEdit),
                        (SuffixOf(WmsPermissions.LocationsDeleteBins), rights => rights.MayDelete),
                        (SuffixOf(WmsPermissions.CloseTask), rights => rights.MayEdit),
                    ]),
                new XsLagerScreenTarget("WmsDeskBooking", PrefixOf(WmsPermissions.DeskBookingsView), []),
            ]),
        Simple("Order", "c1fce6ce-e103-4adc-a2a9-8e3976e9f836", "Order", WmsPermissions.OrdersView),
    ];

    /// <summary>
    /// Contexts, die es nur in XS:Lager gibt, nicht in XS:Dispo (Menü <c>WCTX/Dispo:142</c>, <c>:153</c>, <c>:186</c>):
    /// «Artikel-Preismodell», «Auftrag Schnellerfassung», «Zugriffsberechtigung Web». Ihre Rechte-Zeilen tragen die
    /// AppID des Programms XS:Lager; Zeilen anderer AppID (von XS:Dispo mitkopiert) liest das Programm nie
    /// (<c>xsp_SYST_GetContextAccessList</c>: <c>AppID = @AppID</c>).
    /// </summary>
    public static IReadOnlySet<Guid> WmsOnlyContextIds { get; } = new HashSet<Guid>
    {
        new("d8781172-5413-48c1-bf45-b5a907555470"),
        new("6654c00a-6acb-4e35-89a6-0efe0989cdaa"),
        new("4ae5b225-d235-4f4d-9dd2-7e1246ae2966"),
    };

    /// <summary>Präfix eines Rechts: «warehouse.wms.clients.view» → «warehouse.wms.clients».</summary>
    public static string PrefixOf(string permission) => permission[..permission.LastIndexOf('.')];

    private static string SuffixOf(string permission) => permission[permission.LastIndexOf('.')..];

    private static XsLagerContextMapping Simple(string context, string contextId, string screenKey, string anyPermission) =>
        new(context, new Guid(contextId), [new XsLagerScreenTarget(screenKey, PrefixOf(anyPermission), [])]);
}

/// <summary>Bericht von <c>xslager-desk-rights</c>. Nennt Schlüssel, Zahlen und Rollennamen, nie Benutzernamen.</summary>
public sealed class XsLagerDeskRightsReport
{
    public string Command { get; init; } = XsLagerDeskRights.Command;

    public string Tables { get; init; } = "tblRole, xst_ContextAccess, tblUserCompany, tblUser (WMS-Datenbank)";

    /// <summary>Der Befehl schreibt nie (Entwurf 7.4); der Bericht ist immer ein Probelauf.</summary>
    public bool DryRun => true;

    /// <summary>Regel für Contexts ohne Eintrag einer Rolle.</summary>
    public string MissingEntryRule { get; init; } =
        "ohne Eintrag gilt voller Zugriff (berechtigt, sichtbar, Löschen), wie xsp_SYST_InitContextAccess ihn anlegt";

    public SortedDictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);

    /// <summary>Je Rolle des Programms XS:Lager (nicht gelöscht, keine Portalrolle) Benutzer und abgebildete Rechte.</summary>
    public List<XsLagerRoleRights> Roles { get; } = [];

    /// <summary>WMS-Benutzer mit Zuordnung zu einer Rolle des Programms, aber ohne Helios-Konto (von Hand anlegen, F-13).</summary>
    public List<XsLagerUnmatchedUser> UsersWithoutHeliosAccount { get; } = [];

    /// <summary>Contexts mit Rechte-Zeilen, die dieser Bericht nicht abbildet (ERP-Kopien in XS:Lager).</summary>
    public List<XsLagerUnmappedContext> UnmappedContexts { get; } = [];

    public List<string> Issues { get; } = [];

    public void Count(string key, int amount = 1)
    {
        Counts.TryGetValue(key, out var current);
        Counts[key] = current + amount;
    }

    public string Summary() => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"{Command} ({Tables}): {Roles.Count} Rollen des Programms, {Roles.Sum(role => role.Users.Count)} Benutzerzuordnungen, " +
        $"{Roles.Sum(role => role.Users.Count(user => user.HeliosUserId is not null))} mit Helios-Konto, " +
        $"{UsersWithoutHeliosAccount.Count} Benutzer ohne Helios-Konto, {UnmappedContexts.Count} Contexts ohne Abbildung [Bericht, nichts gespeichert]");
}

/// <summary>Eine Rolle des Programms mit ihren Benutzern und den Rechten auf den Helios-Masken.</summary>
/// <param name="LegacyRoleId"><c>intRoleID</c>.</param>
/// <param name="RoleName"><c>strRoleName</c> (Name der Rolle, keine Personendaten); leer ohne Namen.</param>
public sealed record XsLagerRoleRights(int LegacyRoleId, string RoleName, IReadOnlyList<XsLagerRoleUser> Users, IReadOnlyList<XsLagerMaskRights> Masks);

/// <summary>Benutzer einer Rolle.</summary>
/// <param name="LegacyUserId"><c>intUserID</c>.</param>
/// <param name="PersonnelNumber">Personal-Nr. (<c>intAbacusID</c>); 0, wenn keine eingetragen ist.</param>
/// <param name="Match">Weg der Zuordnung: «Personal-Nr.», «Benutzername» oder «keine».</param>
/// <param name="HeliosUserId">Id des Helios-Benutzers; <c>null</c> ohne Zuordnung.</param>
/// <param name="IsAdministrator">In mindestens einer Zuordnung Administrator (<c>tblUserCompany.IsAdministrator</c>).</param>
/// <param name="LegacyClientIds">Lagerkunden (<c>intCompDepID</c>) der Zuordnungen mit dieser Rolle.</param>
public sealed record XsLagerRoleUser(int LegacyUserId, int PersonnelNumber, string Match, Guid? HeliosUserId, bool IsAdministrator, IReadOnlyList<int> LegacyClientIds);

/// <summary>Rechte einer Rolle auf einer Helios-Maske, abgeleitet aus einem Context von XS:Lager.</summary>
/// <param name="LegacyContext">Name des Contexts in XS:Lager, z. B. «CompanyDepartment» (Maske «Mandant»).</param>
/// <param name="ScreenKey">Schlüssel der Helios-Maske im Masken-Katalog.</param>
/// <param name="FromEntry">Aus einer Zeile von <c>xst_ContextAccess</c>; sonst die Regel für fehlende Einträge.</param>
/// <param name="Permissions">Rechte, die die Maske in Helios mit diesen Schaltern ergäbe.</param>
public sealed record XsLagerMaskRights(
    string LegacyContext,
    string ScreenKey,
    bool FromEntry,
    bool IsEnabled,
    bool IsVisible,
    bool IsReadOnly,
    bool CanDelete,
    IReadOnlyList<string> Permissions);

/// <summary>WMS-Benutzer ohne Helios-Konto.</summary>
public sealed record XsLagerUnmatchedUser(int LegacyUserId, int PersonnelNumber, IReadOnlyList<int> LegacyRoleIds);

/// <summary>Context mit Rechte-Zeilen ohne Abbildung.</summary>
/// <param name="ContextId">GUID des Contexts, wie im Export.</param>
/// <param name="Rows">Zeilen (nicht gelöscht) der Rollen des Programms.</param>
public sealed record XsLagerUnmappedContext(string ContextId, int Rows);

/// <summary>
/// Masken, die XS:Dispo nicht kannte: alle Masken des WMS (Präfix <c>warehouse.wms.</c>, auch «Lager: Kundenartikel
/// buchen», «Artikel-Preismodell», «Auftrag Schnellerfassung», «Zugriffsberechtigung Web») und «Handgeräte». Das Original
/// legte fehlende Einträge nur für die Contexts des eigenen Menüs mit vollem Zugriff an (<c>xsp_SYST_InitContextAccess</c>
/// liest die <c>ShowContext</c>-Einträge des ERP-Menüs); die Übernahme der ERP-Rollen (<c>identity</c>) ergänzt diese
/// Masken darum nicht als Vollzugriff. Ihre Rechte vergibt der Administrator nach diesem Bericht (F-WM-6, F-13).
/// </summary>
public static class XsLagerDeskRightsScreens
{
    private const string WmsPrefix = "warehouse.wms.";

    /// <summary><c>true</c>, wenn die Maske dem ERP fremd ist und ohne Eintrag keinen Vollzugriff erhalten darf.</summary>
    public static bool IsUnknownToErp(ScreenDefinition screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return screen.PermissionPrefix is { } prefix
            && (prefix.StartsWith(WmsPrefix, StringComparison.Ordinal) || string.Equals(prefix, SignInDevicePermissions.Prefix, StringComparison.Ordinal));
    }
}
