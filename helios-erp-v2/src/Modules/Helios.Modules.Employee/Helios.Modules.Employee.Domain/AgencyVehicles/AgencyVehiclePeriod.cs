using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.AgencyVehicles;

/// <summary>
/// Zeitraum, in dem ein Agenturfahrzeug zur Verfügung steht (Altsystem: eine Zeile in
/// <c>tblTempResourceDetail</c>, Liste «Detail» der Maske «Agenturfahrzeug»).
/// </summary>
/// <remarks>
/// Die Einsatzplanung bietet ein Agenturfahrzeug an einem Tag nur an, wenn ein Zeitraum den Tag
/// deckt (<c>usp_ORDE_Scheduling</c>: weder «bis» vor dem Tag noch «von» nach dem Tag). Beide Tage
/// gehören zum Zeitraum. Funktion und Bereich stehen am Fahrzeug; das Altsystem führte sie in der
/// Detailzeile ein zweites Mal, ohne dass die Maske sie dort setzte.
/// </remarks>
public sealed class AgencyVehiclePeriod : AuditableEntity<AgencyVehiclePeriodId>
{
    /// <summary>Vorsatz der Regelnamen dieses Zeitraums.</summary>
    public const string RulePrefix = "employee.agency_vehicle_period";

    private AgencyVehiclePeriod(AgencyVehiclePeriodId id)
        : base(id)
    {
    }

    private AgencyVehiclePeriod()
    {
    }

    /// <summary>Das Agenturfahrzeug, das zur Verfügung steht.</summary>
    public AgencyVehicleId AgencyVehicleId { get; private set; }

    /// <summary>Erster Tag des Zeitraums.</summary>
    public DateOnly DateFrom { get; private set; }

    /// <summary>Letzter Tag des Zeitraums (eingeschlossen).</summary>
    public DateOnly DateTo { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTempResourceDetail.intTempResourceDID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static AgencyVehiclePeriod Create(
        AgencyVehiclePeriodId id,
        AgencyVehicleId agencyVehicleId,
        DateOnly dateFrom,
        DateOnly dateTo,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Zeitraums darf nicht leer sein.", nameof(id));
        }

        if (agencyVehicleId.IsEmpty)
        {
            throw new ArgumentException("Der Zeitraum braucht ein Agenturfahrzeug.", nameof(agencyVehicleId));
        }

        var period = new AgencyVehiclePeriod(id) { AgencyVehicleId = agencyVehicleId, LegacyId = legacyId };
        period.Change(dateFrom, dateTo);
        return period;
    }

    /// <summary>Ändert Beginn und Ende des Zeitraums.</summary>
    public void Change(DateOnly dateFrom, DateOnly dateTo)
    {
        // Dieselbe Prüfung wie beim Agenturmitarbeiter.
        var range = AgencyResourcePeriodRange.Create(dateFrom, dateTo, RulePrefix);

        DateFrom = range.DateFrom;
        DateTo = range.DateTo;
    }

    /// <summary>Beginn und Ende in der Form der gemeinsamen Regeln der Agentur-Ressourcen.</summary>
    public AgencyResourcePeriodRange Range => new(DateFrom, DateTo);

    /// <summary>Der Zeitraum deckt den Tag.</summary>
    public bool Covers(DateOnly day) => DateFrom <= day && day <= DateTo;

    /// <summary>Der Zeitraum hat mindestens einen Tag mit dem angegebenen gemeinsam.</summary>
    public bool Overlaps(DateOnly from, DateOnly to) => DateFrom <= to && from <= DateTo;
}
