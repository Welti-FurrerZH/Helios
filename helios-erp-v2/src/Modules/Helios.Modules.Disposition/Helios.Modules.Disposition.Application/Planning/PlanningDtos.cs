using Helios.Modules.Disposition.Application.Board;

namespace Helios.Modules.Disposition.Application.Planning;

// Lesemodell der Maske «Planung» (Entwurf Disposition 2.4, 5.8, 8.5). Keine Tabelle: Alles wird
// je Aufruf aus den Ports gebildet und auf dem Server gerechnet (Original: Rechnung im Client,
// xsPlanningManager.cs:1302-1392).

/// <summary>
/// Antwort von <see cref="GetPlanning"/>: Etappen mit und ohne Zeit, je Funktion die verfügbare
/// Menge und die Restmenge je Tag, die Abzüge («Ausfälle/Temporär») und die Ressourcen-Übersicht.
/// </summary>
/// <param name="Tasks">Etappen mit Zeit (Reiter «Allgemein», Bereich «Auftrag»), nach Kundenpriorität, Auftrag, Etappe.</param>
/// <param name="UntimedTasks">Etappen ohne Zeit mit Status unter 25 («Überlappender Auftrag»).</param>
/// <param name="Functions">Je Funktion (Personen, dann Fahrzeuge) die verfügbare Menge und die Restmenge je Tag.</param>
/// <param name="Deductions">Abzüge je Funktion und Tag: Absenzen und disponierte Einsätze positiv, Agentur-Ressourcen negativ.</param>
/// <param name="DayParts">Ressourcen-Übersicht: Bedarf je Tag und Tagesabschnitt (R-33).</param>
/// <param name="StartUnitMinutes">Startraster der Zeitachse nach Anzahl Tage (R-35): 15, 30, 60 oder 180 Minuten.</param>
public sealed record PlanningDto(
    IReadOnlyList<BoardTaskDto> Tasks,
    IReadOnlyList<BoardTaskDto> UntimedTasks,
    IReadOnlyList<PlanningFunctionRowDto> Functions,
    IReadOnlyList<PlanningDeductionDto> Deductions,
    IReadOnlyList<PlanningDayPartsDto> DayParts,
    int StartUnitMinutes);

/// <summary>Zeile «Ressource»: eine Funktion mit ihrer verfügbaren Menge und der Restmenge je Tag.</summary>
/// <param name="FunctionId">Die Funktion (bei Fahrzeugen der Fahrzeugtyp).</param>
/// <param name="Name">Bezeichnung der Funktion.</param>
/// <param name="IsForVehicles">Fahrzeugtyp (Funktion der Art 4).</param>
/// <param name="Available">Verfügbare Menge: aktive Mitarbeiter bzw. Fahrzeuge des Bereichs mit dieser Funktion.</param>
/// <param name="Days">Restmenge je Tag des Zeitraums, in der Reihenfolge der Tage.</param>
public sealed record PlanningFunctionRowDto(Guid FunctionId, string Name, bool IsForVehicles, decimal Available, IReadOnlyList<PlanningDayDto> Days);

/// <summary>Restmenge einer Funktion an einem Tag, als zusammengefasste Schritte gleicher Restmenge.</summary>
/// <param name="Date">Der Tag.</param>
/// <param name="Runs">Lückenlos von 00:00 bis Tagesende, in zeitlicher Reihenfolge.</param>
public sealed record PlanningDayDto(DateOnly Date, IReadOnlyList<PlanningRunDto> Runs);

/// <summary>Aufeinanderfolgende 15-Minuten-Schritte mit gleicher Restmenge.</summary>
/// <param name="From">Beginn.</param>
/// <param name="To">Ende; das Tagesende ist 23:59:59.9999999 (wie <c>CapacityRun.To</c>).</param>
/// <param name="Rest">Restmenge (R-30).</param>
/// <param name="Band">Farbstufe 1 (≥ 11) bis 7 (unter −10), R-32.</param>
public sealed record PlanningRunDto(TimeOnly From, TimeOnly To, decimal Rest, int Band);

/// <summary>Zeile «Ausfälle/Temporär»: ein Abzug von der verfügbaren Menge einer Funktion.</summary>
/// <param name="FunctionId">Die Funktion.</param>
/// <param name="Date">Der Tag.</param>
/// <param name="TimeFrom">Beginn; leer = ganzer Tag.</param>
/// <param name="TimeTo">Ende; leer = bis Tagesende.</param>
/// <param name="Quantity">Menge: positiv für Absenzen und disponierte Einsätze, negativ für Agentur-Ressourcen.</param>
public sealed record PlanningDeductionDto(Guid FunctionId, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo, decimal Quantity);

/// <summary>Ressourcen-Übersicht eines Tages (R-33); auch die Antwort für die Kachel «Dispoauslastung».</summary>
/// <param name="Date">Der Tag.</param>
/// <param name="Columns">Spalten «persons», «vehicles» und je Funktion mit Bedarf im Zeitraum deren Id.</param>
public sealed record PlanningDayPartsDto(DateOnly Date, IReadOnlyList<PlanningColumnDto> Columns);

/// <summary>Summierter Bedarf einer Spalte in den vier Tagesabschnitten (kein Spitzenwert).</summary>
/// <param name="Key"><c>persons</c>, <c>vehicles</c> oder die Id der Funktion.</param>
/// <param name="Night">Nacht, 00 bis 06 Uhr.</param>
/// <param name="Morning">Morgen, 06 bis 12 Uhr.</param>
/// <param name="Afternoon">Nachmittag, 12 bis 18 Uhr.</param>
/// <param name="Evening">Abend, 18 bis 24 Uhr.</param>
public sealed record PlanningColumnDto(string Key, decimal Night, decimal Morning, decimal Afternoon, decimal Evening);
