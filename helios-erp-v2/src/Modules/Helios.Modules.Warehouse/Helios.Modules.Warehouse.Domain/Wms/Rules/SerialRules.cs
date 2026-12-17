using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.Wms.Rules;

/// <summary>Zustandsübergänge und Zustandstexte der Seriennummern (WR-21; Entwurf «WMS-Kern» 4.11, 3.14).</summary>
public static class SerialStateRules
{
    private static readonly IReadOnlyDictionary<string, string[]> Texts = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        // Reihenfolge: 0 erfasst, 1 und 2 eingelagert, 3 bei Kunde, 4 entsorgt, 5 wieder eingelagert, 6 verkauft, 7 Umlagerung.
        ["de"] = ["erfasst", "eingelagert", "eingelagert", "bei Kunde", "entsorgt", "wieder eingelagert", "verkauft", "Umlagerung"],
        ["fr"] = ["saisi", "en stock", "en stock", "chez le client", "éliminé", "réintégré", "vendu", "transfert"],
        ["it"] = ["registrato", "in magazzino", "in magazzino", "presso il cliente", "smaltito", "reimmagazzinato", "venduto", "trasferimento"],
        ["en"] = ["captured", "in stock", "in stock", "at customer", "disposed", "restocked", "sold", "relocation"],
    };

    /// <summary>
    /// Der Zustand nach einer Buchung (WR-21). <c>Next = null</c> heisst abgelehnt mit <c>Rule</c>; <c>Warn = true</c>
    /// heisst zulässig mit Warnung <c>Rule</c> («war entsorgt»). Aus Zustand 7 schliesst eine freie Einlagerung die
    /// Umlagerung ab (der Aufrufer erkennt es am bisherigen Zustand). Den Verkauf (3 → 6, nur ERP) bildet keine
    /// Buchungsart ab: <see cref="SerialNumber.Apply"/> prüft ihn selbst. Die Angleichung an den Bestand
    /// (<see cref="WmsBookingKind.AlignStock"/>) kennt nur 0 → 1 (neu erfasst) und 1, 2 → 4 (überzählig).
    /// </summary>
    /// <param name="current">Bisheriger Zustand.</param>
    /// <param name="kind">Art der Buchung.</param>
    public static (SerialState? Next, string? Rule, bool Warn) Next(SerialState current, WmsBookingKind kind) => kind switch
    {
        WmsBookingKind.Register => current == SerialState.Captured
            ? (SerialState.Captured, null, false)
            : (null, WmsRuleNames.SerialExists, false),
        WmsBookingKind.Store => current switch
        {
            SerialState.Captured or SerialState.Issued or SerialState.InTransit => (SerialState.InStock, null, false),
            SerialState.Disposed => (SerialState.InStock, WmsRuleNames.SerialWasDisposed, true),
            _ => Refused(),
        },
        WmsBookingKind.Dispose => current is SerialState.Captured or SerialState.InStock or SerialState.InStockReturned
            ? (SerialState.Disposed, null, false)
            : Refused(),
        WmsBookingKind.RelocateOut => InStock(current) ? (SerialState.InTransit, null, false) : Refused(),
        WmsBookingKind.RelocateIn => current == SerialState.InTransit ? (SerialState.InStock, null, false) : Refused(),
        WmsBookingKind.Relocate => InStock(current) ? (SerialState.InStock, null, false) : Refused(),
        WmsBookingKind.IssueForOrder => InStock(current) ? (SerialState.Issued, null, false) : Refused(),
        WmsBookingKind.ReceiveForOrder => current switch
        {
            SerialState.Captured or SerialState.Issued => (SerialState.InStockReturned, null, false),
            SerialState.Disposed => (SerialState.InStockReturned, WmsRuleNames.SerialWasDisposed, true),
            _ => Refused(),
        },

        // Angleichung an den Bestand (WR-97, C-097): neu erfasste Seriennummern an Lager, überzählige ausgebucht.
        WmsBookingKind.AlignStock => current switch
        {
            SerialState.Captured => (SerialState.InStock, null, false),
            SerialState.InStock or SerialState.InStockReturned => (SerialState.Disposed, null, false),
            _ => Refused(),
        },
        _ => Refused(),
    };

    /// <summary>Zustandstext für Teil 2 und 3 (6.6); unbekannte Sprache: Deutsch.</summary>
    public static string Text(SerialState state, string language)
    {
        var key = (language ?? string.Empty).Trim().ToLowerInvariant();
        var texts = Texts.TryGetValue(key, out var found) ? found : Texts[WmsValues.DefaultLanguage];
        var index = (int)state;
        return index >= 0 && index < texts.Length ? texts[index] : ((int)state).ToString(CultureInfo.InvariantCulture);
    }

    private static bool InStock(SerialState state) => state is SerialState.InStock or SerialState.InStockReturned;

    private static (SerialState? Next, string? Rule, bool Warn) Refused() => (null, WmsRuleNames.SerialState, false);
}

/// <summary>Form einer Seriennummer (WR-20, WR-91).</summary>
public static class SerialNumberText
{
    /// <summary>
    /// Leerzeichen am Rand fallen weg; innen, leer oder länger als 200 Zeichen abgelehnt
    /// (<see cref="WmsRuleNames.SerialNumberSpace"/>, <see cref="WmsRuleNames.SerialNumberRequired"/>,
    /// <see cref="WmsRuleNames.SerialNumberTooLong"/>).
    /// </summary>
    public static (string? Number, string? Rule) Normalize(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return (null, WmsRuleNames.SerialNumberRequired);
        }

        if (text.Any(char.IsWhiteSpace))
        {
            return (null, WmsRuleNames.SerialNumberSpace);
        }

        return text.Length > WmsValues.SerialNumberMaxLength
            ? (null, WmsRuleNames.SerialNumberTooLong)
            : (text, null);
    }

    /// <summary>Meldung zu einem Regelnamen von <see cref="Normalize"/>.</summary>
    public static string Message(string rule) => rule switch
    {
        WmsRuleNames.SerialNumberRequired => "Bitte eine Seriennummer eingeben.",
        WmsRuleNames.SerialNumberSpace => "Eine Seriennummer enthält keine Leerzeichen.",
        WmsRuleNames.SerialNumberTooLong => $"Eine Seriennummer hat höchstens {WmsValues.SerialNumberMaxLength} Zeichen.",
        _ => "Die Seriennummer ist ungültig.",
    };
}

/// <summary>Etikettennummern (WR-25): <c>&lt;Nummer des Lagerkunden, 8 Stellen&gt;-&lt;Zähler, 8 Stellen&gt;</c>.</summary>
public static class SerialLabelNumber
{
    /// <summary>Grösster Wert, der in acht Stellen passt.</summary>
    public const long MaxPart = 99_999_999;

    /// <summary>Formatiert eine Etikettennummer; ausserhalb 1 bis 99'999'999 <see cref="WmsRuleNames.SerialLabelOverflow"/>.</summary>
    public static string Format(int clientNumber, long counter)
    {
        if (clientNumber <= 0 || clientNumber > MaxPart || counter <= 0 || counter > MaxPart)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.SerialLabelOverflow,
                "Die Etikettennummer passt nicht in acht Stellen je Teil (Lagerkunde oder Zähler zu gross).");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{clientNumber:D8}-{counter:D8}");
    }
}

/// <summary>Schlüssel des WMS in <c>warehouse.warehouse_counters</c> (3.12; Gesamtplan 3.3).</summary>
public static class WmsCounterKeys
{
    /// <summary>Höchstens so viele Etikettennummern je Aufruf (WR-25).</summary>
    public const int MaxSerialLabels = 1000;

    /// <summary>Etikettennummern je Lagerkunde: <c>wms-serial-label:&lt;Nummer&gt;</c>.</summary>
    public static string SerialLabel(int clientNumber) =>
        clientNumber > 0
            ? string.Create(CultureInfo.InvariantCulture, $"wms-serial-label:{clientNumber}")
            : throw new ArgumentOutOfRangeException(nameof(clientNumber), clientNumber, "Der Zähler der Etiketten braucht die Nummer des Lagerkunden.");
}
