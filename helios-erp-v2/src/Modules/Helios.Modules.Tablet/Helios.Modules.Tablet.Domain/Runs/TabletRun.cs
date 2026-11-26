using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Tablet.Domain.Runs;

/// <summary>Art eines Laufs (Spalte <c>runs.kind</c>).</summary>
public static class TabletRunKinds
{
    /// <summary>Aufträge (Abendlauf).</summary>
    public const int OrdersNightly = 1;

    /// <summary>Auftrag (einzeln, «Transfer manuell»).</summary>
    public const int OrderSingle = 2;

    /// <summary>Stammdaten (Listen).</summary>
    public const int MasterData = 3;

    /// <summary>Einlesen der Rückdateien.</summary>
    public const int Inbound = 4;

    /// <summary>Automatisch schliessen (XR-14).</summary>
    public const int AutoClose = 5;

    /// <summary>Vergleich (7.3).</summary>
    public const int Compare = 6;

    /// <summary><c>true</c> für eine bekannte Art.</summary>
    public static bool IsValid(int kind) => kind is >= OrdersNightly and <= Compare;
}

/// <summary>Auslöser eines Laufs (Spalte <c>runs.trigger</c>).</summary>
public static class TabletRunTriggers
{
    /// <summary>Zeitplan (Abendlauf; je Art und Tag genau einmal).</summary>
    public const int Schedule = 1;

    /// <summary>Benutzer.</summary>
    public const int User = 2;

    /// <summary>Wiederholung.</summary>
    public const int Retry = 3;

    /// <summary><c>true</c> für einen bekannten Auslöser.</summary>
    public static bool IsValid(int trigger) => trigger is Schedule or User or Retry;
}

/// <summary>Zustand eines Laufs (Spalte <c>runs.state</c>).</summary>
public static class TabletRunStates
{
    /// <summary>Läuft.</summary>
    public const int Running = 1;

    /// <summary>Beendet.</summary>
    public const int Finished = 2;

    /// <summary>Beendet mit Fehlern (einzelne Etappen oder Dateien).</summary>
    public const int FinishedWithErrors = 3;

    /// <summary>Gescheitert.</summary>
    public const int Failed = 4;
}

/// <summary>
/// Ein Lauf der Schnittstelle (Tabelle <c>tablet.runs</c>, Entwurf 3.2; Vorbild <c>xst_trtMOLog</c>).
/// Die Lauf-Nr. erscheint im Dialog «Transferstatus» als «ID». Ein Lauf des Zeitplans ist je
/// (Art, Tag) eindeutig (Teilindex): Der Abendlauf entsteht je Tag genau einmal, auch bei Neustart
/// oder zwei Instanzen.
/// </summary>
public sealed class TabletRun : AuditableEntity<Guid>
{
    /// <summary>Höchstlänge der Bemerkung.</summary>
    public const int RemarksMaxLength = 400;

    private TabletRun(Guid id, int runNumber, int kind, int trigger, DateOnly? businessDate, DateTime startedAt, Guid? requestedByUserId)
        : base(id)
    {
        RunNumber = runNumber;
        Kind = kind;
        Trigger = trigger;
        BusinessDate = businessDate;
        State = TabletRunStates.Running;
        StartedAt = startedAt;
        RequestedByUserId = requestedByUserId;
        Remarks = string.Empty;
    }

    private TabletRun()
    {
        Remarks = string.Empty;
    }

    /// <summary>Lauf-Nr. aus <c>tablet.run_number_seq</c>.</summary>
    public int RunNumber { get; private set; }

    /// <summary>Art (<see cref="TabletRunKinds"/>).</summary>
    public int Kind { get; private set; }

    /// <summary>Auslöser (<see cref="TabletRunTriggers"/>).</summary>
    public int Trigger { get; private set; }

    /// <summary>Tag des Abendlaufs (Schweizer Zeit); leer bei anderen Läufen.</summary>
    public DateOnly? BusinessDate { get; private set; }

    /// <summary>Zustand (<see cref="TabletRunStates"/>).</summary>
    public int State { get; private set; }

    /// <summary>Beginn (UTC).</summary>
    public DateTime StartedAt { get; private set; }

    /// <summary>Ende (UTC); leer, solange der Lauf läuft.</summary>
    public DateTime? FinishedAt { get; private set; }

    /// <summary>Benutzer, der den Lauf ausgelöst hat; leer beim Zeitplan.</summary>
    public Guid? RequestedByUserId { get; private set; }

    /// <summary>Zusammenfassung ohne Inhalte, z. B. «3 Listen, 41 Etappen, 1 ohne Teamleiter».</summary>
    public string Remarks { get; private set; }

    /// <summary><c>true</c>, solange der Lauf läuft.</summary>
    public bool IsRunning => State == TabletRunStates.Running;

    /// <summary>Beginnt einen Lauf.</summary>
    /// <param name="id">Id des Laufs.</param>
    /// <param name="runNumber">Lauf-Nr. (grösser 0).</param>
    /// <param name="kind">Art.</param>
    /// <param name="trigger">Auslöser.</param>
    /// <param name="businessDate">Tag; Pflicht beim Zeitplan.</param>
    /// <param name="startedAt">Beginn (UTC).</param>
    /// <param name="requestedByUserId">Auslösender Benutzer; leer beim Zeitplan.</param>
    public static TabletRun Start(Guid id, int runNumber, int kind, int trigger, DateOnly? businessDate, DateTime startedAt, Guid? requestedByUserId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Die Id des Laufs fehlt.", nameof(id));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(runNumber, 1);
        if (!TabletRunKinds.IsValid(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art des Laufs.");
        }

        if (!TabletRunTriggers.IsValid(trigger))
        {
            throw new ArgumentOutOfRangeException(nameof(trigger), trigger, "Unbekannter Auslöser des Laufs.");
        }

        if (trigger == TabletRunTriggers.Schedule && businessDate is null)
        {
            throw new ArgumentException("Ein Lauf des Zeitplans braucht den Tag.", nameof(businessDate));
        }

        return new TabletRun(id, runNumber, kind, trigger, businessDate, TabletClock.Utc(startedAt), requestedByUserId);
    }

    /// <summary>Beendet den Lauf (mit oder ohne Fehler einzelner Etappen oder Dateien).</summary>
    public void Finish(DateTime finishedAt, string remarks, bool withErrors)
    {
        State = withErrors ? TabletRunStates.FinishedWithErrors : TabletRunStates.Finished;
        FinishedAt = TabletClock.Utc(finishedAt);
        Remarks = Clip(remarks);
    }

    /// <summary>Der Lauf ist gescheitert.</summary>
    public void Fail(DateTime finishedAt, string remarks)
    {
        State = TabletRunStates.Failed;
        FinishedAt = TabletClock.Utc(finishedAt);
        Remarks = Clip(remarks);
    }

    /// <summary>Setzt die Bemerkung während des Laufs.</summary>
    public void SetRemarks(string remarks) => Remarks = Clip(remarks);

    private static string Clip(string? text)
    {
        var value = text?.Trim() ?? string.Empty;
        return value.Length <= RemarksMaxLength ? value : value[..RemarksMaxLength];
    }
}
