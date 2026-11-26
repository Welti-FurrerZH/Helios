using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.AgencyEmployees;

/// <summary>
/// Zeitraum, in dem ein Agenturmitarbeiter zur Verfügung steht (Altsystem: eine Zeile in
/// <c>tblTempResourceDetail</c>, Liste «Detail» der Maske «Agenturmitarbeiter» mit «Datum (Von)»
/// und «Datum (Bis)»).
/// </summary>
/// <remarks>
/// Die Einsatzplanung bietet einen Agenturmitarbeiter nur an Tagen an, die in einem seiner
/// Zeiträume liegen (<c>usp_ORDE_Scheduling</c>: weder «Bis» vor dem Tag noch «Von» nach dem Tag).
/// Verglichen werden ganze Tage; beide Tage gehören zum Zeitraum. Der Zeitraum ist eine eigene
/// Zeile mit eigener Versionsmarke und wird einzeln gespeichert, wie beim Agenturfahrzeug.
/// </remarks>
public sealed class AgencyEmployeePeriod : AuditableEntity<AgencyEmployeePeriodId>
{
    /// <summary>Vorsatz der Regelnamen dieses Zeitraums.</summary>
    public const string RulePrefix = "employee.agency_employee_period";

    private AgencyEmployeePeriod(AgencyEmployeePeriodId id)
        : base(id)
    {
    }

    private AgencyEmployeePeriod()
    {
    }

    /// <summary>Der Agenturmitarbeiter, der zur Verfügung steht.</summary>
    public AgencyEmployeeId AgencyEmployeeId { get; private set; }

    /// <summary>Erster Tag (Feld «Datum (Von)»).</summary>
    public DateOnly DateFrom { get; private set; }

    /// <summary>Letzter Tag (Feld «Datum (Bis)»), eingeschlossen; nie vor <see cref="DateFrom"/>.</summary>
    public DateOnly DateTo { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTempResourceDetail.intTempResourceDID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static AgencyEmployeePeriod Create(
        AgencyEmployeePeriodId id,
        AgencyEmployeeId agencyEmployeeId,
        DateOnly dateFrom,
        DateOnly dateTo,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Zeitraums darf nicht leer sein.", nameof(id));
        }

        if (agencyEmployeeId.IsEmpty)
        {
            throw new ArgumentException("Der Zeitraum braucht einen Agenturmitarbeiter.", nameof(agencyEmployeeId));
        }

        var period = new AgencyEmployeePeriod(id) { AgencyEmployeeId = agencyEmployeeId, LegacyId = legacyId };
        period.Change(dateFrom, dateTo);
        return period;
    }

    /// <summary>Ändert Beginn und Ende des Zeitraums.</summary>
    public void Change(DateOnly dateFrom, DateOnly dateTo)
    {
        // Dieselbe Prüfung wie beim Agenturfahrzeug.
        var range = AgencyResourcePeriodRange.Create(dateFrom, dateTo, RulePrefix);

        DateFrom = range.DateFrom;
        DateTo = range.DateTo;
    }

    /// <summary>Beginn und Ende in der Form der gemeinsamen Regeln der Agentur-Ressourcen.</summary>
    public AgencyResourcePeriodRange Range => new(DateFrom, DateTo);

    /// <summary>Der Tag liegt im Zeitraum (beide Grenzen eingeschlossen).</summary>
    public bool Covers(DateOnly day) => DateFrom <= day && day <= DateTo;

    /// <summary>Der Zeitraum hat mindestens einen Tag mit dem angegebenen gemeinsam.</summary>
    public bool Overlaps(DateOnly from, DateOnly to) => DateFrom <= to && from <= DateTo;
}
