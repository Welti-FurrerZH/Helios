namespace Helios.Modules.Disposition.Domain.Rules;

/// <summary>
/// Farbwerte der Legende (Entwurf Disposition 2.3, <c>Scheduling.resolved.xml:506-556</c>). Die
/// Nummern bleiben die des Originals; die Farbtöne dazu führt die Oberfläche.
/// </summary>
public static class BoardColors
{
    /// <summary>«Tagesauftrag»: offen und vollständig.</summary>
    public const int DayOrder = 1;

    /// <summary>«Unvollständig»: nicht gesperrt, Fehlmengen oder nicht bewertet.</summary>
    public const int Incomplete = 5;

    /// <summary>«temp. disponiert»: «Tmp» gesetzt.</summary>
    public const int Temporary = 24;

    /// <summary>«Disponiert»: gesperrt.</summary>
    public const int Scheduled = 25;

    /// <summary>«Mitarbeiter (fix)».</summary>
    public const int StaffFixed = 101;

    /// <summary>«Fahrzeug».</summary>
    public const int Vehicle = 102;

    /// <summary>«Mitarbeiter (tmp)».</summary>
    public const int StaffTemporary = 103;

    /// <summary>«Partner».</summary>
    public const int Partner = 104;

    /// <summary>«Agenturmitarbeiter».</summary>
    public const int AgencyEmployee = 105;

    /// <summary>«Agenturfahrzeug».</summary>
    public const int AgencyVehicle = 106;

    /// <summary>«Ausfall» ohne Art.</summary>
    public const int Absence = 200;

    /// <summary>Ausfallarten der Mitarbeiter: 1000 + Nummer des Typs 1024.</summary>
    public const int StaffLeaveBase = 1000;

    /// <summary>«Einsatz in Auftrag» eines Mitarbeiters.</summary>
    public const int StaffOutsideJob = 1099;

    /// <summary>Ausfallarten der Fahrzeuge: 2000 + Nummer des Typs 1155.</summary>
    public const int VehicleLeaveBase = 2000;

    /// <summary>«Einsatz in Auftrag» eines Fahrzeugs.</summary>
    public const int VehicleOutsideJob = 2099;

    /// <summary>Art des Mitarbeiters (Typ 1012) «tmp».</summary>
    public const int EmployeeTypeTemporary = 2;

    /// <summary>Art des Mitarbeiters (Typ 1012) «Partner».</summary>
    public const int EmployeeTypePartner = 3;

    /// <summary>
    /// Farbe der Etappe (R-06, <c>xsSchedulingManager.cs:1903-1926</c>): gesperrt → 25; sonst nicht
    /// vollständig → 5; sonst «Tmp» → 24; sonst 1.
    /// </summary>
    public static int ForTask(BoardTaskState state, BoardCompleteness completeness)
    {
        if (state is BoardTaskState.Scheduled or BoardTaskState.Beyond)
        {
            return Scheduled;
        }

        if (completeness != BoardCompleteness.Complete)
        {
            return Incomplete;
        }

        return state == BoardTaskState.Temporary ? Temporary : DayOrder;
    }

    /// <summary>
    /// Gruppe einer Ressource (101 bis 106) für den Hintergrund des Zeilenkopfs
    /// (<c>xsSchedulingManager.cs:3347-3355</c>).
    /// </summary>
    /// <param name="resourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
    /// <param name="employeeType">Art des Mitarbeiters (Typ 1012: 1 fix, 2 tmp, 3 Partner); nur für Mitarbeiter von Belang.</param>
    public static int ForResource(int resourceKind, int? employeeType = null) => resourceKind switch
    {
        2 => Vehicle,
        3 => AgencyEmployee,
        4 => AgencyVehicle,
        _ => employeeType switch
        {
            EmployeeTypeTemporary => StaffTemporary,
            EmployeeTypePartner => Partner,
            _ => StaffFixed,
        },
    };

    /// <summary>
    /// Farbe eines Ausfalls: mit Art 1000 bzw. 2000 + Nummer der Art, ohne Art (oder wer sie nicht
    /// sehen darf, R-31) <see cref="Absence"/>.
    /// </summary>
    /// <param name="resourceKind">1 Mitarbeiter, 2 Fahrzeug.</param>
    /// <param name="leaveType">Nummer der Art oder leer.</param>
    public static int ForAbsence(int resourceKind, int? leaveType)
    {
        if (leaveType is not { } type || type is <= 0 or >= 99)
        {
            return Absence;
        }

        return (resourceKind == 2 ? VehicleLeaveBase : StaffLeaveBase) + type;
    }

    /// <summary>Farbe von «Einsatz in Auftrag» (1099 bzw. 2099).</summary>
    public static int ForOutsideJob(int resourceKind) => resourceKind is 2 or 4 ? VehicleOutsideJob : StaffOutsideJob;
}
