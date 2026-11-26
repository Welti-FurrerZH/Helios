using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Employees;

/// <summary>
/// Führerschein-Kategorie oder Bewilligung eines Mitarbeiters (Altsystem: eine Zeile in
/// <c>tblEmployeeLicense</c>). Die Einsatzplanung vergleicht die Führerscheine mit denen, die ein
/// Fahrzeug verlangt (<c>usp_ORDE_Scheduling</c>).
/// </summary>
public sealed class StaffLicense : Entity<StaffLicenseId>
{
    internal StaffLicense(StaffLicenseId id, int kind, int licenseType, int? legacyId)
        : base(id)
    {
        Kind = kind;
        LicenseType = licenseType;
        LegacyId = legacyId;
    }

    private StaffLicense()
    {
    }

    /// <summary>Führerschein oder Bewilligung, siehe <see cref="StaffLicenseKinds"/>.</summary>
    public int Kind { get; private set; }

    /// <summary>
    /// Nummer eines Werts des Typs <see cref="StaffTypeGroups.DriverLicense"/> (Führerschein) bzw.
    /// <see cref="StaffTypeGroups.Allowance"/> (Bewilligung).
    /// </summary>
    public int LicenseType { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblEmployeeLicense.intEmplLicenseID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }
}

/// <summary>
/// Qualifikation eines Mitarbeiters (Altsystem: eine Zeile in <c>tblEmployeeDetail</c>): eine
/// Funktion, Fähigkeit oder Beurteilung mit Punkten von 0 bis 10.
/// </summary>
/// <remarks>
/// Die Einsatzplanung sucht Mitarbeiter mit einer verlangten Funktion
/// (<c>usp_EMPL_GetFunctionAvailable</c>, <c>usp_ORDE_Scheduling</c>). Ob die Zeile eine Funktion,
/// Fähigkeit oder Beurteilung ist, sagt die Art der Funktion; das Altsystem führte die Art in der
/// Zeile ein zweites Mal (<c>intType</c>).
/// </remarks>
public sealed class StaffQualification : Entity<StaffQualificationId>
{
    public const int PointsMax = 10;

    internal StaffQualification(StaffQualificationId id, ResourceFunctionId functionId, int points, int? legacyId)
        : base(id)
    {
        FunctionId = functionId;
        Points = points;
        LegacyId = legacyId;
    }

    private StaffQualification()
    {
    }

    /// <summary>Funktion für Mitarbeiter (Art Funktion, Fähigkeit oder Beurteilung).</summary>
    public ResourceFunctionId FunctionId { get; private set; }

    /// <summary>Punkte von 0 bis <see cref="PointsMax"/> (Altsystem: Validator <c>Integer.Min0.Max10</c>).</summary>
    public int Points { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblEmployeeDetail.intEmployeeDID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    internal void ChangePoints(int points) => Points = points;
}
