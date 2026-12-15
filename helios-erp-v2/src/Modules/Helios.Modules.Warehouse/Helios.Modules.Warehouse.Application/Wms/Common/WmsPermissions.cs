namespace Helios.Modules.Warehouse.Application.Wms.Common;

/// <summary>
/// Rechte des WMS (Entwurf «WMS-Kern» 4.9): Zeichenketten der Masken des Originals. Masken-Katalog und Menü trägt der
/// Koordinator ein; geprüft wird mit <c>WarehousePermissions.EnsurePermission</c>.
/// </summary>
public static class WmsPermissions
{
    /// <summary>«Lagerkunden» anzeigen (<c>wms.clients.view</c>).</summary>
    public const string ClientsView = "warehouse.wms.clients.view";

    /// <summary>«Lagerkunden» ändern.</summary>
    public const string ClientsEdit = "warehouse.wms.clients.edit";

    /// <summary>«Lagerkunden» löschen.</summary>
    public const string ClientsDelete = "warehouse.wms.clients.delete";

    /// <summary>«Kundenartikel» anzeigen (auch Seriennummern lesen).</summary>
    public const string ItemsView = "warehouse.wms.items.view";

    /// <summary>«Kundenartikel» ändern (auch Etikettennummern, Druckkennzeichen).</summary>
    public const string ItemsEdit = "warehouse.wms.items.edit";

    /// <summary>«Kundenartikel» löschen.</summary>
    public const string ItemsDelete = "warehouse.wms.items.delete";

    /// <summary>Gruppen anzeigen.</summary>
    public const string ItemGroupsView = "warehouse.wms.itemgroups.view";

    /// <summary>Gruppen ändern.</summary>
    public const string ItemGroupsEdit = "warehouse.wms.itemgroups.edit";

    /// <summary>Gruppen löschen.</summary>
    public const string ItemGroupsDelete = "warehouse.wms.itemgroups.delete";

    /// <summary>Kategorien anzeigen.</summary>
    public const string ItemCategoriesView = "warehouse.wms.itemcategories.view";

    /// <summary>Kategorien ändern.</summary>
    public const string ItemCategoriesEdit = "warehouse.wms.itemcategories.edit";

    /// <summary>Kategorien löschen.</summary>
    public const string ItemCategoriesDelete = "warehouse.wms.itemcategories.delete";

    /// <summary>Hersteller anzeigen.</summary>
    public const string ManufacturersView = "warehouse.wms.manufacturers.view";

    /// <summary>Hersteller ändern.</summary>
    public const string ManufacturersEdit = "warehouse.wms.manufacturers.edit";

    /// <summary>Hersteller löschen.</summary>
    public const string ManufacturersDelete = "warehouse.wms.manufacturers.delete";

    /// <summary>«Artikel-Preismodell» anzeigen.</summary>
    public const string PriceModelsView = "warehouse.wms.pricemodels.view";

    /// <summary>«Artikel-Preismodell» ändern.</summary>
    public const string PriceModelsEdit = "warehouse.wms.pricemodels.edit";

    /// <summary>«Artikel-Preismodell» löschen.</summary>
    public const string PriceModelsDelete = "warehouse.wms.pricemodels.delete";

    /// <summary>«Auftrag Schnellerfassung» (<c>CreateWmsOrder</c> mit Quelle 1).</summary>
    public const string QuickOrdersEdit = "warehouse.wms.quickorders.edit";

    /// <summary>WMS-Teil am Auftrag anzeigen (Maske «Auftrag»).</summary>
    public const string OrdersView = "order.orders.view";

    /// <summary>WMS-Teil am Auftrag ändern.</summary>
    public const string OrdersEdit = "order.orders.edit";

    /// <summary>WMS-Teil am Auftrag löschen.</summary>
    public const string OrdersDelete = "order.orders.delete";

    /// <summary>«Lagerauftrag abschliessen» (Zusatzrecht der Maske «Lager»).</summary>
    public const string CloseTask = "warehouse.stock.wmsclosetask";

    /// <summary>Kürzel, Masse, Kennzeichen, Fachgenerator (<c>wms.locations.edit</c>).</summary>
    public const string LocationsEdit = "warehouse.stock.wmsbins";

    /// <summary>Fächer löschen.</summary>
    public const string LocationsDeleteBins = "warehouse.stock.wmsbinsdelete";

    /// <summary>Buchungen und Aufträge am Gerät (<c>wms.bookings.edit</c>).</summary>
    public const string ScannerEdit = "warehouse.wms.scanner.edit";

    /// <summary>Entsorgen am Gerät (Teil 3 WR-S06).</summary>
    public const string ScannerDelete = "warehouse.wms.scanner.delete";

    /// <summary>«Handscanner» anzeigen (Standort der Scanner-Benutzer).</summary>
    public const string ScannerSetupView = "warehouse.wms.scannersetup.view";

    /// <summary>«Handscanner» ändern (<c>SetWmsUserOrderGroup</c>).</summary>
    public const string ScannerSetupEdit = "warehouse.wms.scannersetup.edit";

    /// <summary>Sperre fremder Benutzer aufheben (<c>wms.admin</c>, Teil 3 F-S9).</summary>
    public const string ScannerSetupDelete = "warehouse.wms.scannersetup.delete";

    /// <summary>Handbuchung der Kundenartikel: Auswahllisten und Vorprüfung (zusammen mit <see cref="StockView"/>).</summary>
    public const string DeskBookingsView = "warehouse.wms.deskbookings.view";

    /// <summary>Handbuchung der Kundenartikel: Buchen (zusammen mit <see cref="StockEdit"/>).</summary>
    public const string DeskBookingsEdit = "warehouse.wms.deskbookings.edit";

    /// <summary>Maske «Lager» anzeigen.</summary>
    public const string StockView = "warehouse.stock.view";

    /// <summary>Maske «Lager» ändern.</summary>
    public const string StockEdit = "warehouse.stock.edit";

    /// <summary>Angleichung, Nachtlauf und Abgleich von Hand (<c>wms.admin</c>, GP G-W10).</summary>
    public const string Administrator = "system.administrator";

    /// <summary>Portalrechte (Teil 4) anzeigen.</summary>
    public const string PortalAccessView = "warehouse.wms.portalaccess.view";

    /// <summary>Portalrechte ändern.</summary>
    public const string PortalAccessEdit = "warehouse.wms.portalaccess.edit";

    /// <summary>Portalrechte löschen.</summary>
    public const string PortalAccessDelete = "warehouse.wms.portalaccess.delete";

    /// <summary>Tracking (Teil 5) anzeigen.</summary>
    public const string TrackingView = "warehouse.wms.tracking.view";

    /// <summary>Tracking ändern.</summary>
    public const string TrackingEdit = "warehouse.wms.tracking.edit";

    /// <summary>Tracking löschen.</summary>
    public const string TrackingDelete = "warehouse.wms.tracking.delete";

    /// <summary>Listen des WMS (Teil 2); auch Schrittkosten.</summary>
    public const string ReportsView = "warehouse.wms.reports.view";

    /// <summary>Alle Zeichenketten (für Prüfungen des Katalogs).</summary>
    public static readonly IReadOnlyList<string> All =
    [
        ClientsView, ClientsEdit, ClientsDelete,
        ItemsView, ItemsEdit, ItemsDelete,
        ItemGroupsView, ItemGroupsEdit, ItemGroupsDelete,
        ItemCategoriesView, ItemCategoriesEdit, ItemCategoriesDelete,
        ManufacturersView, ManufacturersEdit, ManufacturersDelete,
        PriceModelsView, PriceModelsEdit, PriceModelsDelete,
        QuickOrdersEdit, OrdersView, OrdersEdit, OrdersDelete, CloseTask,
        LocationsEdit, LocationsDeleteBins,
        ScannerEdit, ScannerDelete, ScannerSetupView, ScannerSetupEdit, ScannerSetupDelete,
        DeskBookingsView, DeskBookingsEdit, StockView, StockEdit, Administrator,
        PortalAccessView, PortalAccessEdit, PortalAccessDelete,
        TrackingView, TrackingEdit, TrackingDelete, ReportsView,
    ];
}
