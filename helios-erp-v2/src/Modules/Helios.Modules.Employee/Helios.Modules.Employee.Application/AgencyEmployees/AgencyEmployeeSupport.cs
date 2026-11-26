using FluentResults;
using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.AgencyEmployees;

internal static class AgencyEmployeeSupport
{
    public const string NameRequiredMessage = "Der Name des Agenturmitarbeiters ist erforderlich.";
    public const string DepartmentRequiredMessage = "Der Bereich ist erforderlich.";
    public const string AgencyInvalidMessage = "Die Agentur ist ungültig.";
    public const string CountryInvalidMessage = "Das Land ist ungültig.";
    public const string FunctionInvalidMessage = "Die Fähigkeit ist ungültig.";
    public const string LicenseTypeInvalidMessage = "Der Führerschein ist ungültig.";

    public const string AgencyNotFoundRule = "employee.agency_employee.agency_not_found";
    public const string FunctionNotFoundRule = "employee.agency_employee.function_not_found";
    public const string FunctionForVehiclesRule = "employee.agency_employee.function_for_vehicles";
    public const string PeriodOverlapRule = "employee.agency_employee_period.overlap";

    /// <summary>
    /// Verhindert zwei Zeiträume desselben Mitarbeiters mit gemeinsamen Tagen; dieselbe Regel wie
    /// beim Agenturfahrzeug. Überschneidungen aus der Übernahme bleiben bestehen: Ein Zeitraum,
    /// mit dem sich der geänderte schon vorher überschnitt, sperrt nicht.
    /// </summary>
    /// <param name="changed">Der Zeitraum, der geändert wird; <c>null</c> beim Anlegen.</param>
    public static BusinessRuleError? FindOverlap(
        IReadOnlyList<AgencyEmployeePeriod> periods,
        DateOnly dateFrom,
        DateOnly dateTo,
        AgencyEmployeePeriod? changed) =>
        AgencyResourcePeriodSupport.FindOverlap(
            PeriodOverlapRule,
            periods.Where(period => changed is null || period.Id != changed.Id).Select(period => period.Range),
            dateFrom,
            dateTo,
            changed?.Range);

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Die Auswahlliste der Agenturmitarbeiter gehört zu jeder Maske, die einen zeigt
    /// (Einsatzplanung, Agentur Bestellung, Nachkalkulation). Sie verlangt deshalb kein Recht auf
    /// die Maske «Agenturmitarbeiter», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Der Agenturmitarbeiter wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError EmployeeNotFound(Guid id) => new("Agenturmitarbeiter", id);

    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    /// <summary>
    /// Prüft die Verweise innerhalb des Moduls: Die Agentur gibt es, und die Fähigkeit ist eine
    /// Funktion für Mitarbeiter.
    /// </summary>
    /// <remarks>
    /// Das Altsystem prüfte nichts davon. Geprüft wird nur, was sich gegenüber dem gespeicherten
    /// Stand ändert: Ein migrierter Mitarbeiter mit einem Verweis auf eine inzwischen gelöschte
    /// Agentur oder Funktion lässt sich weiterhin speichern.
    /// </remarks>
    public static async Task<BusinessRuleError?> CheckReferencesAsync(
        Guid? agencyId,
        Guid? functionId,
        AgencyEmployee? existing,
        IAgencyRepository agencies,
        IResourceFunctionRepository functions,
        CancellationToken cancellationToken)
    {
        if (agencyId is { } agency && agency != Guid.Empty && existing?.AgencyId?.Value != agency
            && !await agencies.ExistsAsync(AgencyId.From(agency), cancellationToken))
        {
            return Rule(AgencyNotFoundRule, "Die gewählte Agentur gibt es nicht (mehr).");
        }

        if (functionId is { } function && function != Guid.Empty && existing?.FunctionId?.Value != function)
        {
            var found = await functions.GetByIdAsync(ResourceFunctionId.From(function), cancellationToken);
            if (found is null)
            {
                return Rule(FunctionNotFoundRule, "Die gewählte Fähigkeit gibt es nicht (mehr).");
            }

            if (found.IsForVehicles)
            {
                return Rule(
                    FunctionForVehiclesRule,
                    "Als Fähigkeit kann kein Fahrzeugtyp gewählt werden, nur eine Funktion für Mitarbeiter.");
            }
        }

        return null;
    }
}
