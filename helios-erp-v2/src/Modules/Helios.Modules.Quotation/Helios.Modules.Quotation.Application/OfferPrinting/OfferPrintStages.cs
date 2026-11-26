using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>Namen der Blockmarken (Entwurf «Offerte» 5.7, Tabelle «Blockmarken»).</summary>
public static class OfferBlockNames
{
    public const string Order = "Bestellung";
    public const string OrderWithoutFlat = "BestellungOhnePauschalen";
    public const string OrderFlatNational = "BestellungPauschalCH";
    public const string OrderFlatInternational = "BestellungPauschalINT";
    public const string OrderWarehouse = "BestellungLager";
    public const string OrderWithoutWarehouse = "BestellungOhneLager";
    public const string OrderOption = "BestellungOption";
    public const string CostSummary = "Kostenzusammenstellung";
    public const string CostSummaryComplex = "KostenzusammenstellungKomplex";
    public const string ClerkSignature = "SachbearbeiterUnterschrift";
    public const string ConsultantSignature = "AussendienstmitarbeiterUnterschrift";
    public const string SalesSignature = "VerkäuferUnterschrift";
}

/// <summary>Welche Etappen der Druck zeigt und in welcher Form.</summary>
public static class OfferPrintStages
{
    /// <summary>
    /// Die Etappen, wie der Druck sie zeigt, nach Nummer. Ohne Option: Etappen mit gleichem
    /// «Datum von» (auch beide ohne Datum) werden zur ersten von ihnen zusammengelegt, die die
    /// Positionen aller erhält (Original: <c>SP/usp_QUOT_WORD_InitQuotation.sql:756-786</c>; F-20,
    /// vorerst wie das Original, nur im Druck). Mit Option: die Etappen mit «Option» einzeln; das
    /// Original legte auch sie mit Etappen ohne Option desselben Datums zusammen (gleiche Stelle,
    /// <c>DELETE</c> ohne Bedingung auf «Option»), der Nachbau nicht.
    /// </summary>
    /// <param name="model">Die Offerte.</param>
    /// <param name="options"><c>true</c> für die Etappen mit «Option».</param>
    public static IReadOnlyList<OfferPrintStage> Printed(OfferPrintModel model, bool options)
    {
        ArgumentNullException.ThrowIfNull(model);
        var stages = model.Stages
            .Where(stage => stage.IsOption == options)
            .OrderBy(stage => stage.Number)
            .ToList();
        if (options)
        {
            return stages;
        }

        var merged = new List<OfferPrintStage>(stages.Count);
        foreach (var group in stages.GroupBy(stage => EffectiveDate(stage.DateFrom)))
        {
            var first = group.First();
            merged.Add(group.Count() == 1 ? first : first with { Positions = group.SelectMany(stage => stage.Positions).ToList() });
        }

        return merged;
    }

    /// <summary>
    /// Die Positionen, die zum Total zählen: alle, oder nur die der Etappen ohne Option, wenn
    /// optionale Etappen nicht zählen (Vertrag RK-9).
    /// </summary>
    public static IEnumerable<OfferPrintPosition> CountingPositions(OfferPrintModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Stages
            .Where(stage => model.OptionStagesCountInTotal || !stage.IsOption)
            .SelectMany(stage => stage.Positions);
    }

    /// <summary>01.01.1900 gilt wie im Original als leer.</summary>
    private static DateOnly? EffectiveDate(DateOnly? date) => date == OfferPrintFormat.LegacyEmptyDate ? null : date;
}

/// <summary>Sammelt nicht ersetzte Marken und Warnungen eines Drucks, je einmal in der Reihenfolge des Auftretens.</summary>
internal sealed class OfferPrintDiagnostics
{
    private readonly HashSet<string> _unresolvedSeen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _warningsSeen = new(StringComparer.Ordinal);

    public List<string> Unresolved { get; } = [];

    public List<string> Warnings { get; } = [];

    public void AddUnresolved(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            if (_unresolvedSeen.Add(name))
            {
                Unresolved.Add(name);
            }
        }
    }

    public void AddWarning(string warning)
    {
        if (_warningsSeen.Add(warning))
        {
            Warnings.Add(warning);
        }
    }
}

/// <summary>Füllt Wertmarken in formatiertem Text nach den Regeln 2 und 3 des Entwurfs «Offerte» 5.7.</summary>
internal static class OfferRichTextFill
{
    /// <summary>
    /// Entfernt zuerst die Marken ohne Wertmarke im Verzeichnis (sie werden gemeldet; Original:
    /// <c>LLQ:430</c>), dann setzt es die Werte ein (maskiert). So bleibt ein eingesetzter Wert
    /// unberührt, auch wenn er wie eine Marke aussieht.
    /// </summary>
    /// <returns>Der gefüllte Text in Normalform; <c>""</c>, wenn kein sichtbares Zeichen bleibt.</returns>
    public static string Fill(string? richText, IReadOnlyDictionary<string, string?> values, OfferPrintDiagnostics diagnostics)
    {
        var text = RichText.Sanitize(richText);
        if (text.Length == 0)
        {
            return "";
        }

        var unknown = RichTextPlaceholders.Find(text).Where(name => !values.ContainsKey(name)).ToList();
        if (unknown.Count > 0)
        {
            diagnostics.AddUnresolved(unknown);
            text = RichTextPlaceholders.Fill(text, unknown.ToDictionary(name => name, _ => (string?)null, StringComparer.Ordinal)).Text;
        }

        var filled = RichTextPlaceholders.Fill(text, values).Text;
        return RichText.IsEmpty(filled) ? "" : filled;
    }
}
