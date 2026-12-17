using Helios.Modules.Warehouse.Domain.Wms.Devices;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Common;

/// <summary>
/// Rechte der Scanner-App (Entwurf «Scanner-App» WR-S06, 4.1; Ergänzung des Koordinators W6): Am Gerät gelten nur
/// <c>warehouse.wms.scanner.*</c> (Gerätesitzung, <c>Helios:Auth:DevicePermissionPrefixes</c>); die Verwaltung am
/// Desktop prüft <c>warehouse.wms.scannersetup.*</c>.
/// </summary>
public static class WmsScannerPermissions
{
    /// <summary>Anmelden am Gerät, Kontext, Lagerinformation, Auftragsliste, eigene Listen ansehen.</summary>
    public const string View = "warehouse.wms.scanner.view";

    /// <summary>Aufträge annehmen und buchen, Hinzufügen, Einlagern, Umlagern.</summary>
    public const string Edit = "warehouse.wms.scanner.edit";

    /// <summary>Entsorgen.</summary>
    public const string Delete = "warehouse.wms.scanner.delete";

    /// <summary>Maske «Handscanner» ansehen (Desktop).</summary>
    public const string SetupView = "warehouse.wms.scannersetup.view";

    /// <summary>Artikelnummer-Regeln und Scanner-Benutzer ändern (Desktop).</summary>
    public const string SetupEdit = "warehouse.wms.scannersetup.edit";

    /// <summary>Offene Scanlisten verwerfen, Sperren lösen (Desktop, F-S9).</summary>
    public const string SetupDelete = "warehouse.wms.scannersetup.delete";

    /// <summary>Präfix der Rechte am Gerät.</summary>
    public const string DevicePrefix = "warehouse.wms.scanner.";

    /// <summary>WR-S06: Entsorgen verlangt <see cref="Delete"/>, alle anderen Funktionen <see cref="Edit"/>.</summary>
    public static string ForFunction(ScanFunction function) =>
        function == ScanFunction.Dispose ? Delete : Edit;
}
