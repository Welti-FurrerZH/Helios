using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;

namespace Helios.Modules.SystemAdmin.Tests;

public sealed class MenuCatalogTests
{
    private static readonly AccessRights ReadOnly = new(IsEnabled: true, IsVisible: true, IsReadOnly: true, CanDelete: true);

    private static MenuCatalog Catalog => MenuCatalog.Default;

    private static Role NewRole() => Role.Create(RoleId.New(), "Test", null);

    private static Role RoleWith(string screenKey, AccessRights rights)
    {
        var role = NewRole();
        role.SetAccess(screenKey, rights);
        return role;
    }

    /// <summary>Alle Knoten des Menübaums, Untermenüs eingeschlossen.</summary>
    private static IEnumerable<MenuNode> Flatten(IEnumerable<MenuNode> nodes) =>
        nodes.SelectMany(node => Flatten(node.Children).Prepend(node));

    [Fact]
    public void Default_laedt_den_eingebetteten_Katalog()
    {
        var catalog = MenuCatalog.Default;

        catalog.Should().NotBeNull();
        catalog.Should().BeSameAs(MenuCatalog.Default, "der Katalog wird nur einmal geladen");
        catalog.Source.Should().NotBeNullOrWhiteSpace();
        catalog.Menu.Should().NotBeEmpty();
        catalog.Screens.Should().NotBeEmpty();
    }

    [Fact]
    public void Katalog_enthaelt_80_Masken()
    {
        Catalog.Screens.Should().HaveCount(80, "67 Masken des Originals, «Lager: Kundenartikel buchen» (VW-6), «Handgeräte» (S2), acht Masken des WMS mit Menüpunkt (W6), «Zugriffsberechtigung Web» (Teil 4) und die Masken der Rechte WmsScanner und WmsTracking");
    }

    [Fact]
    public void Maske_der_Rechte_fuer_die_Handbuchung_der_Kundenartikel_hat_keinen_Menuepunkt()
    {
        var screen = Catalog.Screens.Single(definition => definition.Key == "WmsDeskBooking");

        screen.Title.Should().Be("Lager: Kundenartikel buchen");
        screen.PermissionPrefix.Should().Be("warehouse.wms.deskbookings");
        Flatten(Catalog.Menu).Should().NotContain(node => node.ScreenKey == "WmsDeskBooking", "die Rechte werden nur in der Zugriffsberechtigung vergeben (VW-6)");
    }

    [Fact]
    public void Hauptmenue_besteht_aus_den_Menues_des_Originals_und_dem_Bereich_WMS()
    {
        Catalog.Menu.Select(node => node.Title).Should().Equal("Stammdaten", "Geschäft", "WMS", "Extra", "Hilfe");
        Catalog.Menu.Should().OnlyContain(
            node => !node.IsSeparator && node.ScreenKey == null && node.Children.Count > 0,
            "die oberste Ebene besteht nur aus Untermenüs");
    }

    [Fact]
    public void Bereich_WMS_folgt_dem_Menue_von_XS_Lager()
    {
        var wms = Catalog.Menu.Single(node => node.Title == "WMS");

        Flatten(wms.Children).Where(node => node.ScreenKey is not null).Select(node => node.ScreenKey).Should().Equal(
            "WmsClient", "WmsItem", "WmsItemGroup", "WmsItemCategory", "ItemPriceModel", "OrderAdd", "WmsReports", "ContextAccessWeb", "WmsScannerSetup");
        wms.Children.Single(node => node.Title == "Artikel").Children.Select(node => node.ScreenKey).Should().Equal(
            "WmsItem", "WmsItemGroup", "WmsItemCategory", "ItemPriceModel");
        Catalog.Find("WmsManufacturer").Should().BeNull("keine Maske für Hersteller (F-WM-9)");
    }

    [Theory]
    [InlineData("WmsClient", "warehouse.wms.clients")]
    [InlineData("WmsItem", "warehouse.wms.items")]
    [InlineData("WmsItemGroup", "warehouse.wms.itemgroups")]
    [InlineData("WmsItemCategory", "warehouse.wms.itemcategories")]
    [InlineData("ItemPriceModel", "warehouse.wms.pricemodels")]
    [InlineData("OrderAdd", "warehouse.wms.quickorders")]
    [InlineData("WmsReports", "warehouse.wms.reports")]
    [InlineData("WmsScannerSetup", "warehouse.wms.scannersetup")]
    [InlineData("ContextAccessWeb", "warehouse.wms.portalaccess")]
    public void Masken_des_WMS_haben_ihren_Praefix(string screenKey, string expectedPrefix)
    {
        Catalog.Find(screenKey)!.PermissionPrefix.Should().Be(expectedPrefix);
    }

    [Theory]
    [InlineData("WmsScanner", "warehouse.wms.scanner")]
    [InlineData("WmsTracking", "warehouse.wms.tracking")]
    public void Masken_der_Rechte_fuer_Geraete_und_Tracking_haben_keinen_Menuepunkt(string screenKey, string expectedPrefix)
    {
        Catalog.Find(screenKey)!.PermissionPrefix.Should().Be(expectedPrefix);
        Flatten(Catalog.Menu).Should().NotContain(node => node.ScreenKey == screenKey, "die Rechte werden nur in der Zugriffsberechtigung vergeben");
    }

    [Fact]
    public void Lager_ergibt_die_Zusatzrechte_des_WMS_aus_Aendern_und_Loeschen()
    {
        var full = Catalog.PermissionsFor(RoleWith("Warehouse", AccessRights.Full), isAdministrator: false);
        var noDelete = Catalog.PermissionsFor(
            RoleWith("Warehouse", new AccessRights(IsEnabled: true, IsVisible: true, IsReadOnly: false, CanDelete: false)),
            isAdministrator: false);

        full.Should().Contain(new[] { "warehouse.stock.wmsbins", "warehouse.stock.wmsbinsdelete", "warehouse.stock.wmsclosetask" });
        noDelete.Should().Contain(new[] { "warehouse.stock.wmsbins", "warehouse.stock.wmsclosetask" }).And.NotContain("warehouse.stock.wmsbinsdelete");
        Catalog.PermissionsFor(RoleWith("Warehouse", ReadOnly), isAdministrator: false).Should().BeEquivalentTo(new[] { "warehouse.stock.view" });
    }

    [Fact]
    public void Jeder_Menuepunkt_verweist_auf_eine_bekannte_Maske()
    {
        var referenced = Flatten(Catalog.Menu)
            .Where(node => node.ScreenKey is not null)
            .Select(node => node.ScreenKey!)
            .ToList();

        referenced.Should().NotBeEmpty();
        referenced.Where(key => Catalog.Find(key) is null).Should().BeEmpty("jeder Schlüssel im Menü muss unter den Masken stehen");
    }

    [Fact]
    public void Trennlinien_haben_weder_Maske_noch_Untermenue()
    {
        var separators = Flatten(Catalog.Menu).Where(node => node.IsSeparator).ToList();

        separators.Should().OnlyContain(node => node.ScreenKey == null && node.Children.Count == 0);
    }

    [Fact]
    public void Schluessel_der_Masken_sind_eindeutig()
    {
        var keys = Catalog.Screens.Select(screen => screen.Key).ToList();

        keys.Should().OnlyHaveUniqueItems();
        keys.Should().NotContain(key => string.IsNullOrWhiteSpace(key));
    }

    [Fact]
    public void Context_Ids_des_Altsystems_sind_eindeutig()
    {
        var contextIds = Catalog.Screens.Select(screen => screen.LegacyContextId).ToList();

        contextIds.Should().OnlyHaveUniqueItems();
        contextIds.Should().NotContain(Guid.Empty);
    }

    [Theory]
    [InlineData("Warehouse", "warehouse.stock")]
    [InlineData("RentAccount", "warehouse.rentaccounts")]
    [InlineData("ProjectTransferRentItem", "warehouse.renttransfer")]
    public void Masken_des_Lagers_haben_ihren_Praefix(string screenKey, string expectedPrefix)
    {
        Catalog.Find(screenKey)!.PermissionPrefix.Should().Be(expectedPrefix);
    }

    [Fact]
    public void Mietkonto_verwalten_folgt_dem_Recht_Loeschen()
    {
        var permissions = Catalog.PermissionsFor(RoleWith("RentAccount", AccessRights.Full), isAdministrator: false);

        permissions.Should().Contain("warehouse.rentaccounts.manage");
    }

    [Fact]
    public void Find_Currency_hat_den_Praefix_finance_currencies()
    {
        var screen = Catalog.Find("Currency");

        screen.Should().NotBeNull();
        screen!.Key.Should().Be("Currency");
        screen.PermissionPrefix.Should().Be("finance.currencies");
    }

    [Theory]
    [InlineData("User", "systemadmin.users")]
    [InlineData("Role", "systemadmin.roles")]
    [InlineData("UserCompany", "systemadmin.memberships")]
    [InlineData("ContextAccess", "systemadmin.access")]
    public void Masken_der_Systemverwaltung_haben_ihren_Praefix(string screenKey, string expectedPrefix)
    {
        var screen = Catalog.Find(screenKey);

        screen.Should().NotBeNull();
        screen!.PermissionPrefix.Should().Be(expectedPrefix);
    }

    [Fact]
    public void Maske_ohne_gebaute_Funktion_hat_keinen_Praefix()
    {
        var screen = Catalog.Find("Dashboard");

        screen.Should().NotBeNull();
        screen!.PermissionPrefix.Should().BeNull();
    }

    [Fact]
    public void Find_liefert_null_fuer_unbekannte_Maske()
    {
        Catalog.Find("GibtEsNicht").Should().BeNull();
        Catalog.Find("currency").Should().BeNull("Schlüssel werden buchstabengetreu verglichen");
    }

    [Fact]
    public void FindByLegacyContext_findet_jede_Maske_ueber_ihre_Context_Id()
    {
        foreach (var screen in Catalog.Screens)
        {
            Catalog.FindByLegacyContext(screen.LegacyContextId).Should().BeSameAs(screen);
        }

        Catalog.FindByLegacyContext(Guid.Parse("11111111-2222-3333-4444-555555555555")).Should().BeNull();
    }

    [Fact]
    public void PermissionsFor_volle_Rechte_ergeben_Ansehen_Bearbeiten_und_Loeschen()
    {
        var role = RoleWith("Currency", AccessRights.Full);

        var permissions = Catalog.PermissionsFor(role, isAdministrator: false);

        permissions.Should().BeEquivalentTo(new[]
        {
            "finance.currencies.view",
            "finance.currencies.edit",
            "finance.currencies.delete",
        });
    }

    [Fact]
    public void PermissionsFor_nur_Lesen_ergibt_nur_Ansehen()
    {
        var role = RoleWith("Currency", ReadOnly);

        var permissions = Catalog.PermissionsFor(role, isAdministrator: false);

        permissions.Should().BeEquivalentTo(new[] { "finance.currencies.view" });
    }

    [Fact]
    public void PermissionsFor_ohne_Loeschrecht_ergibt_Ansehen_und_Bearbeiten()
    {
        var role = RoleWith("Currency", new AccessRights(IsEnabled: true, IsVisible: true, IsReadOnly: false, CanDelete: false));

        var permissions = Catalog.PermissionsFor(role, isAdministrator: false);

        permissions.Should().BeEquivalentTo(new[] { "finance.currencies.view", "finance.currencies.edit" });
    }

    [Fact]
    public void PermissionsFor_Dossier_ergibt_die_Rechte_fuer_das_Abschlussdatum()
    {
        var full = Catalog.PermissionsFor(RoleWith("Project", AccessRights.Full), isAdministrator: false);
        var readOnly = Catalog.PermissionsFor(RoleWith("Project", ReadOnly), isAdministrator: false);
        var noDelete = Catalog.PermissionsFor(
            RoleWith("Project", new AccessRights(IsEnabled: true, IsVisible: true, IsReadOnly: false, CanDelete: false)),
            isAdministrator: false);

        full.Should().BeEquivalentTo(new[]
        {
            "project.dossiers.view",
            "project.dossiers.edit",
            "project.dossiers.delete",
            "project.dossiers.close",
            "project.dossiers.changeclosing",
        });
        readOnly.Should().BeEquivalentTo(new[] { "project.dossiers.view" });
        noDelete.Should().BeEquivalentTo(new[] { "project.dossiers.view", "project.dossiers.edit", "project.dossiers.close" });
    }

    [Fact]
    public void PermissionsFor_nicht_berechtigt_ergibt_keine_Berechtigung()
    {
        var role = RoleWith("Currency", new AccessRights(IsEnabled: false, IsVisible: true, IsReadOnly: false, CanDelete: true));

        var permissions = Catalog.PermissionsFor(role, isAdministrator: false);

        permissions.Should().BeEmpty();
    }

    [Fact]
    public void PermissionsFor_Maske_ohne_Praefix_ergibt_keine_Berechtigung()
    {
        var role = RoleWith("Dashboard", AccessRights.Full);

        var permissions = Catalog.PermissionsFor(role, isAdministrator: false);

        permissions.Should().BeEmpty();
    }

    [Fact]
    public void PermissionsFor_unbekannte_Maske_ergibt_keine_Berechtigung()
    {
        var role = RoleWith("GibtEsNicht", AccessRights.Full);

        var permissions = Catalog.PermissionsFor(role, isAdministrator: false);

        permissions.Should().BeEmpty();
    }

    [Fact]
    public void PermissionsFor_Rolle_ohne_Eintraege_ergibt_keine_Berechtigung()
    {
        var permissions = Catalog.PermissionsFor(NewRole(), isAdministrator: false);

        permissions.Should().BeEmpty("ohne Eintrag gibt es keinen Zugriff");
    }

    [Fact]
    public void PermissionsFor_fasst_mehrere_Masken_zusammen()
    {
        var role = NewRole();
        role.SetAccess("Currency", ReadOnly);
        role.SetAccess("User", AccessRights.Full);
        role.SetAccess("Dashboard", AccessRights.Full);

        var permissions = Catalog.PermissionsFor(role, isAdministrator: false);

        permissions.Should().BeEquivalentTo(new[]
        {
            "finance.currencies.view",
            "systemadmin.users.view",
            "systemadmin.users.edit",
            "systemadmin.users.delete",
        });
    }

    [Fact]
    public void PermissionsFor_Administrator_erhaelt_zusaetzlich_system_administrator()
    {
        SystemAdminPermissions.Administrator.Should().Be("system.administrator");
        var role = RoleWith("Currency", ReadOnly);

        var permissions = Catalog.PermissionsFor(role, isAdministrator: true);

        permissions.Should().BeEquivalentTo(new[] { "finance.currencies.view", "system.administrator" });
    }

    [Fact]
    public void PermissionsFor_Administrator_ersetzt_die_Rechte_der_Rolle_nicht()
    {
        var permissions = Catalog.PermissionsFor(NewRole(), isAdministrator: true);

        permissions.Should().BeEquivalentTo(new[] { "system.administrator" }, "das Kennzeichen schaltet keine Maske frei");
    }

    [Fact]
    public void PermissionsFor_ohne_Administrator_enthaelt_system_administrator_nicht()
    {
        var role = RoleWith("Currency", AccessRights.Full);

        var permissions = Catalog.PermissionsFor(role, isAdministrator: false);

        permissions.Should().NotContain("system.administrator");
    }

    [Fact]
    public void PermissionsFor_lehnt_fehlende_Rolle_ab()
    {
        var act = () => Catalog.PermissionsFor(null!, isAdministrator: false);

        act.Should().Throw<ArgumentNullException>();
    }
}
