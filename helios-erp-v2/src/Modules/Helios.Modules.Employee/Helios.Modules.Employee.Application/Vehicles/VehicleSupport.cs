using FluentResults;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.Vehicles;

internal static class VehicleSupport
{
    public const string DataRequiredMessage = "Die Angaben des Fahrzeugs fehlen.";
    public const string DescriptionRequiredMessage = "Die Bezeichnung des Fahrzeugs ist erforderlich.";
    public const string NumberNegativeMessage = "Die Fahrzeugnummer darf nicht negativ sein.";
    public const string LeaveTypeRequiredMessage = "Der Grund des Ausfalls ist erforderlich.";
    public const string LeaveDateRequiredMessage = "Der Tag des Ausfalls ist erforderlich.";
    public const string LeaveRangeMessage = "Das Ende des Zeitraums darf nicht vor dem Beginn liegen.";

    /// <summary>Grösste Anzahl Tage, für die ein Ausfall in einem Zug erfasst wird.</summary>
    public const int LeaveRangeMaxDays = 92;

    /// <summary>Grösster Zeitraum, den eine Abfrage der Ausfälle aller Fahrzeuge umfasst.</summary>
    public const int LeaveQueryMaxDays = 400;

    public const string FunctionNotFoundRule = "employee.vehicle.function_not_found";
    public const string FunctionNotAVehicleTypeRule = "employee.vehicle.function_not_a_vehicle_type";
    public const string TrailerNotFoundRule = "employee.vehicle.trailer_not_found";
    public const string UsedAsTrailerRule = "employee.vehicle.used_as_trailer";
    public const string LeaveRangeTooLongRule = "employee.vehicle_leave.range_too_long";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Die Auswahlliste der Fahrzeuge gehört zu jeder Maske, die ein Fahrzeug zeigt (Einsatzplanung,
    /// Auftrag). Sie verlangt deshalb kein Recht auf die Maske «Fahrzeug», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Das Fahrzeug wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static ConflictError LeaveChangedByAnotherUser() =>
        new("Der Ausfall wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError VehicleNotFound(Guid id) => new("Fahrzeug", id);

    public static NotFoundError LeaveNotFound(Guid id) => new("Ausfall", id);

    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    /// <summary>
    /// Prüft, was über das einzelne Fahrzeug hinausgeht: die Fahrzeugnummer ist eindeutig, der
    /// Fahrzeugtyp ist eine Funktion der Art «Fahrzeugtyp», den Standard-Anhänger gibt es.
    /// </summary>
    /// <remarks>
    /// Das Altsystem prüfte nichts davon. Fahrzeugtyp und Anhänger werden nur geprüft, wenn sie
    /// sich ändern: Ein übernommenes Fahrzeug mit einem Verweis, der den Regeln nicht entspricht,
    /// lässt sich weiterhin speichern.
    /// </remarks>
    /// <param name="existing">Das Fahrzeug, das geändert wird; <c>null</c> beim Anlegen.</param>
    public static async Task<IError?> CheckAsync(
        VehicleData data,
        Vehicle? existing,
        IReadOnlyList<Vehicle> vehicles,
        IResourceFunctionRepository functions,
        CancellationToken cancellationToken)
    {
        // 0 heisst «keine Nummer» und darf mehrfach vorkommen.
        if (data.VehicleNumber > 0
            && vehicles.Any(vehicle => vehicle.VehicleNumber == data.VehicleNumber && (existing is null || vehicle.Id != existing.Id)))
        {
            return ConflictError.AlreadyExists("Fahrzeug", data.VehicleNumber);
        }

        if (data.FunctionId is { } functionId && functionId != Guid.Empty && existing?.FunctionId?.Value != functionId)
        {
            var function = await functions.GetByIdAsync(ResourceFunctionId.From(functionId), cancellationToken);
            if (function is null)
            {
                return Rule(FunctionNotFoundRule, "Den gewählten Fahrzeugtyp gibt es nicht (mehr).");
            }

            if (!function.IsForVehicles)
            {
                return Rule(
                    FunctionNotAVehicleTypeRule,
                    "Als Fahrzeugtyp kann nur eine Funktion der Auswahl «Fahrzeugtyp» gewählt werden.");
            }
        }

        if (data.DefaultTrailerId is { } trailerId && trailerId != Guid.Empty && existing?.DefaultTrailerId?.Value != trailerId
            && vehicles.All(vehicle => vehicle.Id.Value != trailerId))
        {
            return Rule(TrailerNotFoundRule, "Den gewählten Standard-Anhänger gibt es nicht (mehr).");
        }

        return null;
    }

    /// <summary>Andere Fahrzeuge, die dieses als Standard-Anhänger führen.</summary>
    public static int CountUsesAsTrailer(IReadOnlyList<Vehicle> vehicles, VehicleId id) =>
        vehicles.Count(vehicle => vehicle.Id != id && vehicle.DefaultTrailerId == id);
}
