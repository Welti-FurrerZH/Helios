using System.Globalization;
using System.Text.RegularExpressions;

namespace Helios.Modules.Tablet.Domain.Format;

/// <summary>
/// Kennung einer Etappe in den Dateien (<c>ORDER_ID</c>, Entwurf 4.4, XR-18): Auftragsnummer wie
/// <c>udf_ORDE_FormatOrderNo</c> (die ersten drei Ziffern, Bindestrich, der Rest), dann <c>-A</c> und
/// die Etappennummer, z. B. «300-00001-A1». XOR kennt die Aufträge unter dieser Kennung; sie bleibt
/// über die Ablösung gleich.
/// </summary>
public static partial class ExternalOrderId
{
    /// <summary>Höchstlänge der Kennung (Spalte <c>external_order_id</c>).</summary>
    public const int MaxLength = 30;

    /// <summary>Kleinste Auftragsnummer, die eine Kennung ergibt (vier Ziffern).</summary>
    public const int MinOrderNumber = 1000;

    /// <summary>Grösste Etappennummer (drei Ziffern).</summary>
    public const int MaxTaskNumber = 999;

    /// <summary>Bildet die Kennung, z. B. «300-00001-A1».</summary>
    /// <param name="orderNumber">Auftragsnummer (<c>OrderEntry.Number</c>), mindestens 1000.</param>
    /// <param name="taskNumber">Etappennummer, 1 bis 999.</param>
    /// <exception cref="ArgumentOutOfRangeException">Eine Nummer liegt ausserhalb.</exception>
    public static string Format(int orderNumber, int taskNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(orderNumber, MinOrderNumber);
        ArgumentOutOfRangeException.ThrowIfLessThan(taskNumber, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(taskNumber, MaxTaskNumber);

        var digits = orderNumber.ToString(CultureInfo.InvariantCulture);
        return string.Concat(digits.AsSpan(0, 3), "-", digits.AsSpan(3), "-A" + taskNumber.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Liest eine Kennung nach dem Muster <c>^\d{3}-\d{1,7}-A\d{1,3}$</c>: Auftragsnummer = Ziffern vor
    /// <c>-A</c> ohne Bindestrich, Etappennummer = Ziffern danach. Das Original schnitt am ersten
    /// Buchstaben <c>A</c> (XR-18); hier gilt nur die ganze Form.
    /// </summary>
    /// <param name="value">Die Kennung aus der Datei.</param>
    /// <param name="orderNumber">Auftragsnummer bei Erfolg, sonst 0.</param>
    /// <param name="taskNumber">Etappennummer bei Erfolg, sonst 0.</param>
    /// <returns><c>true</c>, wenn die Kennung gültig ist.</returns>
    public static bool TryParse(string? value, out int orderNumber, out int taskNumber)
    {
        orderNumber = 0;
        taskNumber = 0;
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength)
        {
            return false;
        }

        var match = Pattern().Match(value);
        if (!match.Success)
        {
            return false;
        }

        var digits = string.Concat(match.Groups["head"].Value, match.Groups["serial"].Value);
        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var order) || order < MinOrderNumber)
        {
            return false;
        }

        if (!int.TryParse(match.Groups["task"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var task) || task < 1)
        {
            return false;
        }

        orderNumber = order;
        taskNumber = task;
        return true;
    }

    [GeneratedRegex(@"^(?<head>[0-9]{3})-(?<serial>[0-9]{1,7})-A(?<task>[0-9]{1,3})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
