using Helios.Modules.Project.Application.Common.Ports;

namespace Helios.Modules.Project.Application.DossierClosing;

/// <summary>Warum ein Abschlussdatum nicht gesetzt werden darf (Entwurf 4.5).</summary>
public enum DossierClosingProblem
{
    /// <summary>Das Datum ist zulässig.</summary>
    None = 0,

    /// <summary>
    /// Auftrag, Rechnung oder Mietkonto haben nicht geantwortet, und das Dossier hat Aufträge:
    /// ohne Prüfergebnis kein Abschluss (F-07, A-Dos-07; Annahme in Entwurf 8.4, Paket 4).
    /// </summary>
    FactsIncomplete = 1,

    /// <summary>«Offenes Mietartikelkonto»: Ein Mietartikel ist offen (R-27).</summary>
    OpenRentItems = 2,

    /// <summary>Das Datum liegt vor dem frühesten Abschlussdatum (R-26, R-28).</summary>
    BeforeEarliestDate = 3,
}

/// <summary>
/// Reine Regeln des Abschlusses (Entwurf 4.5 und 4.6; Altsystem <c>usp_PROJ_GetMaxDateForClosing</c>,
/// <c>xsProjectManager.cs:1789-1867</c>).
/// </summary>
/// <remarks>
/// Das Original verschluckt einen Fehler der Prüfung und schliesst dann ungeprüft ab (F-07). Hier
/// gilt: Was nicht bekannt ist, zählt nicht als «leer». Fehlt eine Antwort, lässt sich nur ein
/// Dossier ohne Aufträge abschliessen; ohne Aufträge gibt es weder Etappen noch Rechnungen noch
/// Mietartikel, die das Datum begrenzen könnten.
/// </remarks>
public static class DossierClosingRules
{
    /// <summary>
    /// Frühestes Abschlussdatum (R-26): das spätere aus dem spätesten Etappentermin der Aufträge und
    /// dem spätesten Rechnungsdatum; <c>null</c>, wenn keines bekannt ist.
    /// </summary>
    public static DateOnly? EarliestClosingDate(DateOnly? latestTaskDate, DateOnly? latestInvoiceDate) =>
        (latestTaskDate, latestInvoiceDate) switch
        {
            ({ } task, { } invoice) => task > invoice ? task : invoice,
            ({ } task, null) => task,
            (null, { } invoice) => invoice,
            _ => null,
        };

    /// <summary>Frühestes Abschlussdatum aus den Fakten; nur bekannte Teile zählen.</summary>
    public static DateOnly? EarliestClosingDate(DossierClosingFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return EarliestClosingDate(
            facts.OrdersKnown ? facts.LatestOrderTaskDate : null,
            facts.InvoicesKnown ? facts.LatestInvoiceDate : null);
    }

    /// <summary>«Offenes Mietartikelkonto» (R-27); nur wenn das Mietkonto geantwortet hat.</summary>
    public static bool HasOpenRentItems(DossierClosingFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.RentAccountKnown && facts.HasOpenRentItems;
    }

    /// <summary>
    /// Hat das Dossier Aufträge? Massgeblich ist der Auftrag (Vertrag 1.4); hat er nicht geantwortet,
    /// gelten die eigenen Verknüpfungen «Auftrag im Dossier» als Hinweis.
    /// </summary>
    /// <param name="facts">Die Fakten aus dem Port.</param>
    /// <param name="linkedOrderCount">Anzahl der nicht gelöschten Verknüpfungen des Dossiers.</param>
    public static bool HasOrders(DossierClosingFacts facts, int linkedOrderCount)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.OrdersKnown ? facts.OrderCount > 0 : linkedOrderCount > 0;
    }

    /// <summary>
    /// Prüft ein neues Abschlussdatum (R-26 bis R-28). Das Entfernen des Datums (wieder öffnen)
    /// prüft diese Funktion nicht; es ist immer zulässig.
    /// </summary>
    /// <param name="closingDate">Das gewünschte Abschlussdatum.</param>
    /// <param name="facts">Die Fakten aus dem Port.</param>
    /// <param name="hasOrders">Ergebnis von <see cref="HasOrders"/>.</param>
    public static DossierClosingProblem Check(DateOnly closingDate, DossierClosingFacts facts, bool hasOrders)
    {
        ArgumentNullException.ThrowIfNull(facts);

        if (!facts.IsComplete && hasOrders)
        {
            return DossierClosingProblem.FactsIncomplete;
        }

        if (HasOpenRentItems(facts))
        {
            return DossierClosingProblem.OpenRentItems;
        }

        return EarliestClosingDate(facts) is { } earliest && closingDate < earliest
            ? DossierClosingProblem.BeforeEarliestDate
            : DossierClosingProblem.None;
    }

    /// <summary>Lässt sich das Dossier auf dieses Datum abschliessen?</summary>
    public static bool CanClose(DateOnly closingDate, DossierClosingFacts facts, bool hasOrders) =>
        Check(closingDate, facts, hasOrders) == DossierClosingProblem.None;
}
