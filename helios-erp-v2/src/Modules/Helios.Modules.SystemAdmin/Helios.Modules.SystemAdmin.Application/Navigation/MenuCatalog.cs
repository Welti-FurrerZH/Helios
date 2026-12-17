using System.Collections.Frozen;
using System.Text.Json;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Domain.Identity;

namespace Helios.Modules.SystemAdmin.Application.Navigation;

/// <summary>Eine Maske des Menükatalogs.</summary>
/// <param name="Key">Stabiler Schlüssel, z. B. «Currency». Rechte-Einträge verweisen darauf.</param>
/// <param name="Title">Titel des Menüpunkts.</param>
/// <param name="LegacyContextId">GUID des Contexts im Altsystem; dient der Übernahme der Rechte.</param>
/// <param name="PermissionPrefix">
/// Präfix der Berechtigungen, die die Maske auf dem Server schützen (z. B. <c>finance.currencies</c>),
/// oder <c>null</c>, solange zur Maske noch keine Funktion gebaut ist.
/// </param>
public sealed record ScreenDefinition(string Key, string Title, Guid LegacyContextId, string? PermissionPrefix);

/// <summary>Ein Knoten des Menübaums: Untermenü, Menüpunkt mit Maske oder Trennlinie.</summary>
public sealed record MenuNode(string Title, string? ScreenKey, bool IsSeparator, IReadOnlyList<MenuNode> Children);

/// <summary>
/// Menü und Masken des Systems. Aufbau, Titel und Reihenfolge stammen aus dem Hauptmenü des
/// Originals (Context «Dispo») und liegen als <c>menu.json</c> in dieser Assembly; erzeugt
/// wird die Datei von <c>scripts/18_export_menu_catalog.py</c>.
/// </summary>
public sealed class MenuCatalog
{
    private const string ResourceName = "Helios.Modules.SystemAdmin.Application.Navigation.menu.json";

    /// <summary>
    /// Berechtigungs-Präfix je Maske. Eine Maske erhält hier einen Eintrag, sobald das
    /// zuständige Modul ihre erste Funktion baut; die Schreibweise muss mit den
    /// Berechtigungs-Konstanten jenes Moduls übereinstimmen.
    /// </summary>
    private static readonly FrozenDictionary<string, string> PermissionPrefixes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Currency"] = "finance.currencies",
        ["VAT"] = "finance.vat",
        ["Bank"] = "finance.banks",
        ["ItemCategory"] = "item.categories",
        ["AddressSalutation"] = "address.salutations",
        ["ItemGroup"] = "item.groups",
        ["ResourceFunction"] = "employee.functions",
        ["TextFilter"] = "address.filterterms",
        ["Company"] = "systemadmin.companies",
        ["CompanyDepartment"] = "systemadmin.departments",
        ["TypeMaster"] = "systemadmin.types",
        ["TextDashboard"] = "systemadmin.notices",
        ["UserReplacement"] = "systemadmin.replacements",
        ["CustomerGroup"] = "customer.groups",
        ["LedgerAccount"] = "finance.ledgeraccounts",
        ["UserAuditRole"] = "systemadmin.approvallimits",
        ["Contract"] = "quotation.contracts",
        ["TextBlock"] = "document.textblocks",
        ["MailText"] = "quotation.mailtexts",
        ["TmpResourceGroup"] = "employee.agencies",
        ["TextDocument"] = "document.textdocuments",
        ["CalculationTemplate"] = "quotation.calculationtemplates",
        ["ProjectChecklist"] = "project.checklists",
        ["Project"] = "project.dossiers",
        ["Quotation"] = "quotation.offers",
        ["Order"] = "order.orders",
        ["PostOrderDetail"] = "order.feedback",
        ["Invoice"] = "invoice.invoices",
        ["InvoiceSeries"] = "invoice.series",
        ["ExportMaster"] = "tablet.transfer",
        ["Scheduling"] = "disposition.board",
        ["Planning"] = "disposition.planning",
        ["TmpResourceGroupSendOrder"] = "disposition.agencyorders",
        ["Template"] = "document.templates",
        ["PrintLayout"] = "document.printlayouts",
        ["Item"] = "item.items",
        ["Vehicle"] = "employee.vehicles",
        ["Address"] = "address.addresses",
        ["TmpEmployee"] = "employee.agencyemployees",
        ["TmpVehicle"] = "employee.agencyvehicles",
        ["Employee"] = "employee.employees",
        ["Customer"] = "customer.customers",
        ["ItemPrice"] = "item.prices",
        ["Warehouse"] = "warehouse.stock",
        ["WmsDeskBooking"] = "warehouse.wms.deskbookings",
        ["WmsClient"] = "warehouse.wms.clients",
        ["WmsItem"] = "warehouse.wms.items",
        ["WmsItemGroup"] = "warehouse.wms.itemgroups",
        ["WmsItemCategory"] = "warehouse.wms.itemcategories",
        ["ItemPriceModel"] = "warehouse.wms.pricemodels",
        ["OrderAdd"] = "warehouse.wms.quickorders",
        ["WmsReports"] = "warehouse.wms.reports",
        ["WmsScanner"] = "warehouse.wms.scanner",
        ["WmsScannerSetup"] = "warehouse.wms.scannersetup",
        ["WmsTracking"] = "warehouse.wms.tracking",
        ["ContextAccessWeb"] = "warehouse.wms.portalaccess",
        ["RentAccount"] = "warehouse.rentaccounts",
        ["ProjectTransferRentItem"] = "warehouse.renttransfer",
        ["WarehouseInventory"] = "warehouse.inventory",
        ["CustomerWarehouse"] = "warehouse.customerstorage",
        ["CustomerGoods"] = "warehouse.goods",
        ["CustomerGoodsCorrBooking"] = "warehouse.goodscorrections",
        ["DeliveryNoteMaintain"] = "order.materialslips",
        ["PrintNoteOfMaterial"] = "order.deliverynotes",
        ["PrintEmptyNoteOfMaterial"] = "order.emptymaterialslips",
        ["PrintOrderPapers"] = "order.orderslips",
        ["User"] = SystemAdminPermissions.Users.Prefix,
        ["SignInDevices"] = SignInDevicePermissions.Prefix,
        ["Role"] = SystemAdminPermissions.Roles.Prefix,
        ["UserCompany"] = SystemAdminPermissions.Memberships.Prefix,
        ["ContextAccess"] = SystemAdminPermissions.Access.Prefix,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// Zusatzrechte einzelner Masken, die aus den vier Schaltern der Zugriffsberechtigung folgen
    /// (keine eigene Spalte): im Dossier «Abschlussdatum setzen» mit «Ändern» und «Abschlussdatum
    /// ändern oder entfernen» mit «Löschen» (Reg. C-052, vorläufig).
    /// </summary>
    private static readonly FrozenDictionary<string, (string Suffix, Func<AccessRights, bool> Applies)[]> ExtraPermissions =
        new Dictionary<string, (string Suffix, Func<AccessRights, bool> Applies)[]>(StringComparer.Ordinal)
        {
            ["Project"] = [(".close", rights => rights.MayEdit), (".changeclosing", rights => rights.MayDelete)],
            // Tablet «XOR Mobile» (Welle 8): senden mit «Ändern», Einführung und Werte der Vergleiche mit «Löschen» (wie C-052).
            ["ExportMaster"] = [(".send", rights => rights.MayEdit), (".admin", rights => rights.MayDelete)],
            // Mietkonto (Lager-Welle W2, ME 8.8): buchen, schliessen, öffnen und verkaufen mit «Löschen».
            ["RentAccount"] = [(".manage", rights => rights.MayDelete)],
            // WMS (Masken 3.5): WMS-Angaben und Fächer generieren, Lagerauftrag abschliessen mit «Ändern», Fächer löschen mit «Löschen».
            ["Warehouse"] = [(".wmsbins", rights => rights.MayEdit), (".wmsbinsdelete", rights => rights.MayDelete), (".wmsclosetask", rights => rights.MayEdit)],
        }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly Lazy<MenuCatalog> LazyDefault = new(Load);

    private readonly FrozenDictionary<string, ScreenDefinition> _screens;
    private readonly FrozenDictionary<Guid, ScreenDefinition> _byLegacyContext;

    private MenuCatalog(string source, IReadOnlyList<MenuNode> menu, IReadOnlyList<ScreenDefinition> screens)
    {
        Source = source;
        Menu = menu;
        Screens = screens;
        _screens = screens.ToFrozenDictionary(screen => screen.Key, StringComparer.Ordinal);
        _byLegacyContext = screens.ToFrozenDictionary(screen => screen.LegacyContextId);
    }

    /// <summary>Der mit der Anwendung ausgelieferte Katalog.</summary>
    public static MenuCatalog Default => LazyDefault.Value;

    /// <summary>Herkunft des Katalogs (Context und Version im Altsystem).</summary>
    public string Source { get; }

    public IReadOnlyList<MenuNode> Menu { get; }

    public IReadOnlyList<ScreenDefinition> Screens { get; }

    public ScreenDefinition? Find(string screenKey) => _screens.GetValueOrDefault(screenKey);

    public ScreenDefinition? FindByLegacyContext(Guid contextId) => _byLegacyContext.GetValueOrDefault(contextId);

    /// <summary>
    /// Berechtigungen, die sich aus den Rechten einer Rolle ergeben: je Maske mit
    /// Berechtigungs-Präfix <c>.view</c>, <c>.edit</c> und <c>.delete</c>, dazu die Zusatzrechte
    /// aus <see cref="ExtraPermissions"/>.
    /// </summary>
    public IReadOnlySet<string> PermissionsFor(Role role, bool isAdministrator)
    {
        ArgumentNullException.ThrowIfNull(role);

        var permissions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var access in role.Access)
        {
            if (Find(access.ScreenKey)?.PermissionPrefix is not { } prefix)
            {
                continue;
            }

            var rights = access.Rights;
            if (rights.MayView)
            {
                permissions.Add(prefix + ".view");
            }

            if (rights.MayEdit)
            {
                permissions.Add(prefix + ".edit");
            }

            if (rights.MayDelete)
            {
                permissions.Add(prefix + ".delete");
            }

            foreach (var (suffix, applies) in ExtraPermissions.GetValueOrDefault(access.ScreenKey) ?? [])
            {
                if (applies(rights))
                {
                    permissions.Add(prefix + suffix);
                }
            }
        }

        if (isAdministrator)
        {
            permissions.Add(SystemAdminPermissions.Administrator);
        }

        return permissions;
    }

    private static MenuCatalog Load()
    {
        using var stream = typeof(MenuCatalog).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Die eingebettete Ressource '{ResourceName}' fehlt.");
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;

        var screens = root.GetProperty("screens").EnumerateArray()
            .Select(element =>
            {
                var key = element.GetProperty("key").GetString()!;
                return new ScreenDefinition(
                    key,
                    element.GetProperty("title").GetString()!,
                    element.GetProperty("legacyContextId").GetGuid(),
                    PermissionPrefixes.GetValueOrDefault(key));
            })
            .ToList();

        var known = screens.Select(screen => screen.Key).ToHashSet(StringComparer.Ordinal);
        var unknown = PermissionPrefixes.Keys.Where(key => !known.Contains(key)).ToList();
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException(
                $"Berechtigungs-Präfix für unbekannte Maske(n): {string.Join(", ", unknown)}.");
        }

        var menu = root.GetProperty("menu").EnumerateArray().Select(ReadNode).ToList();
        return new MenuCatalog(root.GetProperty("source").GetString() ?? string.Empty, menu, screens);
    }

    private static MenuNode ReadNode(JsonElement element)
    {
        if (element.TryGetProperty("separator", out var separator) && separator.GetBoolean())
        {
            return new MenuNode(string.Empty, null, true, []);
        }

        var title = element.GetProperty("title").GetString() ?? string.Empty;
        var screenKey = element.TryGetProperty("screen", out var screen) ? screen.GetString() : null;
        var children = element.TryGetProperty("children", out var nodes)
            ? nodes.EnumerateArray().Select(ReadNode).ToList()
            : [];

        return new MenuNode(title, screenKey, false, children);
    }
}
