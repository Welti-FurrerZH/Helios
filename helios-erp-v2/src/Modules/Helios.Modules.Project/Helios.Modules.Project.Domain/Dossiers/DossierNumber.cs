using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Domain.Dossiers;

/// <summary>
/// Aufbau der Dossiernummer (Altsystem: <c>usp_PROJ_NO_GetProjectNo</c>, Zeilen 48 bis 70):
/// Ziffer 2, Jahr zweistellig, Monat zweistellig (beides aus dem Bestelldatum), Nummer der Sparte
/// zweistellig, Laufnummer dreistellig. Beispiel: Bestelldatum 14.11.2026, Sparte 4, dritte
/// Vergabe: 2261104003.
/// </summary>
/// <remarks>
/// <para>
/// Die ersten sieben Ziffern heissen hier «Nummernkreis» (<c>2JJMMSS</c>). Je Mandant und
/// Nummernkreis zählt <see cref="IDossierNumberAllocator"/> die Laufnummer hoch. Der Bereich steht
/// nicht in der Nummer: Sparten verschiedener Bereiche mit gleicher Nummer teilen sich den
/// Nummernkreis, wie im Original (dort wird der Parameter <c>@intCompDepID</c> nicht verwendet).
/// </para>
/// <para>
/// Das Original vergab <c>MAX + 1</c> ohne Sperre; die tausendste Nummer eines Kreises lief über
/// und traf eine schon vergebene (Entwurf F-01). Hier gibt es höchstens <see cref="MaxSerial"/>
/// Nummern je Kreis; danach lehnt <see cref="Compose"/> ab.
/// </para>
/// </remarks>
public static class DossierNumber
{
    /// <summary>Höchste Laufnummer eines Nummernkreises.</summary>
    public const int MaxSerial = 999;

    /// <summary>Höchste Nummer einer Sparte, die in die Dossiernummer passt (zwei Stellen).</summary>
    public const int MaxBranchNumber = 99;

    /// <summary>Regelname: Die Sparte trägt eine Nummer, die nicht zweistellig darstellbar ist.</summary>
    public const string BranchNumberOutOfRangeRule = "project.dossier.branch_number_out_of_range";

    /// <summary>Regelname: Alle Laufnummern des Nummernkreises sind vergeben.</summary>
    public const string NumberRangeExhaustedRule = "project.dossier.number_range_exhausted";

    /// <summary>Regelname: Ein Nummernkreis oder eine Laufnummer ist ungültig.</summary>
    public const string NumberInvalidRule = "project.dossier.number_invalid";

    private const long SerialFactor = 1_000;
    private const long LowestPrefix = 2_000_000;
    private const long HighestPrefix = 2_999_999;

    /// <summary>Der Nummernkreis <c>2JJMMSS</c> zu Bestelldatum und Nummer der Sparte.</summary>
    /// <param name="orderDate">Bestelldatum des Dossiers; Jahr und Monat gehen in die Nummer.</param>
    /// <param name="branchNumber">Nummer der Sparte (0 bis 99).</param>
    /// <exception cref="BusinessRuleViolationException">Die Nummer der Sparte liegt ausserhalb von 0 bis 99.</exception>
    public static long Prefix(DateOnly orderDate, int branchNumber)
    {
        if (branchNumber is < 0 or > MaxBranchNumber)
        {
            throw new BusinessRuleViolationException(
                BranchNumberOutOfRangeRule,
                $"Die Sparte trägt die Nummer {branchNumber.ToString(CultureInfo.InvariantCulture)}; in der Dossiernummer ist nur 0 bis {MaxBranchNumber} möglich.");
        }

        return LowestPrefix + (orderDate.Year % 100 * 10_000L) + (orderDate.Month * 100L) + branchNumber;
    }

    /// <summary>Die Dossiernummer aus Nummernkreis und Laufnummer.</summary>
    /// <exception cref="BusinessRuleViolationException">
    /// Der Nummernkreis ist ungültig, die Laufnummer kleiner als 1, oder sie liegt über
    /// <see cref="MaxSerial"/> (Regel <see cref="NumberRangeExhaustedRule"/>).
    /// </exception>
    public static long Compose(long prefix, int serial)
    {
        EnsurePrefix(prefix);
        if (serial > MaxSerial)
        {
            throw new BusinessRuleViolationException(
                NumberRangeExhaustedRule,
                $"Für diesen Monat und diese Sparte sind alle {MaxSerial} Dossiernummern vergeben (Nummernkreis {FormatPrefix(prefix)}). Bitte den Administrator verständigen.");
        }

        if (serial < 1)
        {
            throw new BusinessRuleViolationException(NumberInvalidRule, "Die Laufnummer eines Dossiers beginnt bei 1.");
        }

        return (prefix * SerialFactor) + serial;
    }

    /// <summary>
    /// Kleinste und grösste Nummer eines Nummernkreises, wie das Original sie sucht
    /// (<c>BETWEEN …000 AND …999</c>).
    /// </summary>
    public static (long From, long To) Range(long prefix)
    {
        EnsurePrefix(prefix);
        var from = prefix * SerialFactor;
        return (from, from + MaxSerial);
    }

    /// <summary>
    /// Darstellung mit Punkten für Listen und Druck, zum Beispiel <c>226.11.04.003</c> (Altsystem:
    /// <c>udf_PROJ_FormatProjectNo</c>, Zeilen 19 bis 33: bis fünf Stellen unverändert, sonst drei,
    /// zwei, zwei Ziffern und der Rest, je mit Punkt getrennt). 0 und negative Werte ergeben einen
    /// leeren Text. Abweichung A-137: Leere Teile fallen weg, eine sechs- oder siebenstellige Nummer
    /// endet ohne Punkt («202.63.03» statt «202.63.03.»), wie <c>formatDossierNumber</c> der
    /// Oberfläche und alle übrigen Ausgaben von Helios.
    /// </summary>
    public static string Format(long number)
    {
        if (number <= 0)
        {
            return string.Empty;
        }

        var digits = number.ToString(CultureInfo.InvariantCulture);
        if (digits.Length <= 5)
        {
            return digits;
        }

        return string.Join(
            '.',
            new[] { Part(digits, 0, 3), Part(digits, 3, 2), Part(digits, 5, 2), Part(digits, 7, digits.Length) }
                .Where(part => part.Length > 0));
    }

    /// <summary>Format für Ausgaben mit möglicherweise fehlender Nummer (Altdaten): ohne Nummer leer.</summary>
    public static string Format(long? number) => number is { } value ? Format(value) : string.Empty;

    private static void EnsurePrefix(long prefix)
    {
        if (prefix is < LowestPrefix or > HighestPrefix)
        {
            throw new BusinessRuleViolationException(NumberInvalidRule, "Der Nummernkreis einer Dossiernummer ist ungültig.");
        }
    }

    private static string FormatPrefix(long prefix)
    {
        var digits = prefix.ToString(CultureInfo.InvariantCulture);
        return string.Concat(Part(digits, 0, 3), ".", Part(digits, 3, 2), ".", Part(digits, 5, 2));
    }

    /// <summary>Wie <c>SUBSTRING</c> in T-SQL: ein Teil ausserhalb des Textes ist leer, kein Fehler.</summary>
    private static string Part(string value, int start, int length) =>
        start >= value.Length ? string.Empty : value.Substring(start, Math.Min(length, value.Length - start));
}

/// <summary>
/// Vergibt die Laufnummern der Dossiers des aktuellen Mandanten je Nummernkreis aus der
/// Zählertabelle <c>project.dossier_number_counters</c> (Geschäftskern-Vertrag 5, V-06).
/// </summary>
public interface IDossierNumberAllocator
{
    /// <summary>
    /// Die nächste Laufnummer im Nummernkreis <paramref name="prefix"/>: das Grössere aus «Zähler + 1»
    /// und «höchste vorhandene Laufnummer dieses Kreises + 1» (auch gelöschter und übernommener
    /// Dossiers). Jeder Aufruf liefert eine andere Zahl, auch bei gleichzeitigen Anlagen. Die
    /// Vergabe gilt sofort, ausserhalb der Speicherung des Befehls; scheitert das Speichern, bleibt
    /// die Nummer unbenutzt. Eine Zahl über <see cref="DossierNumber.MaxSerial"/> heisst: der Kreis
    /// ist voll (<see cref="DossierNumber.Compose"/> lehnt sie ab).
    /// </summary>
    Task<int> NextSerialAsync(long prefix, CancellationToken cancellationToken = default);
}
