namespace Helios.Modules.Disposition.Domain.Rules;

/// <summary>Zustand einer Etappe in der Tafel (Entwurf Disposition 3.4). Geführt wird der Status im Auftrag.</summary>
public enum BoardTaskState
{
    /// <summary>Offen: Status 15 bis 24, nicht gesperrt, nicht «Tmp» («Tagesauftrag» bzw. «Unvollständig»).</summary>
    Open = 0,

    /// <summary>Vorläufig disponiert: nicht gesperrt, «Tmp» gesetzt («temp. disponiert»).</summary>
    Temporary = 1,

    /// <summary>Disponiert: gesperrt, Status 25 bis 29.</summary>
    Scheduled = 2,

    /// <summary>Rückgemeldet oder verrechnet (Status ab 30): «Disponiert», in der Tafel nicht änderbar (R-12).</summary>
    Beyond = 3,
}

/// <summary>Bildet den Zustand der Tafel aus Status, Sperre und «Tmp» der Etappe (3.4).</summary>
public static class BoardTaskStates
{
    /// <summary>Status «disponiert»: Sperren hebt die Etappe mindestens hierauf.</summary>
    public const int ScheduledStatus = 25;

    /// <summary>Ab diesem Status (rückgemeldet, verrechnet) ändert die Tafel nichts mehr (R-12, Reg. A-084).</summary>
    public const int BeyondStatus = 30;

    /// <summary>Der Zustand einer Etappe.</summary>
    /// <param name="status">Status der Etappe.</param>
    /// <param name="isLocked">Schloss gesetzt.</param>
    /// <param name="isTemporary">«Tmp» gesetzt.</param>
    public static BoardTaskState From(int status, bool isLocked, bool isTemporary)
    {
        if (status >= BeyondStatus)
        {
            return BoardTaskState.Beyond;
        }

        if (isLocked)
        {
            return BoardTaskState.Scheduled;
        }

        return isTemporary ? BoardTaskState.Temporary : BoardTaskState.Open;
    }

    /// <summary>Die Tafel darf die Etappe ändern: alles ausser <see cref="BoardTaskState.Beyond"/> (R-12).</summary>
    public static bool CanEdit(BoardTaskState state) => state != BoardTaskState.Beyond;

    /// <summary>
    /// Zuteilungen werden nur an gesperrten oder vorläufigen Etappen gespeichert; an offenen bleiben
    /// nur Wünsche (R-18).
    /// </summary>
    public static bool KeepsAssignments(BoardTaskState state) => state is BoardTaskState.Scheduled or BoardTaskState.Temporary;

    /// <summary>
    /// Eine Ressource lässt sich auf die Etappe fallen lassen: nicht auf gesperrte, disponierte oder
    /// spätere (R-10).
    /// </summary>
    public static bool AcceptsDrop(BoardTaskState state) => state is BoardTaskState.Open or BoardTaskState.Temporary;
}
