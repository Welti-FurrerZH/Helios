namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// Die Drucklisten der Disposition (Entwurf Disposition 5.6, 8.5). Die Nummern sind die des
/// Auswahldialogs im Original (<c>dlgDispoSelectPrintlist.cs:59-94</c>, <c>clsOrder.PrintDispo</c>).
/// </summary>
public enum DispositionListKind
{
    /// <summary>«Disposition Vorschlag (Alles)»: Etappen des Tages und die Liste ohne Zeit.</summary>
    ProposalAll = 1,

    /// <summary>«Disposition definitiv»: disponierte Etappen des Tages mit ihren Zuteilungen.</summary>
    DefinitiveDay = 2,

    /// <summary>«Auftragsliste»: Etappen eines Zeitraums, mit und ohne Zeit (auch «Drucken» in der Planung).</summary>
    OrderList = 3,

    /// <summary>«Disposition Vorschlag (nur ohne Zeitangaben)».</summary>
    ProposalUntimed = 4,

    /// <summary>«Disposition Vorschlag (nur mit Zeitangaben)».</summary>
    ProposalTimed = 5,

    /// <summary>«Wunschpersonen und Wunschfahrzeuge» des Tages.</summary>
    Wishes = 6,

    /// <summary>«Lade- Abladeliste» eines Zeitraums.</summary>
    LoadUnload = 7,

    /// <summary>«Disposition definitiv pro Mitarbeiter» («Mitarbeitereinsatzliste») eines Zeitraums.</summary>
    DefinitiveByEmployee = 8,

    /// <summary>«Disposition definitiv Mitarbeiter/Fahrzeug Einsatz pro Tag».</summary>
    DefinitiveByResourceDay = 9,
}

/// <summary>Reihenfolge der Auftragsliste (Original <c>dlgOrderListDate</c>, <c>@intSort</c>).</summary>
public enum DispositionListSort
{
    /// <summary>«nach Datum, Auftrags-Nr.» (Vorgabe).</summary>
    ByDate = 1,

    /// <summary>«nach Auftrags-Nr., Datum».</summary>
    ByOrderNumber = 2,
}

/// <summary>Titel, Reihenfolge und Eingaben der Drucklisten.</summary>
public static class DispositionLists
{
    /// <summary>Längster Zeitraum einer Liste in Tagen (Grenze von <c>ListSchedulableTasks</c>).</summary>
    public const int MaxRangeDays = 92;

    /// <summary>Alle Listen in der Reihenfolge des Auswahldialogs im Original: 1, 5, 4, 2, 8, 9, 6, 7, 3.</summary>
    public static IReadOnlyList<DispositionListKind> All { get; } =
    [
        DispositionListKind.ProposalAll,
        DispositionListKind.ProposalTimed,
        DispositionListKind.ProposalUntimed,
        DispositionListKind.DefinitiveDay,
        DispositionListKind.DefinitiveByEmployee,
        DispositionListKind.DefinitiveByResourceDay,
        DispositionListKind.Wishes,
        DispositionListKind.LoadUnload,
        DispositionListKind.OrderList,
    ];

    /// <summary>Bezeichnung in der Auswahl (Wortlaut des Originals; «definitv» ist dort ein Tippfehler).</summary>
    public static string Title(DispositionListKind kind) => kind switch
    {
        DispositionListKind.ProposalAll => "Disposition Vorschlag (Alles)",
        DispositionListKind.ProposalTimed => "Disposition Vorschlag (nur mit Zeitangaben)",
        DispositionListKind.ProposalUntimed => "Disposition Vorschlag (nur ohne Zeitangaben)",
        DispositionListKind.DefinitiveDay => "Disposition definitiv",
        DispositionListKind.DefinitiveByEmployee => "Disposition definitiv pro Mitarbeiter",
        DispositionListKind.DefinitiveByResourceDay => "Disposition definitiv Mitarbeiter/Fahrzeug Einsatz pro Tag",
        DispositionListKind.Wishes => "Wunschpersonen und Wunschfahrzeuge",
        DispositionListKind.LoadUnload => "Lade- Abladeliste",
        DispositionListKind.OrderList => "Auftragsliste",
        _ => "Liste",
    };

    /// <summary>
    /// Titel auf dem Papier (Original <c>JobTitle</c>, <c>clsOrder.cs:286, 323, 354, 398, 459, 516</c>
    /// und <c>:136</c>).
    /// </summary>
    public static string PaperTitle(DispositionListKind kind) => kind switch
    {
        DispositionListKind.ProposalAll or DispositionListKind.ProposalTimed or DispositionListKind.ProposalUntimed => "Disposition Vorschlag",
        DispositionListKind.DefinitiveDay => "Disposition definitiv",
        DispositionListKind.DefinitiveByEmployee => "Mitarbeitereinsatzliste",
        DispositionListKind.DefinitiveByResourceDay => "Mitarbeiter- und Fahrzeugeinsatz",
        DispositionListKind.Wishes => "Wunschpersonen / Fahrzeuge",
        DispositionListKind.LoadUnload => "Lade- / Abladeliste",
        DispositionListKind.OrderList => "Auftragsliste Alle",
        _ => "Liste",
    };

    /// <summary>Fragt die Liste nach einem Zeitraum «Datum von … bis» (Original: Folgedialog)?</summary>
    public static bool UsesDateRange(DispositionListKind kind) =>
        kind is DispositionListKind.LoadUnload or DispositionListKind.DefinitiveByEmployee or DispositionListKind.OrderList;

    /// <summary>Fragt die Liste nach einem Mitarbeiter (leer = alle)?</summary>
    public static bool UsesStaffMember(DispositionListKind kind) => kind is DispositionListKind.DefinitiveByEmployee;

    /// <summary>Zeigt die Liste die Etappen ohne Zeit bis zum Tag (Liste ohne Zeit der Tafel, R-03)?</summary>
    public static bool UsesUntimedBacklog(DispositionListKind kind) =>
        kind is DispositionListKind.ProposalAll or DispositionListKind.ProposalUntimed;

    /// <summary>Zeigt die Liste die Ausfälle des Tages (Original: <c>tblRecourceLeave</c> im Datensatz des Vorschlags)?</summary>
    public static bool UsesAbsences(DispositionListKind kind) =>
        kind is DispositionListKind.ProposalAll or DispositionListKind.ProposalTimed or DispositionListKind.ProposalUntimed;
}
