namespace Helios.Modules.Quotation.Domain.CalculationTemplates;

/// <summary>Art einer Zeile der Kalkulation einer Offerte (Altsystem <c>intProfitOrTotal</c>).</summary>
public enum CalculationLineKind
{
    /// <summary>Kostenzeile aus dem Schema oder von Hand ergänzt.</summary>
    Cost = 0,

    /// <summary>Zeile «Profit»: trägt die von Hand gesetzte Gesamtmarge.</summary>
    Profit = 1,

    /// <summary>Zeile «Total»: Summe der inkludierten Kostenzeilen und Marge.</summary>
    Total = 2,
}

/// <summary>Woher der Betrag einer Kostenzeile in der Offerte kommt.</summary>
public enum CalculationCostSource
{
    /// <summary>Menge und Preis werden in der Zeile erfasst.</summary>
    Manual = 0,

    /// <summary>Summe der Positionen «Dienstleistung» der gewählten Etappen.</summary>
    ServicePositions = 1,

    /// <summary>Summe der Positionen «Verkauf» der gewählten Etappen.</summary>
    SalesPositions = 2,
}

/// <summary>
/// Zeile, die die Offerte aus einem Kalkulationsschema anlegt. Menge, Kurs, Beträge und Marge
/// beginnen bei 0 und gehören zur Offerte; hier steht nur, was aus dem Schema stammt.
/// </summary>
/// <param name="Kind">Kostenzeile, «Profit» oder «Total».</param>
/// <param name="TemplateLineId">Zeile des Schemas, aus der die Kostenzeile stammt; leer bei «Profit» und «Total».</param>
/// <param name="SortOrder">Platz in der Kalkulation des Verkehrsträgers.</param>
/// <param name="Description">Bezeichnung.</param>
/// <param name="CalcCode">Kennzeichen «Calc» des Schemas.</param>
/// <param name="Price">Kostenpreis in Firmenwährung, unverändert aus dem Schema (vier Nachkommastellen).</param>
/// <param name="SalesPrice">Verkaufspreis in Firmenwährung, unverändert aus dem Schema (vier Nachkommastellen).</param>
/// <param name="IsIncluded">Die Zeile zählt zum Total.</param>
/// <param name="CostSource">Woher der Betrag der Zeile kommt.</param>
public sealed record PlannedCalculationLine(
    CalculationLineKind Kind,
    CalculationTemplateLineId? TemplateLineId,
    int SortOrder,
    string Description,
    string CalcCode,
    decimal Price,
    decimal SalesPrice,
    bool IsIncluded,
    CalculationCostSource CostSource)
{
    /// <summary>
    /// Die Preise der Zeile sind in der Offerte gesperrt, wenn das Kennzeichen «Calc» gesetzt ist
    /// (Altsystem: <c>xsCalculationManager</c>, Zellen <c>decPriceFC</c> und <c>decPrice</c>).
    /// </summary>
    public bool IsPriceLocked => CalcCode.Length > 0;
}

/// <summary>
/// Regeln, nach denen die Offerte ein Kalkulationsschema liest: welche Zeilen sie in welcher
/// Reihenfolge anlegt. Reine Funktionen ohne Datenzugriff.
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: <c>usp_QUOT_NewQuotationCalculation</c>. Die Prozedur schreibt zuerst die
/// inkludierten Zeilen des Schemas mit ihrer Sortierung, dann «Profit» (998) und «Total» (999),
/// dann die nicht inkludierten Zeilen mit Sortierung + 10000. Die Kalkulation wird stets nach
/// dieser Sortierung gezeigt: oben die Zeilen, die zum Total zählen, darunter das Total, darunter
/// die Zeilen, die nur als Zusatz gedruckt werden.
/// </para>
/// <para>
/// Faktoren und Rundung: Das Schema liefert keine Faktoren. Kostenpreis und Verkaufspreis
/// werden unverändert übernommen (Schema und Offerte führen beide vier Nachkommastellen), es
/// wird nicht gerundet. Menge, Kurs und alle Beträge beginnen bei 0.
/// </para>
/// <para>
/// Berichtigt gegenüber dem Altsystem: Die Kostenzeile verweist auf die Zeile des Schemas, aus
/// der sie stammt. Das Altsystem schreibt in <c>intCalculationDID</c> die Nummer des Schemas
/// (<c>usp_QUOT_NewQuotationCalculation.sql</c>, Zeilen 104 und 257). Und eine inkludierte
/// Zeile kann nicht hinter «Profit» und «Total» geraten, weil die Sortierung im Schema auf
/// <see cref="CalculationTemplateLine.SortOrderMax"/> begrenzt ist.
/// </para>
/// </remarks>
public static class QuotationCalculationPlan
{
    /// <summary>Platz der Zeile «Profit».</summary>
    public const int ProfitSortOrder = 998;

    /// <summary>Platz der Zeile «Total».</summary>
    public const int TotalSortOrder = 999;

    /// <summary>Um so viel liegt eine nicht inkludierte Zeile hinter ihrer Sortierung im Schema.</summary>
    public const int NotIncludedOffset = 10_000;

    /// <summary>Bezeichnung der Zeile «Profit» (im Altsystem fest, nicht übersetzt).</summary>
    public const string ProfitDescription = "Profit";

    /// <summary>Bezeichnung der Zeile «Total» (im Altsystem fest, nicht übersetzt).</summary>
    public const string TotalDescription = "Total";

    /// <summary>
    /// Die Zeilen, die die Offerte für einen Verkehrsträger aus dem Schema anlegt, in der
    /// Reihenfolge der Kalkulation. Auch ein Schema ohne Zeilen ergibt «Profit» und «Total».
    /// </summary>
    public static IReadOnlyList<PlannedCalculationLine> FromTemplate(CalculationTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);

        var lines = template.ActiveLines.ToList();
        var plan = new List<PlannedCalculationLine>(lines.Count + 2);

        plan.AddRange(lines.Where(line => line.IsIncluded).Select(ToPlanned));
        plan.Add(Fixed(CalculationLineKind.Profit, ProfitSortOrder, ProfitDescription));
        plan.Add(Fixed(CalculationLineKind.Total, TotalSortOrder, TotalDescription));
        plan.AddRange(lines.Where(line => !line.IsIncluded).Select(ToPlanned));

        return plan;
    }

    /// <summary>Platz einer Zeile des Schemas in der Kalkulation der Offerte.</summary>
    /// <param name="templateSortOrder">Sortierung der Zeile im Schema.</param>
    /// <param name="isIncluded">Die Zeile zählt zum Total.</param>
    public static int SortOrderFor(int templateSortOrder, bool isIncluded)
    {
        if (templateSortOrder is < 0 or > CalculationTemplateLine.SortOrderMax)
        {
            throw new ArgumentOutOfRangeException(
                nameof(templateSortOrder),
                templateSortOrder,
                $"Die Sortierung muss von 0 bis {CalculationTemplateLine.SortOrderMax} reichen.");
        }

        return isIncluded ? templateSortOrder : templateSortOrder + NotIncludedOffset;
    }

    /// <summary>
    /// Neuer Platz einer Kostenzeile der Offerte, wenn «inkludiert» umgeschaltet wird: Eine Zeile,
    /// die nicht mehr zählt, rückt um <see cref="NotIncludedOffset"/> hinter das Total; eine, die
    /// wieder zählt, rückt um gleich viel zurück (Altsystem: <c>xsCalculationManager</c>, Klick
    /// auf «inkludiert»). Die Plätze von «Profit» und «Total» bleiben, und eine Zeile, die schon
    /// auf der richtigen Seite steht, bleibt, wo sie ist.
    /// </summary>
    /// <param name="sortOrder">Heutiger Platz der Zeile.</param>
    /// <param name="isIncluded">Neuer Wert von «inkludiert».</param>
    public static int SortOrderAfterToggle(int sortOrder, bool isIncluded)
    {
        if (sortOrder is ProfitSortOrder or TotalSortOrder)
        {
            return sortOrder;
        }

        if (sortOrder < ProfitSortOrder && !isIncluded)
        {
            return sortOrder + NotIncludedOffset;
        }

        // Wie im Altsystem gilt das für jeden Platz hinter dem Total. Eine von Hand ergänzte Zeile
        // (Platz ab 1000) erhält so einen Platz unter 0 und steht dann zuoberst bei den
        // inkludierten Zeilen.
        if (sortOrder > TotalSortOrder && isIncluded)
        {
            return sortOrder - NotIncludedOffset;
        }

        return sortOrder;
    }

    /// <summary>
    /// Woher der Betrag einer Zeile kommt. Sind «Dienstleistung» und «Verkauf» beide gesetzt, gilt
    /// «Verkauf» (Altsystem: die zweite Abfrage überschreibt die erste).
    /// </summary>
    public static CalculationCostSource CostSourceOf(bool isServiceItem, bool isSalesItem) =>
        isSalesItem ? CalculationCostSource.SalesPositions
        : isServiceItem ? CalculationCostSource.ServicePositions
        : CalculationCostSource.Manual;

    private static PlannedCalculationLine ToPlanned(CalculationTemplateLine line) =>
        new(
            CalculationLineKind.Cost,
            line.Id,
            SortOrderFor(line.SortOrder, line.IsIncluded),
            line.Description,
            line.CalcCode,
            line.Price,
            line.SalesPrice,
            line.IsIncluded,
            CostSourceOf(line.IsServiceItem, line.IsSalesItem));

    private static PlannedCalculationLine Fixed(CalculationLineKind kind, int sortOrder, string description) =>
        new(kind, null, sortOrder, description, string.Empty, 0m, 0m, false, CalculationCostSource.Manual);
}
