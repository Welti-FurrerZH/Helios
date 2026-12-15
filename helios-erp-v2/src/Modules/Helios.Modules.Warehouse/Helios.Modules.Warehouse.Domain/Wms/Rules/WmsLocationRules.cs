using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.Wms.Rules;

/// <summary>Teile eines Platzcodes: Kürzel von Lager, Geschoss, Regal und Fach (WR-33).</summary>
public sealed record WmsLocationCodeParts(string Warehouse, string Floor, string Rack, string Bin);

/// <summary>Platzcode des WMS (WR-33): Kürzel von Lager, Geschoss, Regal, Fach mit <c>-</c> verbunden.</summary>
public static class WmsLocationCode
{
    /// <summary>Trenner der Teile.</summary>
    public const char Separator = '-';

    /// <summary>Verbindet die vier Kürzel (je getrimmt).</summary>
    public static string Format(string warehouse, string floor, string rack, string bin) =>
        string.Join(Separator, new[] { warehouse, floor, rack, bin }.Select(part => (part ?? string.Empty).Trim()));

    /// <summary>
    /// Zerlegt einen Platzcode in höchstens vier Teile; der vierte (Fach) darf <c>-</c> enthalten. Weniger als vier
    /// Teile oder ein leerer Teil: <c>false</c>. Leerzeichen am Rand des Codes und der Teile fallen weg.
    /// </summary>
    public static bool TryParse(string? code, out WmsLocationCodeParts parts)
    {
        parts = new WmsLocationCodeParts(string.Empty, string.Empty, string.Empty, string.Empty);
        var text = (code ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return false;
        }

        var split = text.Split(Separator, 4).Select(part => part.Trim()).ToArray();
        if (split.Length != 4 || split.Any(part => part.Length == 0))
        {
            return false;
        }

        parts = new WmsLocationCodeParts(split[0], split[1], split[2], split[3]);
        return true;
    }
}

/// <summary>Eingabe des Fachgenerators (WR-34) mit den Vorgaben des Originals.</summary>
public sealed record RackBinPlan(
    int BinFrom = 1,
    int BinTo = 59,
    int LevelFrom = 0,
    int LevelTo = 10,
    int LevelStep = 10,
    decimal LengthCm = 120m,
    decimal WidthCm = 80m,
    decimal HeightCm = 180m);

/// <summary>Ergebnis des Fachgenerators: neue Namen (= Kürzel) in Reihenfolge und übersprungene.</summary>
public sealed record RackBinPlanResult(IReadOnlyList<string> NewBins, IReadOnlyList<string> Skipped);

/// <summary>Fachgenerator eines Regals (WR-34): Fächer <c>NN-EE</c> (zweistellig), Name = Kürzel.</summary>
public static class RackBinGenerator
{
    /// <summary>Höchstens so viele neue Fächer je Aufruf.</summary>
    public const int MaxBins = 2000;

    /// <summary>Grösste Nummer eines Fachs bzw. einer Ebene (zweistellig).</summary>
    public const int MaxNumber = 99;

    /// <summary>
    /// Plant die Fächer: je Fachnummer <c>BinFrom</c> bis <c>BinTo</c> und Ebene <c>LevelFrom</c> bis <c>LevelTo</c>
    /// in Schritten von <c>LevelStep</c>; vorhandene Namen werden übersprungen. Mehr als <see cref="MaxBins"/> neue
    /// Fächer: <see cref="WmsRuleNames.RackBinPlanTooLarge"/>.
    /// </summary>
    /// <param name="plan">Die Eingabe.</param>
    /// <param name="existing">Die Namen der nicht gelöschten Fächer im Regal (Vergleich nach dem Vergleicher der Menge).</param>
    public static RackBinPlanResult Plan(RackBinPlan plan, IReadOnlySet<string> existing)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(existing);
        if (plan.BinFrom < 0 || plan.BinTo > MaxNumber || plan.BinFrom > plan.BinTo
            || plan.LevelFrom < 0 || plan.LevelTo > MaxNumber || plan.LevelFrom > plan.LevelTo || plan.LevelStep < 1)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.RackBinPlanInvalid,
                "Fächer und Ebenen liegen zwischen 0 und 99 («von» ≤ «bis»), der Schritt der Ebenen ist mindestens 1.");
        }

        WmsValues.Measure(plan.LengthCm, "Länge");
        WmsValues.Measure(plan.WidthCm, "Breite");
        WmsValues.Measure(plan.HeightCm, "Höhe");

        var created = new List<string>();
        var skipped = new List<string>();
        for (var bin = plan.BinFrom; bin <= plan.BinTo; bin++)
        {
            for (var level = plan.LevelFrom; level <= plan.LevelTo; level += plan.LevelStep)
            {
                var name = string.Create(CultureInfo.InvariantCulture, $"{bin:D2}-{level:D2}");
                if (existing.Contains(name))
                {
                    skipped.Add(name);
                    continue;
                }

                created.Add(name);
                if (created.Count > MaxBins)
                {
                    throw new BusinessRuleViolationException(
                        WmsRuleNames.RackBinPlanTooLarge,
                        $"Höchstens {MaxBins} neue Fächer je Aufruf.");
                }
            }
        }

        return new RackBinPlanResult(created, skipped);
    }
}
