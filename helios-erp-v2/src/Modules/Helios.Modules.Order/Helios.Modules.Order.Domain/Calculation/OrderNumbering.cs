using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Domain.Calculation;

/// <summary>
/// Nummernkreis und Schreibweise der Auftragsnummer. Jeder Bereich hat einen Block von
/// 99'999 Nummern: Nummer = Bereichsnummer × 100'000 + laufende Nummer, z. B. Bereich 150,
/// laufende Nummer 123 → 15000123, geschrieben «150-00123». Reine Funktionen; den Zähler mit
/// Sperre führt <c>IOrderNumberAllocator</c> (Paket 1).
/// </summary>
/// <remarks>
/// Fundstelle: <c>docs/geschaeft/auftrag-entwurf.md</c>, Abschnitt 3.10, F-11, N-08; Vertrag V-06.
/// Original: <c>usp_ORDE_NO_GetOrderNo.sql:33-45</c> (Kreis), <c>udf_ORDE_FormatOrderNo.sql</c>
/// (Schreibweise, in 71 Prozeduren benutzt). Berichtigt:
/// <list type="bullet">
/// <item>F-11: Ist der Block erschöpft, lehnt <see cref="Next"/> bzw. <see cref="Compose"/> ab, statt
/// wie das Original ab laufender Nummer 100'000 in den Block des nächsten Bereichs zu laufen.</item>
/// <item>Schreibweise: Das Original setzt den Bindestrich immer nach der dritten Ziffer und ist damit
/// nur für dreistellige Bereichsnummern richtig (alle heutigen Bereiche haben drei Stellen);
/// <see cref="Format"/> trennt rechnerisch nach Bereich und laufender Nummer.</item>
/// </list>
/// </remarks>
public static class OrderNumbering
{
    /// <summary>Breite eines Blocks: Nummer = Bereichsnummer × 100'000 + laufende Nummer.</summary>
    public const int BlockSize = 100_000;

    /// <summary>Höchste laufende Nummer eines Blocks.</summary>
    public const int MaxSerial = BlockSize - 1;

    /// <summary>Grösste Bereichsnummer, deren ganzer Block noch in eine <c>int</c>-Nummer passt (21'473).</summary>
    public const int MaxDepartmentNumber = (int.MaxValue - MaxSerial) / BlockSize;

    /// <summary>Regelname, wenn ein Block keine freie Nummer mehr hat (F-11).</summary>
    public const string BlockExhaustedRule = "order.number.block_exhausted";

    /// <summary>Regelname, wenn die Bereichsnummer keinen Block ergibt (negativ oder zu gross).</summary>
    public const string DepartmentNumberOutOfRangeRule = "order.number.department_out_of_range";

    /// <summary>Stellen der laufenden Nummer in der Schreibweise (<see cref="Format"/>).</summary>
    private const string SerialFormat = "00000";

    /// <summary>
    /// Bildet die Auftragsnummer aus Bereichsnummer und laufender Nummer:
    /// <c>Bereichsnummer × 100'000 + laufende Nummer</c>. Bereiche mit gleicher Nummer teilen den Block.
    /// </summary>
    /// <param name="departmentNumber">Nummer des Bereichs (Altsystem <c>intDepNumber</c>), 0 bis <see cref="MaxDepartmentNumber"/>.</param>
    /// <param name="counter">Laufende Nummer im Block, ab 1.</param>
    /// <returns>Die Auftragsnummer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="counter"/> ist kleiner als 1.</exception>
    /// <exception cref="BusinessRuleViolationException"><paramref name="counter"/> über <see cref="MaxSerial"/> (Block erschöpft) oder Bereichsnummer ausserhalb.</exception>
    public static int Compose(int departmentNumber, int counter)
    {
        EnsureDepartmentNumber(departmentNumber);
        ArgumentOutOfRangeException.ThrowIfLessThan(counter, 1);
        if (counter > MaxSerial)
        {
            throw BlockExhausted(departmentNumber);
        }

        return (departmentNumber * BlockSize) + counter;
    }

    /// <summary>
    /// Der Block eines Bereichs: <c>[Nummer × 100'000 + 1, (Nummer + 1) × 100'000 − 1]</c> (Entwurf 3.10).
    /// </summary>
    /// <param name="departmentNumber">Nummer des Bereichs, 0 bis <see cref="MaxDepartmentNumber"/>.</param>
    /// <returns>Erste und letzte Nummer des Blocks.</returns>
    /// <exception cref="BusinessRuleViolationException">Bereichsnummer ausserhalb.</exception>
    public static (int First, int Last) Block(int departmentNumber)
    {
        EnsureDepartmentNumber(departmentNumber);
        var start = departmentNumber * BlockSize;
        return (start + 1, start + MaxSerial);
    }

    /// <summary>Ob eine Auftragsnummer im Block des Bereichs liegt.</summary>
    /// <param name="departmentNumber">Nummer des Bereichs.</param>
    /// <param name="orderNumber">Die Auftragsnummer.</param>
    /// <returns><c>true</c>, wenn die Nummer zwischen erster und letzter Nummer des Blocks liegt.</returns>
    public static bool IsInBlock(int departmentNumber, int orderNumber)
    {
        var (first, last) = Block(departmentNumber);
        return orderNumber >= first && orderNumber <= last;
    }

    /// <summary>
    /// Die nächste Auftragsnummer eines Bereichs (Entwurf 3.10, Vertrag V-06): das Grössere aus
    /// «letzte Nummer des Zählers + 1» und «höchste vorhandene Nummer im Block + 1», mindestens die
    /// erste Nummer des Blocks. Liegt sie nach der letzten Nummer des Blocks, wird abgelehnt (F-11).
    /// </summary>
    /// <param name="departmentNumber">Nummer des Bereichs.</param>
    /// <param name="lastNumber">Letzte vom Zähler vergebene Auftragsnummer (volle Nummer); 0, wenn der Zähler neu ist.</param>
    /// <param name="highestNumberInBlock">Höchste vorhandene Auftragsnummer im Block, auch gelöschter; 0, wenn keine.</param>
    /// <returns>Die neue Auftragsnummer.</returns>
    /// <exception cref="BusinessRuleViolationException">Der Block ist erschöpft oder die Bereichsnummer ausserhalb.</exception>
    public static int Next(int departmentNumber, int lastNumber, int highestNumberInBlock)
    {
        var (first, last) = Block(departmentNumber);
        var next = Math.Max(first, (long)Math.Max(lastNumber, highestNumberInBlock) + 1);
        if (next > last)
        {
            throw BlockExhausted(departmentNumber);
        }

        return (int)next;
    }

    /// <summary>
    /// Schreibweise der Auftragsnummer auf Papieren und in Listen: Bereichsnummer, Bindestrich,
    /// laufende Nummer fünfstellig, z. B. 15000123 → «150-00123». Für die heutigen dreistelligen
    /// Bereichsnummern gleich wie das Original (<c>udf_ORDE_FormatOrderNo</c>); ohne Nummer (0 oder
    /// kleiner) leer wie dort.
    /// </summary>
    /// <param name="orderNumber">Die Auftragsnummer.</param>
    /// <returns>Die Nummer in Schreibweise oder eine leere Zeichenkette.</returns>
    public static string Format(int orderNumber)
    {
        if (orderNumber <= 0)
        {
            return string.Empty;
        }

        var departmentNumber = orderNumber / BlockSize;
        var serial = orderNumber % BlockSize;
        return departmentNumber.ToString(CultureInfo.InvariantCulture)
            + "-"
            + serial.ToString(SerialFormat, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Liest eine Auftragsnummer in Schreibweise («150-00123», auch «150-123») oder als Zahl
    /// («15000123»), z. B. für die Suche. Leerraum am Rand wird ignoriert; Vorzeichen, Tausender-
    /// trennzeichen und weitere Zeichen gelten nicht.
    /// </summary>
    /// <param name="text">Die Eingabe.</param>
    /// <param name="orderNumber">Die gelesene Nummer, sonst 0.</param>
    /// <returns><c>true</c>, wenn die Eingabe eine Auftragsnummer über 0 ist.</returns>
    public static bool TryParse(string? text, out int orderNumber)
    {
        orderNumber = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim();
        var dash = value.IndexOf('-', StringComparison.Ordinal);
        if (dash < 0)
        {
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var plain) || plain <= 0)
            {
                return false;
            }

            orderNumber = plain;
            return true;
        }

        var departmentText = value[..dash];
        var serialText = value[(dash + 1)..];
        if (departmentText.Length == 0
            || serialText.Length is 0 or > 5
            || !int.TryParse(departmentText, NumberStyles.None, CultureInfo.InvariantCulture, out var departmentNumber)
            || departmentNumber > MaxDepartmentNumber
            || !int.TryParse(serialText, NumberStyles.None, CultureInfo.InvariantCulture, out var serial))
        {
            return false;
        }

        var number = (departmentNumber * BlockSize) + serial;
        if (number <= 0)
        {
            return false;
        }

        orderNumber = number;
        return true;
    }

    private static void EnsureDepartmentNumber(int departmentNumber)
    {
        if (departmentNumber is < 0 or > MaxDepartmentNumber)
        {
            throw new BusinessRuleViolationException(
                DepartmentNumberOutOfRangeRule,
                $"Die Nummer des Bereichs ({departmentNumber}) ergibt keinen Nummernblock für Aufträge; erlaubt sind 0 bis {MaxDepartmentNumber}.");
        }
    }

    private static BusinessRuleViolationException BlockExhausted(int departmentNumber)
    {
        var start = (long)departmentNumber * BlockSize;
        return new BusinessRuleViolationException(
            BlockExhaustedRule,
            $"Die Auftragsnummern des Bereichs {departmentNumber} sind aufgebraucht (Block {start + 1} bis {start + MaxSerial}). Bitte die Systemverwaltung benachrichtigen.");
    }
}
