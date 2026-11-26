using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;

namespace Helios.Modules.Employee.Application.AgencyEmployees;

/// <summary>
/// Zeitraum, in dem ein Agenturmitarbeiter zur Verfügung steht (Liste «Detail»); beide Tage
/// eingeschlossen. Gleich aufgebaut wie der Zeitraum eines Agenturfahrzeugs.
/// </summary>
/// <param name="AgencyEmployeeId">Der Agenturmitarbeiter.</param>
/// <param name="DateFrom">Erster Tag.</param>
/// <param name="DateTo">Letzter Tag.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record AgencyEmployeePeriodDto(
    Guid Id,
    Guid AgencyEmployeeId,
    DateOnly DateFrom,
    DateOnly DateTo,
    uint Version);

/// <summary>Agenturmitarbeiter, wie die Maske «Agenturmitarbeiter» ihn im Formular zeigt.</summary>
/// <param name="EmployeeNumber">Feld «Mitarbeiter Nr.»; vom System vergeben, 0 nur bei Altdaten ohne Nummer.</param>
/// <param name="AgencyId">Id der Agentur (Maske «Agentur Kontakt»); <c>null</c> ohne.</param>
/// <param name="AgencyName">Freier Text zur Agentur.</param>
/// <param name="AgencyDisplayName">Name der gewählten Agentur, sonst der freie Text.</param>
/// <param name="CountryId">Id eines Landes des Moduls Adresse; <c>null</c> ohne Land.</param>
/// <param name="Remarks">Bemerkung, reiner Text mit Zeilenumbrüchen <c>\n</c>.</param>
/// <param name="FunctionId">Id einer Funktion der Maske «Funktion» (Feld «Fähigkeit»); <c>null</c> ohne.</param>
/// <param name="LicenseType">Führerschein: Nummer eines Werts des Typs 1031; <c>null</c> ohne.</param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung; <c>null</c> nur bei Altdaten ohne Bereich.</param>
/// <param name="Version">
/// Versionsmarke für die Erkennung gleichzeitiger Änderungen. Die Zeiträume gehören nicht dazu:
/// Sie werden über <c>ListAgencyEmployeePeriods</c> gelesen und tragen eine eigene Marke.
/// </param>
public sealed record AgencyEmployeeDto(
    Guid Id,
    int EmployeeNumber,
    Guid? AgencyId,
    string AgencyName,
    string AgencyDisplayName,
    string Name,
    string Street,
    string PostalCode,
    string City,
    Guid? CountryId,
    string PhonePrivate,
    string PhoneBusiness,
    string Remarks,
    Guid? FunctionId,
    int? LicenseType,
    bool IsActive,
    bool IsInternal,
    Guid? DepartmentId,
    uint Version);

/// <summary>Zeile der Liste der Maske «Agenturmitarbeiter» (Spalten Agentur, Name, Fähigkeit, Aktiv).</summary>
/// <param name="AgencyDisplayName">Name der gewählten Agentur, sonst der freie Text.</param>
public sealed record AgencyEmployeeListItemDto(
    Guid Id,
    int EmployeeNumber,
    Guid? AgencyId,
    string AgencyDisplayName,
    string Name,
    Guid? FunctionId,
    bool IsActive,
    bool IsInternal,
    Guid? DepartmentId);

/// <summary>
/// Eintrag der Auswahlliste «Agenturmitarbeiter» für andere Masken (Einsatzplanung, Agentur
/// Bestellung, Nachkalkulation).
/// </summary>
/// <param name="EmployeeNumber">Mitarbeiter-Nummer, wie Bestellung und Rückmeldung sie zeigen.</param>
/// <param name="AgencyId">Agentur, über die bestellt wird; <c>null</c> ohne.</param>
/// <param name="AgencyName">Name der gewählten Agentur, sonst der freie Text.</param>
/// <param name="FunctionId">Fähigkeit: Id einer Funktion der Maske «Funktion».</param>
/// <param name="LicenseType">Führerschein: Nummer eines Werts des Typs 1031.</param>
/// <param name="IsInternal">«Agentur Intern».</param>
/// <param name="IsActive">Nicht aktive Agenturmitarbeiter erscheinen nur, wenn sie verlangt sind.</param>
/// <param name="DepartmentId">Bereich, in dem der Mitarbeiter eingeplant werden kann.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, für die Datenübernahme der verweisenden Masken.</param>
public sealed record AgencyEmployeeOptionDto(
    Guid Id,
    int EmployeeNumber,
    string Name,
    Guid? AgencyId,
    string AgencyName,
    Guid? FunctionId,
    int? LicenseType,
    bool IsInternal,
    bool IsActive,
    Guid? DepartmentId,
    int? LegacyId);

internal static class AgencyEmployeeMapping
{
    /// <summary>Namen der nicht gelöschten Agenturen nach Id, zum Beschriften der Verweise.</summary>
    public static IReadOnlyDictionary<AgencyId, string> ToNames(this IEnumerable<Agency> agencies) =>
        agencies.ToDictionary(agency => agency.Id, agency => agency.Name);

    /// <summary>Name der gewählten Agentur; ohne Agentur (oder wenn es sie nicht mehr gibt) der freie Text.</summary>
    public static string AgencyDisplayName(this AgencyEmployee employee, IReadOnlyDictionary<AgencyId, string> agencyNames) =>
        employee.AgencyId is { } agencyId && agencyNames.TryGetValue(agencyId, out var name) && name.Length > 0
            ? name
            : employee.AgencyName;

    public static AgencyEmployeePeriodDto ToDto(this AgencyEmployeePeriod period) =>
        new(period.Id.Value, period.AgencyEmployeeId.Value, period.DateFrom, period.DateTo, period.Version);

    /// <summary>Reihenfolge der Zeiträume wie im Altsystem: der jüngste Beginn zuerst (ORDER BY dtmDateFrom DESC).</summary>
    public static IEnumerable<AgencyEmployeePeriod> InDisplayOrder(this IEnumerable<AgencyEmployeePeriod> periods) =>
        periods
            .OrderByDescending(period => period.DateFrom)
            .ThenByDescending(period => period.DateTo)
            .ThenBy(period => period.Id.Value);

    public static AgencyEmployeeDto ToDto(this AgencyEmployee employee, IReadOnlyDictionary<AgencyId, string> agencyNames) =>
        new(
            employee.Id.Value,
            employee.EmployeeNumber,
            employee.AgencyId?.Value,
            employee.AgencyName,
            employee.AgencyDisplayName(agencyNames),
            employee.Name,
            employee.Street,
            employee.PostalCode,
            employee.City,
            employee.CountryId,
            employee.PhonePrivate,
            employee.PhoneBusiness,
            employee.Remarks,
            employee.FunctionId?.Value,
            employee.LicenseType,
            employee.IsActive,
            employee.IsInternal,
            employee.DepartmentId,
            employee.Version);

    public static AgencyEmployeeListItemDto ToListItem(this AgencyEmployee employee, IReadOnlyDictionary<AgencyId, string> agencyNames) =>
        new(
            employee.Id.Value,
            employee.EmployeeNumber,
            employee.AgencyId?.Value,
            employee.AgencyDisplayName(agencyNames),
            employee.Name,
            employee.FunctionId?.Value,
            employee.IsActive,
            employee.IsInternal,
            employee.DepartmentId);

    public static AgencyEmployeeOptionDto ToOption(this AgencyEmployee employee, IReadOnlyDictionary<AgencyId, string> agencyNames) =>
        new(
            employee.Id.Value,
            employee.EmployeeNumber,
            employee.Name,
            employee.AgencyId?.Value,
            employee.AgencyDisplayName(agencyNames),
            employee.FunctionId?.Value,
            employee.LicenseType,
            employee.IsInternal,
            employee.IsActive,
            employee.DepartmentId,
            employee.LegacyId);

    /// <summary>Reihenfolge der Listen: nach Name (wie im Altsystem), ohne Rücksicht auf Gross- und Kleinschreibung.</summary>
    public static IEnumerable<AgencyEmployee> InDisplayOrder(this IEnumerable<AgencyEmployee> employees) =>
        employees
            .OrderBy(employee => employee.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(employee => employee.EmployeeNumber)
            .ThenBy(employee => employee.Id.Value);
}
