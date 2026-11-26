using System.Globalization;
using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.AgencyResources;

/// <summary>
/// Was die Zeiträume der Masken «Agenturmitarbeiter» und «Agenturfahrzeug» gemeinsam haben
/// (Entscheid C-036): dieselben Meldungen und dieselbe Sperre von Überschneidungen.
/// </summary>
internal static class AgencyResourcePeriodSupport
{
    public const string DateRequiredMessage = "Beginn und Ende des Zeitraums sind erforderlich.";
    public const string OrderMessage = "Das Ende des Zeitraums darf nicht vor dem Beginn liegen.";

    /// <summary>Grösster Zeitraum, den eine Abfrage der Zeiträume aller Ressourcen umfasst.</summary>
    public const int QueryMaxDays = 400;

    public static ConflictError ChangedByAnotherUser() =>
        new("Der Zeitraum wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError NotFound(Guid id) => new("Zeitraum", id);

    /// <summary>
    /// Verhindert zwei Zeiträume derselben Ressource mit gemeinsamen Tagen. Das Altsystem liess
    /// sie zu; für die Einsatzplanung sagen sie nichts anderes als ein einziger Zeitraum.
    /// Überschneidungen, die aus der Übernahme stammen, bleiben bestehen und sperren die Änderung
    /// der beteiligten Zeiträume nicht (<see cref="AgencyResourcePeriodRange.FindBlocking"/>).
    /// </summary>
    /// <param name="rule">Regelname der Maske, z. B. <c>employee.agency_vehicle_period.overlap</c>.</param>
    /// <param name="others">Die anderen Zeiträume derselben Ressource, ohne den geänderten.</param>
    /// <param name="previous">Der bisherige Stand des geänderten Zeitraums; <c>null</c> beim Anlegen.</param>
    public static BusinessRuleError? FindOverlap(
        string rule,
        IEnumerable<AgencyResourcePeriodRange> others,
        DateOnly dateFrom,
        DateOnly dateTo,
        AgencyResourcePeriodRange? previous)
    {
        var blocking = AgencyResourcePeriodRange.FindBlocking(
            others, new AgencyResourcePeriodRange(dateFrom, dateTo), previous);

        return blocking is { } other
            ? BusinessRuleError.FromException(new BusinessRuleViolationException(
                rule,
                $"Der Zeitraum überschneidet sich mit dem bestehenden Zeitraum {Format(other.DateFrom)} – {Format(other.DateTo)}."))
            : null;
    }

    private static string Format(DateOnly date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
