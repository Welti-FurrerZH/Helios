using System.Globalization;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Returns;

namespace Helios.Modules.Tablet.Application.Outbound;

/// <summary>Grund, warum eine Etappe nicht gesendet wird (Regelname und Meldung ohne Inhalte).</summary>
/// <param name="Rule">Regelname (<see cref="TabletRules"/>).</param>
/// <param name="Message">Meldung für Tafel und Ereignis; ohne Namen, Telefonnummern oder Zeiten.</param>
public sealed record OutboundRejection(string Rule, string Message);

/// <summary>
/// Auswahl der Etappen und ihrer Zeilen (XR-01 bis XR-05), rein und getestet. Die Auswahl des
/// Abendlaufs trifft der Auftrag (<c>ListTabletMarkedTasks</c>); hier wird jede Etappe vor dem
/// Senden noch einmal einzeln geprüft, damit der Grund genannt werden kann.
/// </summary>
public static class OutboundSelection
{
    /// <summary>Kleinster Status einer sendbaren Etappe (XR-01).</summary>
    public const int MinTaskStatus = 25;

    /// <summary>Grösster Status einer sendbaren Etappe (XR-01).</summary>
    public const int MaxTaskStatus = 99;

    /// <summary>Gruppentyp Verkauf.</summary>
    public const int SalesGroupType = 1;

    /// <summary>Gruppentyp Miete.</summary>
    public const int RentGroupType = 3;

    private static readonly StringComparer _nameOrder = StringComparer.Create(CultureInfo.GetCultureInfo("de-CH"), ignoreCase: true);

    /// <summary><c>true</c>, wenn Auftrags- und Etappennummer eine Kennung <c>ORDER_ID</c> ergeben.</summary>
    public static bool CanFormatOrderId(int orderNumber, int taskNumber) =>
        orderNumber >= ExternalOrderId.MinOrderNumber && taskNumber is >= 1 and <= ExternalOrderId.MaxTaskNumber;

    /// <summary>
    /// Prüft XR-01 bis XR-04 für eine Etappe; <c>null</c>, wenn sie gesendet werden darf.
    /// </summary>
    /// <param name="task">Die Etappe.</param>
    /// <param name="acceptInPortal">Auch Status 5 zulassen (nur «Neu senden» im Probelauf, wo der Status nicht geändert wird).</param>
    public static OutboundRejection? Check(TabletTaskSource task, bool acceptInPortal = false)
    {
        ArgumentNullException.ThrowIfNull(task);

        if (task.TransferStatus >= TabletTransferStatuses.Finished)
        {
            return new OutboundRejection(TabletRules.TransferFinished, "Die Etappe ist auf dem Tablet abgeschlossen und wird nicht mehr gesendet.");
        }

        var marked = task.TransferStatus == TabletTransferStatuses.Marked
            || (acceptInPortal && task.TransferStatus == TabletTransferStatuses.InPortal);
        if (!marked)
        {
            return new OutboundRejection(TabletRules.TransferNotMarked, "Die Etappe ist nicht zur Übertragung markiert.");
        }

        if (!task.ShowInScheduling)
        {
            return new OutboundRejection(TabletRules.TransferNotScheduled, "Die Etappe wird in der Disposition nicht angezeigt.");
        }

        if (task.TaskStatus is < MinTaskStatus or > MaxTaskStatus)
        {
            return new OutboundRejection(TabletRules.TransferNotScheduled, "Der Status der Etappe liegt nicht zwischen 25 und 99.");
        }

        if (task.AssignmentCount < 1)
        {
            return new OutboundRejection(TabletRules.TransferNotScheduled, "Die Etappe hat keine Zuteilung.");
        }

        if (!task.IsDossierActive)
        {
            return new OutboundRejection(TabletRules.TransferNotScheduled, "Das Dossier des Auftrags ist nicht aktiv.");
        }

        if (!CanFormatOrderId(task.OrderNumber, task.TaskNumber))
        {
            return new OutboundRejection(TabletRules.FormatInvalid, "Auftrags- und Etappennummer ergeben keine Kennung für das Tablet.");
        }

        return FindLeader(task) is null
            ? new OutboundRejection(TabletRules.TransferNoLeader, "Kein Teamleiter mit Personalnummer in der Etappe.")
            : null;
    }

    /// <summary>
    /// Der Teamleiter (XR-04, <c>VEHICLE_ID</c>): eine Person mit «TL» und Nummer grösser 0;
    /// disponierte zuerst, dann nach Sortierung der Funktion.
    /// </summary>
    public static TabletTaskAssignmentSource? FindLeader(TabletTaskSource task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Assignments
            .Where(assignment => assignment.IsLeader && TabletResourceKinds.IsPerson(assignment.ResourceKind) && assignment.ResourceNumber > 0)
            .OrderBy(assignment => assignment.IsScheduled ? 0 : 1)
            .ThenBy(assignment => assignment.FunctionSort)
            .ThenBy(assignment => assignment.ResourceKind)
            .ThenBy(assignment => assignment.ResourceNumber)
            .FirstOrDefault();
    }

    /// <summary>
    /// Fahrzeuge der Datei (Art 3, XR-05): disponierte Zuteilungen von Fahrzeugen und
    /// Agenturfahrzeugen, nach Sortierung der Funktion, Art und Nummer.
    /// </summary>
    public static IReadOnlyList<TabletTaskAssignmentSource> Vehicles(TabletTaskSource task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Assignments
            .Where(assignment => assignment.IsScheduled && TabletResourceKinds.IsVehicle(assignment.ResourceKind))
            .OrderBy(assignment => assignment.FunctionSort)
            .ThenBy(assignment => assignment.ResourceKind)
            .ThenBy(assignment => assignment.ResourceNumber)
            .ThenBy(assignment => assignment.AssignmentId)
            .ToList();
    }

    /// <summary>
    /// Personen der Datei (Art 2, XR-05): disponierte Zuteilungen mit Funktion, nach Sortierung der
    /// Funktion, dann Mitarbeiter vor Agenturmitarbeitern, dann Name (<c>usp_ORDE_LL_InitOrderTaskAll</c>).
    /// </summary>
    public static IReadOnlyList<TabletTaskAssignmentSource> Persons(TabletTaskSource task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Assignments
            .Where(assignment => assignment.IsScheduled && assignment.FunctionId is not null && TabletResourceKinds.IsPerson(assignment.ResourceKind))
            .OrderBy(assignment => assignment.FunctionSort)
            .ThenBy(assignment => assignment.ResourceKind)
            .ThenBy(assignment => assignment.ResourceName, _nameOrder)
            .ThenBy(assignment => assignment.AssignmentId)
            .ToList();
    }

    /// <summary>Material der Datei (Art 1): Positionen mit Gruppentyp Verkauf oder Miete, ohne Lagermiete.</summary>
    public static IReadOnlyList<TabletTaskPositionSource> Items(TabletTaskSource task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Positions
            .Where(position => (position.GroupTypeNumber is SalesGroupType or RentGroupType) && !position.IsWarehouseRent)
            .ToList();
    }
}
