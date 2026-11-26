using Helios.Modules.Order.Domain.Feedback;

namespace Helios.Modules.Order.Application.Feedback.Tasks;

/// <summary>
/// Meldungen der Eingabeprüfung des Pakets «Arbeitszeiten» (Entwurf Rückmeldung 8.3, Paket R3), die
/// Validatoren und Tests teilen. Die Regeln an den Ist-Zeilen selbst (<c>order.feedback.*</c> für
/// Pflichtfelder, Grenzen, Doppelte und Sperren) stehen bei <see cref="TaskReportRules"/> in der
/// Domäne, die übrigen Regelnamen der Rückmeldung bei <c>FeedbackErrors</c> im Fundament.
/// </summary>
public static class TaskReportMessages
{
    public const string TooManyRows = "Höchstens 200 Zeilen lassen sich in einem Zug speichern.";

    public const string RowRequired = "Die Liste der Zeilen enthält eine leere Zeile.";

    public const string AmountInvalid = "Bitte eine Zahl von 0 bis 99'999'999.99 mit höchstens zwei Nachkommastellen eingeben.";

    public const string ResourceKindInvalid =
        "Die Art der Ressource muss Mitarbeiter (1), Fahrzeug (2), Agenturmitarbeiter (3) oder Agenturfahrzeug (4) sein.";

    public const string ResourceRequired = "Bitte eine Ressource wählen.";

    public const string DateRequired = "Das Datum der Zeile fehlt.";

    public const string KilometresOnlyForVehicles = "Kilometer lassen sich nur bei Fahrzeugen rückmelden.";

    public const string SearchRange = "«Datum bis» liegt vor «Datum von».";

    public const string SearchUnbounded = "Bitte die Suche eingrenzen: Auftragsnummer, Dossier oder Datum angeben.";
}

/// <summary>Kleine, reine Prüfungen dieses Pakets.</summary>
internal static class TaskReportRows
{
    /// <summary>0 bis 99'999'999.99 mit höchstens zwei Nachkommastellen (RF-31).</summary>
    public static bool IsAmount(decimal value) => value is >= 0m and <= TaskReportRules.MaxAmount && decimal.Round(value, 2) == value;

    /// <summary>RF-33: Die Zeile zählt (Stunden oder Kilometer); andere verwirft der Server stillschweigend.</summary>
    public static bool Counts(TaskReportResourceInput row) => TaskReportRules.CountsAsReported(row.HoursWorked, row.Kilometres);

    /// <summary>
    /// RF-24 (a): Eine Etappe ohne Rückmeldung erscheint beim Laden, wenn ihr Status zwischen dem der
    /// gewählten Etappe und 34 liegt (<c>usp_ORDE_InitPostOrder.sql:381</c>).
    /// </summary>
    public static bool IsInProposalWindow(int taskStatus, int selectedTaskStatus) =>
        taskStatus >= selectedTaskStatus && taskStatus <= FeedbackStatusWindow.MaxReportableTaskStatus;

    /// <summary>Die Suche ist eingegrenzt: Auftragsnummer, Dossier oder ein Datum.</summary>
    public static bool IsBoundedSearch(SearchFeedbackTasks query) =>
        query.OrderNumber is not null
        || (query.DossierId is { } dossierId && dossierId != Guid.Empty)
        || query.DateFrom is not null
        || query.DateTo is not null;
}
