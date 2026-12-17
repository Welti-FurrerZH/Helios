namespace Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

/// <summary>Eine aktive Artikelnummer-Regel, wie die Erkennung sie liest (<c>wms_barcode_rules</c>, 3.3).</summary>
public sealed record BarcodeRuleData(
    Guid Id,
    Guid? ClientId,
    int SortOrder,
    BarcodeMatchKind MatchKind,
    string Pattern,
    BarcodeTransform Transform);

/// <summary>
/// Artikelnummer-Regeln in «Hinzufügen» (Entwurf «Scanner-App» WR-S12, WR-S14; Original <c>AddViewModel.cs:297-341</c>
/// mit den fest codierten Kennungen <c>ima</c>, <c>uzh</c>, <c>87</c>, <c>71</c>, die die Übernahme als Daten anlegt).
/// Rein, ohne Datenzugriff.
/// </summary>
/// <remarks>
/// Teile: Trenner «_», falls vorhanden, sonst «-» (das Original mischte die Trenner, wenn beide vorkamen). Erst ab drei
/// Teilen gibt es einen «letzten Teil» und eine Umformung; ein einstelliger letzter Teil führt nicht mehr zum Absturz
/// (VF-S05), es zählt das vorhandene Zeichen.
/// </remarks>
public static class ItemNumberRules
{
    /// <summary>
    /// WR-S12: die erste Regel nach <see cref="BarcodeRuleData.SortOrder"/>, die trifft; Ergebnis ist der nach dieser
    /// Regel umgeformte Code (die gesuchte Artikelnummer), <c>null</c> = keine Regel trifft (der Code ist dann eine
    /// Seriennummer und bleibt unverändert, WR-S14). «enthält» prüft den umgeformten Code ohne Gross- und
    /// Kleinschreibung, «letzter Teil beginnt mit» den letzten Teil des ursprünglichen Codes.
    /// </summary>
    public static string? Match(string code, IReadOnlyList<BarcodeRuleData> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (string.IsNullOrEmpty(code))
        {
            return null;
        }

        var lastSegment = LastSegment(code);
        foreach (var rule in rules.OrderBy(rule => rule.SortOrder).ThenBy(rule => rule.Id))
        {
            if (string.IsNullOrEmpty(rule.Pattern))
            {
                continue;
            }

            var transformed = Transform(code, rule.Transform);
            var matches = rule.MatchKind switch
            {
                BarcodeMatchKind.Contains => transformed.Contains(rule.Pattern, StringComparison.OrdinalIgnoreCase),
                BarcodeMatchKind.LastSegmentStartsWith => lastSegment is not null
                    && lastSegment.StartsWith(rule.Pattern, StringComparison.OrdinalIgnoreCase),
                _ => false,
            };
            if (matches)
            {
                return transformed;
            }
        }

        return null;
    }

    /// <summary>
    /// Umformung 1: zweiter Teil + «-» + die ersten zwei Zeichen des letzten Teils, nur bei drei und mehr Teilen und
    /// nicht leerem letztem Teil; sonst unverändert. Beispiele: <c>ima_12345_87001</c> → <c>12345-87</c>,
    /// <c>uzh-4711-71x</c> → <c>4711-71</c>, <c>A-B</c> bleibt.
    /// </summary>
    public static string Transform(string code, BarcodeTransform transform)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (transform != BarcodeTransform.SecondSegmentAndTwo)
        {
            return code;
        }

        var parts = Split(code);
        if (parts.Length < 3 || parts[^1].Length == 0)
        {
            return code;
        }

        var last = parts[^1];
        return parts[1] + "-" + last[..Math.Min(2, last.Length)];
    }

    /// <summary>Letzter Teil bei drei und mehr Teilen, sonst <c>null</c>.</summary>
    public static string? LastSegment(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var parts = Split(code);
        return parts.Length >= 3 ? parts[^1] : null;
    }

    private static string[] Split(string code) => code.Split(code.Contains('_', StringComparison.Ordinal) ? '_' : '-');
}
