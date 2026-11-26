using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Vehicles;

/// <summary>
/// Führerschein-Kategorie, die ein Fahrzeug verlangt (Altsystem: eine Zeile in
/// <c>tblVehicleLicense</c>). Die Einsatzplanung vergleicht sie mit den Führerscheinen der
/// Mitarbeiter (<c>usp_ORDE_Scheduling</c>).
/// </summary>
public sealed class VehicleLicense : Entity<VehicleLicenseId>
{
    internal VehicleLicense(VehicleLicenseId id, int licenseType, int? legacyId)
        : base(id)
    {
        LicenseType = licenseType;
        LegacyId = legacyId;
    }

    private VehicleLicense()
    {
    }

    /// <summary>Nummer eines Werts des Typs <see cref="VehicleTypeGroups.DriverLicense"/>.</summary>
    public int LicenseType { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblVehicleLicense.intVehicleDID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }
}
