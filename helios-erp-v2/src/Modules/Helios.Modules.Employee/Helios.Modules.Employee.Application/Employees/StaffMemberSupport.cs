using FluentResults;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.Employees;

internal static class StaffMemberSupport
{
    public const string DataRequiredMessage = "Die Angaben des Mitarbeiters fehlen.";
    public const string LastNameRequiredMessage = "Der Name des Mitarbeiters ist erforderlich.";
    public const string NumberNegativeMessage = "Die Personalnummer darf nicht negativ sein.";
    public const string EmailInvalidMessage = "Die E-Mail-Adresse ist ungültig.";
    public const string LeavingBeforeJoiningMessage = "Das Austrittsdatum darf nicht vor dem Eintrittsdatum liegen.";
    public const string LeaveDateRequiredMessage = "Der Tag der Absenz ist erforderlich.";
    public const string LeaveRangeMessage = "Das Ende des Zeitraums darf nicht vor dem Beginn liegen.";

    /// <summary>Grösste Anzahl Tage, für die eine Absenz in einem Zug erfasst wird.</summary>
    public const int LeaveRangeMaxDays = 92;

    /// <summary>Grösster Zeitraum, den eine Abfrage der Absenzen aller Mitarbeiter umfasst.</summary>
    public const int LeaveQueryMaxDays = 400;

    public const string FunctionNotFoundRule = "employee.staff_member.function_not_found";
    public const string FunctionNotForEmployeesRule = "employee.staff_member.function_not_for_employees";
    public const string UsedAsDriverRule = "employee.staff_member.used_as_driver";
    public const string LeaveRangeTooLongRule = "employee.staff_leave.range_too_long";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Die Auswahlliste der Mitarbeiter gehört zu jeder Maske, die einen Mitarbeiter zeigt (Fahrzeug,
    /// Einsatzplanung, Auftrag). Sie verlangt deshalb kein Recht auf die Maske «Mitarbeiter», nur
    /// eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    /// <summary>
    /// Der angemeldete Benutzer trägt das Kennzeichen «Administrator». Es ersetzt die Rechte der
    /// Maske nicht, schaltet aber die heiklen Angaben, «Aktiv» und die Personalnummer frei.
    /// </summary>
    public static bool IsAdministrator(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated && currentUser.HasPermission(StaffMemberPermissions.Administrator);

    /// <summary>
    /// Die Angaben eines neuen Mitarbeiters, wie der Benutzer sie anlegen darf: Ohne das Kennzeichen
    /// «Administrator» gilt für «Aktiv» der Vorgabewert und heikle Angaben entfallen. Die
    /// Personalnummer vergibt die Anwendung nur, wenn die Personalien hier gepflegt werden; sonst
    /// kommt sie aus Abacus und bleibt, wie sie angegeben ist (0 = noch keine).
    /// </summary>
    public static StaffMemberData ForCreation(StaffMemberData data, bool isAdministrator, IReadOnlyList<StaffMember> members)
    {
        if (!isAdministrator)
        {
            data = data with { IsActive = StaffMember.IsActiveDefault, Sensitive = null };
        }

        return data.PersonnelNumber == 0 && !StaffPersonRules.IsManagedInAbacus(data.EmployeeType)
            ? data with { PersonnelNumber = NextPersonnelNumber(members) }
            : data;
    }

    public static ConflictError ChangedByAnotherUser() =>
        new("Der Mitarbeiter wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static ConflictError LeaveChangedByAnotherUser() =>
        new("Die Absenz wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError StaffMemberNotFound(Guid id) => new("Mitarbeiter", id);

    public static NotFoundError LeaveNotFound(Guid id) => new("Absenz", id);

    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    /// <summary>Eine E-Mail-Adresse ist leer oder hat die Form «name@domäne» ohne Leerraum.</summary>
    public static bool IsEmailPlausible(string? email)
    {
        var text = (email ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return true;
        }

        var at = text.IndexOf('@', StringComparison.Ordinal);
        return at > 0
            && at < text.Length - 1
            && at == text.LastIndexOf('@')
            && !text.Any(char.IsWhiteSpace);
    }

    /// <summary>Das Austrittsdatum liegt nicht vor dem Eintrittsdatum (wenn beide erfasst sind).</summary>
    public static bool AreDatesInOrder(StaffMemberData data) =>
        data.DateOfJoining is not { } joining || data.DateOfLeaving is not { } leaving || leaving >= joining;

    /// <summary>
    /// Die nächste freie Personalnummer für einen Mitarbeiter, dessen Personalien hier gepflegt
    /// werden (Altsystem: Trigger <c>utr_EMPL_InsUpdEmployeeAddress</c>, grösste Nummer plus 1).
    /// </summary>
    public static int NextPersonnelNumber(IReadOnlyList<StaffMember> members) =>
        members.Count == 0 ? 1 : members.Max(member => member.PersonnelNumber) + 1;

    /// <summary>
    /// Prüft, was über den einzelnen Mitarbeiter hinausgeht: die Personalnummer ist eindeutig, jede
    /// Qualifikation verweist auf eine Funktion für Mitarbeiter.
    /// </summary>
    /// <remarks>
    /// Das Altsystem prüfte nichts davon. Eine Funktion wird nur geprüft, wenn sie neu dazukommt:
    /// Ein übernommener Mitarbeiter mit einem Verweis, der den Regeln nicht entspricht, lässt sich
    /// weiterhin speichern.
    /// </remarks>
    /// <param name="existing">Der Mitarbeiter, der geändert wird; <c>null</c> beim Anlegen.</param>
    public static async Task<IError?> CheckAsync(
        StaffMemberData data,
        StaffMember? existing,
        IReadOnlyList<StaffMember> members,
        IResourceFunctionRepository functions,
        CancellationToken cancellationToken)
    {
        // 0 heisst «keine Nummer» und darf mehrfach vorkommen. Geprüft wird nur eine neue oder
        // geänderte Nummer: Ein übernommener Mitarbeiter, der seine Nummer mit einem anderen teilt,
        // lässt sich weiterhin speichern (die Nummer ändert nur ein Administrator).
        if (data.PersonnelNumber > 0
            && (existing is null || existing.PersonnelNumber != data.PersonnelNumber)
            && members.Any(member => member.PersonnelNumber == data.PersonnelNumber && (existing is null || member.Id != existing.Id)))
        {
            return ConflictError.AlreadyExists("Mitarbeiter", data.PersonnelNumber);
        }

        IReadOnlyList<StaffQualificationData> qualifications = data.Qualifications ?? Array.Empty<StaffQualificationData>();
        var known = existing?.Qualifications.Select(qualification => qualification.FunctionId.Value).ToHashSet() ?? [];

        foreach (var functionId in qualifications
                     .Where(qualification => qualification is not null && qualification.FunctionId != Guid.Empty)
                     .Select(qualification => qualification.FunctionId)
                     .Distinct()
                     .Where(id => !known.Contains(id)))
        {
            var function = await functions.GetByIdAsync(ResourceFunctionId.From(functionId), cancellationToken);
            if (function is null)
            {
                return Rule(FunctionNotFoundRule, "Eine gewählte Funktion, Fähigkeit oder Beurteilung gibt es nicht (mehr).");
            }

            if (function.IsForVehicles)
            {
                return Rule(
                    FunctionNotForEmployeesRule,
                    "Einem Mitarbeiter können nur Funktionen, Fähigkeiten und Beurteilungen zugeordnet werden, kein Fahrzeugtyp.");
            }
        }

        return null;
    }

    /// <summary>Fahrzeuge, die den Mitarbeiter als Fahrer oder stellvertretenden Fahrer führen.</summary>
    public static int CountUsesAsDriver(IReadOnlyList<Vehicle> vehicles, StaffMemberId id) =>
        vehicles.Count(vehicle => vehicle.DriverEmployeeId == id.Value || vehicle.DeputyDriverEmployeeId == id.Value);
}
