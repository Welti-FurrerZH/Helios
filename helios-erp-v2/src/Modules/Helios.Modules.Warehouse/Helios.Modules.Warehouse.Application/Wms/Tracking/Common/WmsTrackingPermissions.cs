namespace Helios.Modules.Warehouse.Application.Wms.Tracking.Common;

/// <summary>
/// Rechte des Trackings (WR-T70; Entwurf «WMS-Tracking» 8.2); geprüft im Handler über
/// <c>WarehousePermissions.EnsurePermission</c>. Das Recht der Maske ergibt sich aus dem Menüschlüssel <c>WmsTracking</c>
/// mit dem Präfix <see cref="Prefix"/>.
/// </summary>
public static class WmsTrackingPermissions
{
    /// <summary>Präfix der Rechte (Maske «Tracking»).</summary>
    public const string Prefix = "warehouse.wms.tracking";

    /// <summary>Anzeige, Liste, Export.</summary>
    public const string View = Prefix + ".view";

    /// <summary>Erfassung am Gerät.</summary>
    public const string Edit = Prefix + ".edit";

    /// <summary>Zurücknehmen eines Eintrags der aktuellen Stufe (WR-T69).</summary>
    public const string Delete = Prefix + ".delete";
}
