using Helios.Modules.Employee.Domain.Employees;

namespace Helios.Modules.Employee.Application.Employees;

/// <summary>Mitarbeiter, wie die Maske «Mitarbeiter» ihn zeigt.</summary>
/// <param name="Data">
/// Alle Angaben des Mitarbeiters samt Führerscheinen, Bewilligungen und Qualifikationen. Die
/// heiklen Angaben (<see cref="StaffMemberData.Sensitive"/>) sind nur für Administratoren gefüllt,
/// sonst <c>null</c>.
/// </param>
/// <param name="DisplayName">Name und Vorname, wie Auswahllisten den Mitarbeiter nennen.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record StaffMemberDto(
    Guid Id,
    StaffMemberData Data,
    string DisplayName,
    uint Version);

/// <summary>
/// Eintrag der Auswahlliste «Mitarbeiter» für andere Masken (Fahrzeug, Einsatzplanung, Auftrag,
/// Rückmeldung). Enthält nur, was eine Auswahl braucht: keine Anschrift, keine Telefonnummern,
/// kein Geburtsdatum.
/// </summary>
/// <param name="DisplayName">Name und Vorname (Altsystem: <c>strFullName</c>).</param>
/// <param name="PersonnelNumber">Personalnummer; 0 ohne.</param>
/// <param name="DepartmentId">Bereich des Mitarbeiters; <c>null</c> ohne.</param>
/// <param name="EmployeeType">Art des Mitarbeiters (Nummer des Typs 1012); <c>null</c> ohne.</param>
/// <param name="LicenseTypes">Führerschein-Kategorien (Nummern des Typs 1031).</param>
/// <param name="AllowanceTypes">Bewilligungen (Nummern des Typs 1047).</param>
/// <param name="FunctionIds">Funktionen, Fähigkeiten und Beurteilungen des Mitarbeiters (Ids von Funktionen).</param>
/// <param name="IsActive">Nicht aktive Mitarbeiter erscheinen nur, wenn sie verlangt sind.</param>
public sealed record StaffMemberOptionDto(
    Guid Id,
    string DisplayName,
    string LastName,
    string FirstName,
    int PersonnelNumber,
    Guid? DepartmentId,
    int? EmployeeType,
    IReadOnlyList<int> LicenseTypes,
    IReadOnlyList<int> AllowanceTypes,
    IReadOnlyList<Guid> FunctionIds,
    bool IsActive);

/// <summary>Absenz eines Mitarbeiters an einem Tag.</summary>
/// <param name="TimeFrom">Beginn; <c>null</c>, wenn die Absenz den ganzen Tag gilt.</param>
/// <param name="TimeTo">Ende; <c>null</c>, wenn die Absenz den ganzen Tag gilt.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
/// <param name="LeaveReason">
/// Grund der Absenz (Nummer des Typs 1024). Nur für Administratoren gefüllt; für alle anderen und
/// ohne Grund <c>null</c>.
/// </param>
public sealed record StaffLeaveDto(
    Guid Id,
    Guid StaffMemberId,
    DateOnly Date,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    uint Version,
    int? LeaveReason = null);

internal static class StaffMemberMapping
{
    /// <param name="includeSensitive">Der Aufrufer ist Administrator: nur dann enthält das Abbild die heiklen Angaben.</param>
    public static StaffMemberDto ToDto(this StaffMember member, bool includeSensitive)
    {
        var data = member.ToData();
        return new(
            member.Id.Value,
            includeSensitive ? data : data with { Sensitive = null },
            member.DisplayName,
            member.Version);
    }

    public static StaffMemberOptionDto ToOption(this StaffMember member) =>
        new(
            member.Id.Value,
            member.DisplayName,
            member.LastName,
            member.FirstName,
            member.PersonnelNumber,
            member.DepartmentId,
            member.EmployeeType,
            member.LicenseTypes,
            member.AllowanceTypes,
            member.Qualifications.Select(qualification => qualification.FunctionId.Value).Order().ToList(),
            member.IsActive);

    /// <param name="includeReason">Der Aufrufer ist Administrator: nur dann enthält das Abbild den Grund der Absenz.</param>
    public static StaffLeaveDto ToDto(this StaffLeave leave, bool includeReason) =>
        new(
            leave.Id.Value,
            leave.StaffMemberId.Value,
            leave.Date,
            leave.TimeFrom,
            leave.TimeTo,
            leave.Version,
            includeReason ? leave.LeaveReason : null);

    /// <summary>Reihenfolge der Liste: nach Name, dann Vorname.</summary>
    public static IEnumerable<StaffMember> InDisplayOrder(this IEnumerable<StaffMember> members) =>
        members
            .OrderBy(member => member.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(member => member.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(member => member.Id.Value);

    /// <summary>Reihenfolge der Absenzen: nach Tag, dann nach Beginn (ganztägige zuerst).</summary>
    public static IEnumerable<StaffLeave> InDisplayOrder(this IEnumerable<StaffLeave> leaves) =>
        leaves
            .OrderBy(leave => leave.Date)
            .ThenBy(leave => leave.TimeFrom ?? TimeOnly.MinValue)
            .ThenBy(leave => leave.Id.Value);
}
