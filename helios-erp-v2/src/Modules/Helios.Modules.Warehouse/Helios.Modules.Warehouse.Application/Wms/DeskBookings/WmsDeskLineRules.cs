using System.Globalization;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Prüfung einer Zeile der Handbuchung (WR-91, WR-92, WR-94; Entwurf «WMS-Kern» 4.11): alle Fehler je Zeile, nicht nur
/// der erste. Rein, ohne Datenzugriff. Im Original buchte die Maske Kundenartikel ohne Seriennummern und ohne Zustand
/// (F-WK-31) und nahm als Ziel auch Container und Liftvans an (<c>WCTX/Warehouse:263-279</c>).
/// </summary>
/// <remarks>
/// Liegt in der Anwendungsschicht statt in <c>W/Domain/Wms/Rules/</c>, weil <see cref="WmsDeskLineFacts"/> und
/// <see cref="WmsBookingIssue"/> Datensätze der Anwendungsschicht sind (die Domäne kennt sie nicht).
/// </remarks>
public static class WmsDeskLineRules
{
    /// <summary>Die Fehler der Zeile; leer = gültig.</summary>
    public static IReadOnlyList<WmsBookingIssue> Validate(WmsDeskLineFacts line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!Enum.IsDefined(line.Mode))
        {
            throw new ArgumentOutOfRangeException(nameof(line), line.Mode, "Unbekannter Unterreiter der Handbuchung.");
        }

        var issues = new List<WmsBookingIssue>();
        void Add(string rule, string message) => issues.Add(new WmsBookingIssue(line.LineNumber, rule, message, false));

        if (line.HasTask && line.Mode == BookingMode.Move)
        {
            Add(WmsDeskRuleNames.TaskNotAllowed, "Umlagern ist nicht auf einen Lagerauftrag buchbar.");
        }

        var serials = line.SerialNumbers ?? [];
        if (!line.ItemKnown || !line.ItemActive)
        {
            var client = string.IsNullOrWhiteSpace(line.ClientName) ? "Lagerkunden" : $"Lagerkunden {line.ClientName.Trim()}";
            Add(WmsDeskRuleNames.ItemUnavailable, $"{ItemLabel(line)} gehört nicht zum {client} oder ist nicht aktiv.");
        }
        else if (line.HasSerialNumbers)
        {
            CheckSerials(line, serials, Add);
        }
        else
        {
            if (serials.Count > 0)
            {
                Add(WmsDeskRuleNames.SerialsNotAllowed, $"{ItemLabel(line)} ist ein Mengenartikel: nur Menge, keine Seriennummern.");
            }

            if (!WarehouseValues.IsPositiveQuantity(line.Quantity))
            {
                Add(WmsDeskRuleNames.QuantityInvalid, "Die Menge muss grösser als 0 sein und höchstens zwei Nachkommastellen haben.");
            }
        }

        var needsSource = line.Mode is BookingMode.Remove or BookingMode.Move;
        var needsTarget = line.Mode is BookingMode.Store or BookingMode.Move;
        var sourceOk = !needsSource || CheckLocation(line.Source, WmsRuleNames.SourceRequired, "Quelle fehlt.", Add);
        var targetOk = !needsTarget || CheckLocation(line.Target, WmsDeskRuleNames.TargetRequired, "Ziel fehlt.", Add);
        if (line.Mode == BookingMode.Move && sourceOk && targetOk && line.Source!.LocationId == line.Target!.LocationId)
        {
            Add(WmsDeskRuleNames.SameLocation, "Quelle und Ziel sind dasselbe Fach.");
        }

        var description = (line.Description ?? string.Empty).Trim();
        if (description.Length == 0)
        {
            Add(WmsDeskRuleNames.DescriptionRequired, "Beschreibung fehlt.");
        }
        else if (description.Length > WmsDeskLimits.MaxDescriptionLength)
        {
            Add(WmsDeskRuleNames.DescriptionRequired, "Die Beschreibung hat höchstens 1'000 Zeichen.");
        }

        if (line.DuplicateOfLine is { } first)
        {
            Add(
                WmsDeskRuleNames.LineDuplicate,
                string.Create(CultureInfo.InvariantCulture, $"{ItemLabel(line)} und Fach {BinLabel(line)} stehen schon in Zeile {first}."));
        }

        return issues;
    }

    /// <summary>
    /// Seriennummern, die in mehreren Zeilen der Buchung stehen (WR-91): je weiteres Vorkommen ein Fehler an der späteren
    /// Zeile mit der Nummer der ersten. Doppel innerhalb derselben Zeile meldet <see cref="Validate"/>.
    /// </summary>
    /// <param name="lines">Zeilennummer und die Seriennummern der Zeile, wie erfasst (Leerzeichen am Rand zählen nicht).</param>
    public static IReadOnlyList<WmsBookingIssue> DuplicateSerials(IEnumerable<(int LineNumber, IReadOnlyList<string> Numbers)> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var firstLine = new Dictionary<string, int>(StringComparer.Ordinal);
        var issues = new List<WmsBookingIssue>();
        foreach (var (lineNumber, numbers) in lines)
        {
            foreach (var number in (numbers ?? []).Select(raw => SerialNumberText.Normalize(raw).Number).OfType<string>().Distinct(StringComparer.Ordinal))
            {
                if (!firstLine.TryAdd(number, lineNumber) && firstLine[number] != lineNumber)
                {
                    issues.Add(new WmsBookingIssue(
                        lineNumber,
                        WmsDeskRuleNames.SerialDuplicate,
                        string.Create(CultureInfo.InvariantCulture, $"Seriennummer {number} steht mehrfach in der Buchung (Zeile {firstLine[number]})."),
                        false));
                }
            }
        }

        return issues;
    }

    private static void CheckSerials(WmsDeskLineFacts line, IReadOnlyList<string> serials, Action<string, string> add)
    {
        if (serials.Count == 0)
        {
            add(WmsDeskRuleNames.SerialsRequired, $"{ItemLabel(line)} führt Seriennummern: Geben Sie die Seriennummern an.");
            return;
        }

        if (line.Quantity != serials.Count)
        {
            add(
                WmsDeskRuleNames.QuantityMismatch,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Menge {WarehouseValues.FormatQuantity(line.Quantity)} entspricht nicht der Anzahl der Seriennummern ({serials.Count})."));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in serials)
        {
            var (number, rule) = SerialNumberText.Normalize(raw);
            if (number is null)
            {
                var invalid = rule ?? WmsRuleNames.SerialNumberRequired;
                add(invalid, InvalidSerialMessage(raw, invalid));
                continue;
            }

            if (!seen.Add(number) && reported.Add(number))
            {
                add(
                    WmsDeskRuleNames.SerialDuplicate,
                    string.Create(CultureInfo.InvariantCulture, $"Seriennummer {number} steht mehrfach in der Buchung (Zeile {line.LineNumber})."));
            }
        }
    }

    // true = der Ort ist angegeben und brauchbar.
    private static bool CheckLocation(WmsDeskLocationFacts? location, string requiredRule, string requiredMessage, Action<string, string> add)
    {
        if (location is null)
        {
            add(requiredRule, requiredMessage);
            return false;
        }

        if (!location.IsBin || !location.IsStored || location.IsDeleted || !location.IsInWmsWarehouse)
        {
            add(WmsDeskRuleNames.LocationNotWms, $"{LocationLabel(location)} ist kein Fach eines WMS-Lagerhauses.");
            return false;
        }

        if (!location.IsInScope)
        {
            add(WmsDeskRuleNames.LocationOutOfScope, $"{LocationLabel(location)} liegt ausserhalb Ihres Bereichs.");
            return false;
        }

        return true;
    }

    /// <summary>Meldung zu einer Seriennummer in ungültiger Form (WR-20), mit der Nummer, wie erfasst (gekürzt).</summary>
    internal static string InvalidSerialMessage(string? raw, string rule)
    {
        var shown = (raw ?? string.Empty).Trim();
        if (shown.Length == 0)
        {
            return SerialNumberText.Message(rule);
        }

        if (shown.Length > 40)
        {
            shown = string.Concat(shown.AsSpan(0, 40), "…");
        }

        return $"Seriennummer «{shown}»: {SerialNumberText.Message(rule)}";
    }

    private static string ItemLabel(WmsDeskLineFacts line) =>
        string.IsNullOrWhiteSpace(line.ItemNumber) ? "Der Artikel" : $"Artikel {line.ItemNumber}";

    private static string LocationLabel(WmsDeskLocationFacts location) =>
        string.IsNullOrWhiteSpace(location.Code) ? "Der Ort" : location.Code;

    private static string BinLabel(WmsDeskLineFacts line) => line.Mode switch
    {
        BookingMode.Store => line.Target?.Code ?? string.Empty,
        BookingMode.Remove => line.Source?.Code ?? string.Empty,
        _ => $"{line.Source?.Code} → {line.Target?.Code}",
    };
}
