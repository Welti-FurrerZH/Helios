using FluentResults;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Scheduling;

/// <summary>
/// Regelnamen, Meldungen und Grenzen von «Disponieren», Serie und Disposition (Entwurf Auftrag 5.6,
/// 5.7, 6.3; Paket 6).
/// </summary>
public static class OrderSchedulingRules
{
    /// <summary>«In Disposition anzeigen» ist nicht gesetzt (<c>M:431-435</c>).</summary>
    public const string NotShownInScheduling = "order.scheduling.not_shown_in_scheduling";

    /// <summary>Die Etappe hat keine Depot-Zeit (<c>M:436-440</c>).</summary>
    public const string TimeMissing = "order.scheduling.time_missing";

    /// <summary>Kein Mitarbeiter und kein Fahrzeug zugeteilt (<c>M:441-445</c>).</summary>
    public const string ResourcesMissing = "order.scheduling.resources_missing";

    /// <summary>Die Etappe ist schon disponiert oder weiter (Status ab 25).</summary>
    public const string AlreadyScheduled = "order.scheduling.already_scheduled";

    /// <summary>Eine rückgemeldete oder verrechnete Etappe setzt die Disposition nicht zurück (Status ab 30).</summary>
    public const string ResetNotAllowed = "order.scheduling.reset_not_allowed";

    /// <summary>Das Datum einer Etappe über «disponiert» hinaus lässt sich in der Disposition nicht verschieben.</summary>
    public const string DateLocked = "order.scheduling.date_locked";

    /// <summary>R-43: Die Serie ergibt keinen Termin.</summary>
    public const string SeriesWithoutDates = "order.series.no_dates";

    /// <summary>Die Serie ergäbe mehr als <see cref="MaxSeriesTasks"/> Bestellungen.</summary>
    public const string SeriesTooLarge = "order.series.too_many";

    /// <summary>
    /// Grösste Dauer einer Serie in Tagen (zwei Jahre). <c>SeriesDates.Build</c> hat keine Obergrenze;
    /// der Befehl begrenzt Dauer und Zahl der Termine, bevor er rechnet und kopiert.
    /// </summary>
    public const int MaxSeriesDays = 731;

    /// <summary>Höchstens so viele Bestellungen entstehen aus einer Serie (täglich ein Jahr).</summary>
    public const int MaxSeriesTasks = 366;

    /// <summary>Wöchentlich: höchstens alle 52 Wochen.</summary>
    public const int MaxWeeklyInterval = 52;

    /// <summary>Grösster Zeitraum der Abfrage für die Disposition in Tagen.</summary>
    public const int MaxSchedulableRangeDays = 92;

    public const string SeriesRangeMessage = "Das Ende der Serie muss nach ihrem Beginn liegen.";
    public const string SeriesDurationMessage = "Eine Serie dauert höchstens zwei Jahre.";
    public const string SeriesWeekdaysMessage = "Bitte mindestens einen Wochentag wählen.";
    public const string SeriesWeeklyIntervalMessage = "Wöchentlich: alle 1 bis 52 Wochen.";
    public const string SeriesMonthlyIntervalMessage = "Monatlich: der 1. bis 5. Wochentag im Monat (5 = der letzte).";
    public const string SchedulableRangeMessage = "Der Zeitraum umfasst höchstens 92 Tage.";
}

/// <summary>
/// Wer in der Auftragsmaske disponieren darf (Entwurf 5.6, Frage 4, Reg. C-049, offen). Im Original
/// sehen den Knopf nur die Rollen 1 und 37 (<c>X:1208-1210</c>).
/// </summary>
/// <remarks>
/// Vorläufig (Auftraggeber über den Koordinator, 25.11.2026): Disponieren darf, wer die Maske
/// «Auftrag» ändern darf, also <see cref="OrderPermissions.Edit"/>. Das vorgesehene eigene Recht
/// <see cref="OrderPermissions.Schedule"/> bleibt unbenutzt, bis C-049 entschieden ist; dann ändert
/// sich nur <see cref="Required"/>.
/// </remarks>
public static class OrderSchedulingPermission
{
    /// <summary>Das Recht, das «Disponieren» und «sofort disponieren» der Serie verlangen.</summary>
    public const string Required = OrderPermissions.Edit;

    public static Result Ensure(ICurrentUser currentUser) => OrderTaskSupport.EnsurePermission(currentUser, Required);
}

/// <summary>
/// Kopfstatus nach einer Änderung der Disposition (Original <c>usp_ORDE_SaveScheduling.sql:534-556</c>),
/// berichtigt. Reine Funktion, getestet in <c>SchedulingHeaderStatusTests</c>.
/// </summary>
/// <remarks>
/// <para>
/// Original: Ist die gespeicherte Etappe gesperrt, setzt es den Kopf auf 25
/// (<c>SET intOrderStatus = 25</c>, ohne <c>max</c>); hat der Auftrag eine Etappe unter Status 24, die
/// nicht gesperrt ist, setzt es ihn auf 15. Beides ohne Rücksicht auf den bisherigen Status: Ein
/// rückgemeldeter (30) oder verrechneter (35, 45) Kopf sank so auf 25 bzw. 15.
/// </para>
/// <para>
/// Nachbau: Sind alle Etappen gesperrt oder ab Status 24, wird der Kopf auf 25 <b>angehoben</b>
/// (<c>max</c>, Entwurf 3.9); sonst wird er auf 15 zurückgesetzt, aber nur aus den Stufen, aus denen
/// die Disposition zurücksetzt (15 bis 29, <see cref="OrderStatusRules.CanResetToCaptured"/>).
/// Rückgemeldete und verrechnete Köpfe bleiben unverändert.
/// </para>
/// </remarks>
public static class SchedulingHeaderStatus
{
    /// <summary>Etappen unter diesem Status, die nicht gesperrt sind, gelten als nicht disponiert (Original: <c>intStatus &lt; 24 AND IsLocked = 0</c>).</summary>
    public const int OpenBelow = 24;

    /// <summary>Der neue Kopfstatus.</summary>
    /// <param name="headerStatus">Bisheriger Status des Kopfs.</param>
    /// <param name="tasks">Status und Sperre aller nicht gelöschten Etappen des Auftrags, im neuen Stand.</param>
    /// <returns>Der Status, den der Kopf danach trägt.</returns>
    public static int After(int headerStatus, IEnumerable<(int Status, bool IsLocked)> tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var states = tasks.ToList();
        if (states.Count == 0)
        {
            return headerStatus;
        }

        var anyOpen = states.Any(task => task.Status < OpenBelow && !task.IsLocked);
        if (!anyOpen)
        {
            return OrderStatusRules.Raise(headerStatus, OrderStatusRules.Dispatched);
        }

        return OrderStatusRules.CanResetToCaptured(headerStatus)
            ? Math.Min(headerStatus, OrderStatusRules.Captured)
            : headerStatus;
    }

    /// <summary>Wendet <see cref="After"/> auf den Kopf an; <c>true</c>, wenn sich sein Status ändert.</summary>
    public static bool Apply(OrderEntry order, IEnumerable<OrderTask> liveTasks)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(liveTasks);
        var target = After(order.Status, liveTasks.Where(task => !task.IsDeleted).Select(task => (task.Status, task.IsLocked)));
        if (target > order.Status)
        {
            order.RaiseStatus(target);
            return true;
        }

        if (target < order.Status)
        {
            order.ResetStatus(OrderStatusRules.Captured);
            return true;
        }

        return false;
    }
}

/// <summary>«Disponieren» einer Etappe (Entwurf 5.6), gemeinsam für den Knopf und «sofort disponieren» der Serie (R-47).</summary>
internal static class TaskDispatch
{
    /// <summary>SMS-Status eines disponierten Mitarbeiters (<c>M:456</c>).</summary>
    public const int PersonSmsStatus = 1;

    /// <summary>SMS-Status eines disponierten Fahrzeugs (<c>M:463</c>).</summary>
    public const int VehicleSmsStatus = 0;

    /// <summary>
    /// Vorbedingungen (<c>M:431-445</c>, R-35): «In Disposition anzeigen», eine Depot-Zeit, mindestens
    /// ein Bedarf und ein Dispositionsbereich, mindestens ein Mitarbeiter oder Fahrzeug. Alle Gründe
    /// werden zusammen gemeldet.
    /// </summary>
    public static Result Check(bool showInScheduling, Guid? schedulingDepartmentId, TimeOnly? depotTimeFrom, int requirementCount, int assignmentCount)
    {
        if (!showInScheduling)
        {
            return Result.Fail(OrderTaskSupport.Rule(
                OrderSchedulingRules.NotShownInScheduling,
                "«In Disposition anzeigen» ist nicht gesetzt. Es kann nicht disponiert werden."));
        }

        var errors = new List<IError>();
        if (depotTimeFrom is null)
        {
            errors.Add(OrderTaskSupport.Rule(OrderSchedulingRules.TimeMissing, "Keine Zeit eingegeben. Es kann nicht disponiert werden."));
        }

        var ready = OrderTaskSupport.EnsureSchedulingReady(true, schedulingDepartmentId, requirementCount);
        errors.AddRange(ready.Errors);

        if (assignmentCount <= 0)
        {
            errors.Add(OrderTaskSupport.Rule(
                OrderSchedulingRules.ResourcesMissing,
                "Keine Mitarbeiter und keine Fahrzeuge zugeteilt. Es kann nicht disponiert werden."));
        }

        return errors.Count == 0 ? Result.Ok() : Result.Fail(errors);
    }

    /// <summary>
    /// Wirkung (<c>M:446-465</c>, <c>usp_ORDE_SaveOrderScheduling.sql:157-166</c>): Die erste
    /// Mitarbeiter-Zuteilung wird Leiter (die übrigen behalten ihr Kennzeichen); Mitarbeiter werden
    /// disponiert mit SMS-Status 1, Fahrzeuge mit 0; die Etappe erhält Status mindestens 25, die Sperre
    /// und Übertragungsstatus 1. Der Kopf bleibt (Entwurf 5.6).
    /// </summary>
    public static void Dispatch(OrderTask task, IEnumerable<OrderTaskAssignment> assignments, IOrderTaskAssignmentRepository repository)
    {
        var leaderSet = false;
        foreach (var assignment in assignments.Where(entry => !entry.IsDeleted))
        {
            if (OrderResourceKinds.IsPerson(assignment.ResourceKind))
            {
                assignment.MarkScheduled(!leaderSet || assignment.IsLeader, PersonSmsStatus);
                leaderSet = true;
            }
            else
            {
                assignment.MarkScheduled(assignment.IsLeader, VehicleSmsStatus);
            }

            repository.Update(assignment);
        }

        task.MarkScheduled();
    }
}
