using Helios.Modules.Order.Domain.Calculation;

namespace Helios.Modules.Order.Application.PaperLists;

/// <summary>
/// Rechte der vier Masken rund um den Materialschein (Entwurf Materialschein 4.5): «Materialschein
/// bearbeiten» (<c>DeliveryNoteMaintain</c>), «Materialschein drucken» (<c>PrintNoteOfMaterial</c>),
/// «Materialschein (leer) drucken» (<c>PrintEmptyNoteOfMaterial</c>) und «Auftragsscheine drucken»
/// (<c>PrintOrderPapers</c>). Liste und Vorschau verlangen <c>.view</c>, Speichern und Drucken mit
/// Vermerk <c>.edit</c> (R-01); die Rechte der Maske «Auftrag» sind nicht nötig.
/// </summary>
public static class PaperListPermissions
{
    /// <summary>Präfix der Maske «Materialschein bearbeiten».</summary>
    public const string MaterialSlipsPrefix = "order.materialslips";

    /// <summary>«Materialschein bearbeiten»: Liste lesen.</summary>
    public const string MaterialSlipsView = "order.materialslips.view";

    /// <summary>«Materialschein bearbeiten»: bereitstellen (Status 20) und, mit <see cref="SetLocation"/>, den Standort setzen.</summary>
    public const string MaterialSlipsEdit = "order.materialslips.edit";

    /// <summary>Präfix der Maske «Materialschein drucken».</summary>
    public const string DeliveryNotesPrefix = "order.deliverynotes";

    /// <summary>«Materialschein drucken»: Liste und Vorschau.</summary>
    public const string DeliveryNotesView = "order.deliverynotes.view";

    /// <summary>«Materialschein drucken»: Drucken mit Vermerk.</summary>
    public const string DeliveryNotesEdit = "order.deliverynotes.edit";

    /// <summary>Präfix der Maske «Materialschein (leer) drucken».</summary>
    public const string EmptyMaterialSlipsPrefix = "order.emptymaterialslips";

    /// <summary>«Materialschein (leer) drucken»: das PDF.</summary>
    public const string EmptyMaterialSlipsView = "order.emptymaterialslips.view";

    /// <summary>Präfix der Maske «Auftragsscheine drucken».</summary>
    public const string OrderSlipsPrefix = "order.orderslips";

    /// <summary>«Auftragsscheine drucken»: Liste und Vorschau.</summary>
    public const string OrderSlipsView = "order.orderslips.view";

    /// <summary>«Auftragsscheine drucken»: Drucken mit Vermerk.</summary>
    public const string OrderSlipsEdit = "order.orderslips.edit";

    /// <summary>
    /// R-02: Die Ansicht Standort verlangt zusätzlich das Änderungsrecht der Tafel (Original: fest die
    /// Rolle 12 «Disposition», berichtigt F-Ms-09). Nur als Text, kein Verweis auf das Modul Disposition.
    /// </summary>
    public const string SetLocation = "disposition.board.edit";
}

/// <summary>Grenzen der Listen und Sammelbefehle (Entwurf Materialschein L-01, L-05, L-06, L-13, V-04).</summary>
public static class PaperListLimits
{
    /// <summary>L-01: grösster Zeitraum der Maske «Materialschein bearbeiten» in Tagen, beide Tage eingeschlossen.</summary>
    public const int MaxRangeDays = 31;

    /// <summary>L-06: Zeilen je Seite, zugleich die grösste Seite.</summary>
    public const int PageSize = 100;

    /// <summary>L-13: höchste Zeilenzahl einer Tagesliste.</summary>
    public const int MaxDayRows = 500;

    /// <summary>L-05: höchste Zeilenzahl je Speichern.</summary>
    public const int MaxSaveRows = 500;

    /// <summary>V-04: höchste Zahl Etappen je Druck.</summary>
    public const int MaxPrintTasks = 100;

    /// <summary>Höchste Zahl Kopien des leeren Materialscheins.</summary>
    public const int MaxCopies = 50;
}

/// <summary>Entscheidungstabelle der Maske «Auftragsscheine drucken» (L-10).</summary>
public static class OrderSlipSelection
{
    /// <summary>Höchster Status einer Etappe (verrechnet).</summary>
    public const int HighestStatus = OrderStatusRules.MarkedInvoiced;

    /// <summary>
    /// Statusfenster und Zuteilung: ohne Kopie und ohne «nicht disponierte» genau 25 mit Zuteilung;
    /// «nicht disponierte» ohne Kopie 0 bis 24 ohne Zuteilung; Kopie 26 bis 99, mit Zuteilung ausser
    /// bei «nicht disponierte» (<c>P/usp_ORDE_GetOrderPaperList.sql:88-108</c>).
    /// </summary>
    /// <param name="copy">Kästchen «Kopie».</param>
    /// <param name="notScheduled">Kästchen «nicht disponierte Auftragsscheine».</param>
    public static (int From, int To, bool RequiresAssignment) StatusRange(bool copy, bool notScheduled) => (copy, notScheduled) switch
    {
        (false, false) => (OrderStatusRules.Dispatched, OrderStatusRules.Dispatched, true),
        (false, true) => (0, OrderStatusRules.Dispatched - 1, false),
        (true, false) => (OrderStatusRules.PaperPrinted, HighestStatus, true),
        (true, true) => (OrderStatusRules.PaperPrinted, HighestStatus, false),
    };
}

/// <summary>Ansicht der Maske «Materialschein bearbeiten» (R-02, R-03).</summary>
public enum MaterialSlipMode
{
    /// <summary>Bereitstellen: die erfassten Etappen der eigenen Aufträge; Speichern hebt auf Status 20.</summary>
    Ready = 1,

    /// <summary>Standort: alle Etappen eines Dispositionsbereichs; Speichern setzt den Standort.</summary>
    Location = 2,
}
