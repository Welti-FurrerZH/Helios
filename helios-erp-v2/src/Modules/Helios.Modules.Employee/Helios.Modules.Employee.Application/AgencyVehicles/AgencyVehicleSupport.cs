using FluentResults;
using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.AgencyVehicles;

internal static class AgencyVehicleSupport
{
    public const string DataRequiredMessage = "Die Angaben des Agenturfahrzeugs fehlen.";
    public const string NameRequiredMessage = "Der Name des Agenturfahrzeugs ist erforderlich.";
    public const string DepartmentRequiredMessage = "Der Bereich ist erforderlich.";
    public const string AgencyInvalidMessage = "Die Agentur ist ungültig.";
    public const string FunctionInvalidMessage = "Die Funktion ist ungültig.";
    public const string LicenseTypeInvalidMessage = "Der Führerschein ist ungültig.";
    public const string PeriodDateRequiredMessage = "Beginn und Ende des Zeitraums sind erforderlich.";
    public const string PeriodOrderMessage = "Das Ende des Zeitraums darf nicht vor dem Beginn liegen.";

    public const string FunctionNotFoundRule = "employee.agency_vehicle.function_not_found";
    public const string FunctionNotAVehicleTypeRule = "employee.agency_vehicle.function_not_a_vehicle_type";
    public const string AgencyNotFoundRule = "employee.agency_vehicle.agency_not_found";
    public const string AgencyOtherDepartmentRule = "employee.agency_vehicle.agency_other_department";
    public const string PeriodOverlapRule = "employee.agency_vehicle_period.overlap";

    /// <summary>Grösster Zeitraum, den eine Abfrage der Zeiträume aller Agenturfahrzeuge umfasst.</summary>
    public const int PeriodQueryMaxDays = 400;

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Die Auswahlliste der Agenturfahrzeuge und ihre Zeiträume gehören zu jeder Maske, die ein
    /// Agenturfahrzeug zeigt (Einsatzplanung, Auftrag, Agentur Bestellung). Sie verlangen deshalb
    /// kein Recht auf die Maske «Agenturfahrzeug», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Das Agenturfahrzeug wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static ConflictError PeriodChangedByAnotherUser() =>
        new("Der Zeitraum wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError VehicleNotFound(Guid id) => new("Agenturfahrzeug", id);

    public static NotFoundError PeriodNotFound(Guid id) => new("Zeitraum", id);

    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    /// <summary>
    /// Prüft, was über das einzelne Agenturfahrzeug hinausgeht: Die Funktion ist ein Fahrzeugtyp,
    /// die Agentur gibt es und sie gehört zum selben Bereich.
    /// </summary>
    /// <remarks>
    /// Das Altsystem prüfte nichts davon; es bot in der Maske aber nur Fahrzeugtypen und nur die
    /// Agenturen des eigenen Bereichs an, und «Agentur Bestellung» findet ein Fahrzeug nur, wenn
    /// sein Bereich der planende Bereich ist (<c>usp_ORDE_GetTempResourceForTempGroup</c>).
    /// Geprüft wird nur, was sich ändert: Ein übernommenes Fahrzeug mit einem Verweis, der den
    /// Regeln nicht entspricht, lässt sich weiterhin speichern.
    /// </remarks>
    /// <param name="existing">Das Fahrzeug, das geändert wird; <c>null</c> beim Anlegen.</param>
    public static async Task<IError?> CheckAsync(
        AgencyVehicleInput input,
        AgencyVehicle? existing,
        IResourceFunctionRepository functions,
        IAgencyRepository agencies,
        CancellationToken cancellationToken)
    {
        if (input.FunctionId is { } functionId && functionId != Guid.Empty && existing?.FunctionId?.Value != functionId)
        {
            var function = await functions.GetByIdAsync(ResourceFunctionId.From(functionId), cancellationToken);
            if (function is null)
            {
                return Rule(FunctionNotFoundRule, "Die gewählte Funktion gibt es nicht (mehr).");
            }

            if (!function.IsForVehicles)
            {
                return Rule(
                    FunctionNotAVehicleTypeRule,
                    "Als Funktion eines Agenturfahrzeugs kann nur eine Funktion der Auswahl «Fahrzeugtyp» gewählt werden.");
            }
        }

        if (input.AgencyId is { } agencyId && agencyId != Guid.Empty
            && (existing is null || existing.AgencyId?.Value != agencyId || existing.DepartmentId != input.DepartmentId))
        {
            var agency = await agencies.GetByIdAsync(AgencyId.From(agencyId), cancellationToken);
            if (agency is null)
            {
                return Rule(AgencyNotFoundRule, "Die gewählte Agentur gibt es nicht (mehr).");
            }

            if (agency.DepartmentId is { } agencyDepartment && agencyDepartment != input.DepartmentId)
            {
                return Rule(
                    AgencyOtherDepartmentRule,
                    "Die gewählte Agentur gehört zu einem anderen Bereich als das Agenturfahrzeug.");
            }
        }

        return null;
    }

    /// <summary>
    /// Verhindert zwei Zeiträume desselben Fahrzeugs mit gemeinsamen Tagen. Das Altsystem liess
    /// sie zu; für die Einsatzplanung sagen sie nichts anderes als ein einziger Zeitraum.
    /// </summary>
    /// <remarks>
    /// Dieselbe Regel wie beim Agenturmitarbeiter: Überschneidungen aus der Übernahme bleiben
    /// bestehen; ein Zeitraum, mit dem sich der geänderte schon vorher überschnitt, sperrt nicht.
    /// </remarks>
    /// <param name="changed">Der Zeitraum, der geändert wird; <c>null</c> beim Anlegen.</param>
    public static BusinessRuleError? FindOverlap(
        IReadOnlyList<AgencyVehiclePeriod> periods,
        DateOnly dateFrom,
        DateOnly dateTo,
        AgencyVehiclePeriod? changed) =>
        AgencyResourcePeriodSupport.FindOverlap(
            PeriodOverlapRule,
            periods.Where(period => changed is null || period.Id != changed.Id).Select(period => period.Range),
            dateFrom,
            dateTo,
            changed?.Range);
}
