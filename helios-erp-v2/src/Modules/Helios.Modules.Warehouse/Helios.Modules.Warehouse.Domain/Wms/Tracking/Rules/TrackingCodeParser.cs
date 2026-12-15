using System.Globalization;
using System.Text;

namespace Helios.Modules.Warehouse.Domain.Wms.Tracking.Rules;

/// <summary>
/// WR-T58: liest den Strichcode des Materialscheins «&lt;Auftrag&gt;-M&lt;Etappe&gt;» (Entwurf «Materialschein» MS-07).
/// </summary>
/// <remarks>
/// Die Auftragsnummer steht auf dem Schein in der Schreibweise «Bereich-laufende Nummer» (z. B. «150-00123», Modul
/// Auftrag <c>OrderNumbering.Format</c>, Original <c>udf_ORDE_FormatOrderNo</c>) oder als Zahl («15000123»); beides
/// ergibt dieselbe Nummer (Bereich × 100'000 + laufende Nummer). Leerzeichen werden übergangen, «m» gilt wie «M».
/// </remarks>
public static class TrackingCodeParser
{
    private const int BlockSize = 100_000;
    private const int MaxSerialDigits = 5;

    /// <summary>Liest Auftrags- und Etappennummer; <c>false</c>, wenn der Text kein solcher Code ist.</summary>
    /// <param name="code">Der gescannte oder eingegebene Code.</param>
    /// <param name="orderNumber">Die Auftragsnummer (grösser als 0).</param>
    /// <param name="taskNumber">Die Etappennummer (grösser als 0).</param>
    public static bool TryParse(string? code, out int orderNumber, out int taskNumber)
    {
        orderNumber = 0;
        taskNumber = 0;
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var value = WithoutWhiteSpace(code);
        var marker = value.LastIndexOf("-M", StringComparison.OrdinalIgnoreCase);
        if (marker <= 0)
        {
            return false;
        }

        if (!TryParsePositive(value[(marker + 2)..], out var task) || !TryParseOrderNumber(value[..marker], out var order))
        {
            return false;
        }

        orderNumber = order;
        taskNumber = task;
        return true;
    }

    private static bool TryParseOrderNumber(string text, out int orderNumber)
    {
        orderNumber = 0;
        var dash = text.IndexOf('-', StringComparison.Ordinal);
        if (dash < 0)
        {
            return TryParsePositive(text, out orderNumber);
        }

        var departmentText = text[..dash];
        var serialText = text[(dash + 1)..];
        if (departmentText.Length == 0
            || serialText.Length is 0 or > MaxSerialDigits
            || !int.TryParse(departmentText, NumberStyles.None, CultureInfo.InvariantCulture, out var department)
            || !int.TryParse(serialText, NumberStyles.None, CultureInfo.InvariantCulture, out var serial))
        {
            return false;
        }

        var number = ((long)department * BlockSize) + serial;
        if (number is <= 0 or > int.MaxValue)
        {
            return false;
        }

        orderNumber = (int)number;
        return true;
    }

    private static bool TryParsePositive(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;

    private static string WithoutWhiteSpace(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text.Where(character => !char.IsWhiteSpace(character)))
        {
            builder.Append(character);
        }

        return builder.ToString();
    }
}
