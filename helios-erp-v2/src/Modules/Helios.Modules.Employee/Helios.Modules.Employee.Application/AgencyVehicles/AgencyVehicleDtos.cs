using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyVehicles;

namespace Helios.Modules.Employee.Application.AgencyVehicles;

/// <summary>Agenturfahrzeug, wie die Maske «Agenturfahrzeug» es zeigt.</summary>
/// <param name="Number">Nummer des Fahrzeugs; wird beim Anlegen vergeben.</param>
/// <param name="Name">Bezeichnung (Feld «Name»).</param>
/// <param name="AgencyId">Id der Agentur (Maske «Agentur Kontakt»); <c>null</c> ohne.</param>
/// <param name="AgencyName">Freier Agenturname aus dem Altsystem; leer ohne.</param>
/// <param name="FunctionId">Fahrzeugtyp: Id einer Funktion der Art «Fahrzeugtyp»; <c>null</c> ohne.</param>
/// <param name="LicenseType">Verlangter Führerschein: Nummer eines Werts des Typs 1031; <c>null</c> ohne.</param>
/// <param name="IsInternal">Kennzeichen «Agentur intern».</param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung; <c>null</c> nur bei Altdaten ohne Bereich.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record AgencyVehicleDto(
    Guid Id,
    int Number,
    string Name,
    Guid? AgencyId,
    string AgencyName,
    Guid? FunctionId,
    int? LicenseType,
    bool IsActive,
    bool IsInternal,
    Guid? DepartmentId,
    uint Version);

/// <summary>
/// Eintrag der Auswahlliste «Agenturfahrzeug» für andere Masken (Einsatzplanung, Auftrag,
/// Agentur Bestellung).
/// </summary>
/// <param name="DisplayName">Nummer und Name, wie die Ressourcenliste des Altsystems sie zeigt.</param>
/// <param name="AgencyId">Id der Agentur; <c>null</c> ohne.</param>
/// <param name="AgencyName">Name der Agentur; ohne Agentur der freie Agenturname des Altsystems.</param>
/// <param name="FunctionId">Fahrzeugtyp; <c>null</c> ohne.</param>
/// <param name="LicenseType">Verlangter Führerschein (Typ 1031); <c>null</c> ohne.</param>
/// <param name="IsInternal">Kennzeichen «Agentur intern» (Ressourcenliste: «Agentur-intern» statt «Agentur»).</param>
/// <param name="IsActive">Nicht aktive Fahrzeuge erscheinen nur, wenn sie verlangt sind.</param>
/// <param name="LegacyId">
/// Schlüssel im Altsystem, für die Datenübernahme der verweisenden Masken (Aufträge:
/// <c>intResourceID - 100000</c> bei <c>intResourceType = 2</c>).
/// </param>
public sealed record AgencyVehicleOptionDto(
    Guid Id,
    int Number,
    string Name,
    string DisplayName,
    Guid? AgencyId,
    string AgencyName,
    Guid? FunctionId,
    int? LicenseType,
    bool IsInternal,
    bool IsActive,
    Guid? DepartmentId,
    int? LegacyId);

/// <summary>Zeitraum, in dem ein Agenturfahrzeug zur Verfügung steht; beide Tage eingeschlossen.</summary>
/// <param name="AgencyVehicleId">Das Agenturfahrzeug.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record AgencyVehiclePeriodDto(
    Guid Id,
    Guid AgencyVehicleId,
    DateOnly DateFrom,
    DateOnly DateTo,
    uint Version);

internal static class AgencyVehicleMapping
{
    public static AgencyVehicleDto ToDto(this AgencyVehicle vehicle) =>
        new(
            vehicle.Id.Value,
            vehicle.Number,
            vehicle.Name,
            vehicle.AgencyId?.Value,
            vehicle.AgencyName,
            vehicle.FunctionId?.Value,
            vehicle.LicenseType,
            vehicle.IsActive,
            vehicle.IsInternal,
            vehicle.DepartmentId,
            vehicle.Version);

    /// <param name="agencyNames">Namen der nicht gelöschten Agenturen nach Id.</param>
    public static AgencyVehicleOptionDto ToOption(this AgencyVehicle vehicle, IReadOnlyDictionary<AgencyId, string> agencyNames) =>
        new(
            vehicle.Id.Value,
            vehicle.Number,
            vehicle.Name,
            vehicle.DisplayName,
            vehicle.AgencyId?.Value,
            vehicle.AgencyId is { } agencyId && agencyNames.TryGetValue(agencyId, out var agencyName) ? agencyName : vehicle.AgencyName,
            vehicle.FunctionId?.Value,
            vehicle.LicenseType,
            vehicle.IsInternal,
            vehicle.IsActive,
            vehicle.DepartmentId,
            vehicle.LegacyId);

    public static AgencyVehiclePeriodDto ToDto(this AgencyVehiclePeriod period) =>
        new(period.Id.Value, period.AgencyVehicleId.Value, period.DateFrom, period.DateTo, period.Version);

    /// <summary>Reihenfolge der Liste: nach Name, ohne Rücksicht auf Gross- und Kleinschreibung, dann nach Nummer.</summary>
    public static IEnumerable<AgencyVehicle> InDisplayOrder(this IEnumerable<AgencyVehicle> vehicles) =>
        vehicles
            .OrderBy(vehicle => vehicle.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(vehicle => vehicle.Number)
            .ThenBy(vehicle => vehicle.Id.Value);

    /// <summary>Reihenfolge der Zeiträume wie im Altsystem: der jüngste Beginn zuerst.</summary>
    public static IEnumerable<AgencyVehiclePeriod> InDisplayOrder(this IEnumerable<AgencyVehiclePeriod> periods) =>
        periods
            .OrderByDescending(period => period.DateFrom)
            .ThenByDescending(period => period.DateTo)
            .ThenBy(period => period.Id.Value);
}
