using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Bookings;

/// <summary>
/// Regelnamen des Buchungsdienstes, die <see cref="WmsRuleNames"/> nicht kennt (Paket WB). Die übrigen
/// (<c>wms.serial.*</c>, <c>wms.source.required</c>, <c>wms.stock.insufficient</c>, …) stehen dort.
/// </summary>
public static class WmsBookingRuleNames
{
    /// <summary>Die Art bucht nicht über den Buchungsdienst (<see cref="WmsBookingKind.AlignStock"/>, WR-97).</summary>
    public const string KindNotSupported = "wms.booking.kind_not_supported";

    /// <summary>Eine Zeile ohne Seriennummer, Artikelcode und Kundenartikel (WR-42).</summary>
    public const string LineEmpty = "wms.line.empty";

    /// <summary>Dieselbe Seriennummer steht mehrfach im Vorgang.</summary>
    public const string SerialDuplicate = "wms.serial.duplicate";

    /// <summary>Ein Kundenartikel mit Seriennummern ohne Seriennummer (WR-23: Bestand nur über Seriennummern).</summary>
    public const string SerialRequired = "wms.serial.required";

    /// <summary>Der Artikelcode ist unbekannt (WR-24).</summary>
    public const string ItemCodeUnknown = "wms.item.code_unknown";

    /// <summary>Mehr als 200 Zeilen je Artikel und Fach an den Buchungsweg (<see cref="BookingLimits.MaxLines"/>).</summary>
    public const string TooManyStockLines = "wms.booking.too_many_lines";

    /// <summary>Umlagern in einem Schritt: Quelle und Ziel sind dasselbe Fach.</summary>
    public const string SameLocation = "wms.location.same";

    /// <summary>Hinweis des Buchungswegs (LB) ohne eigene Regel.</summary>
    public const string StockNotice = "wms.booking.stock_notice";

    /// <summary>Die Id des Vorgangs gehört schon zu einer Lagerbuchung ausserhalb des Buchungsdienstes.</summary>
    public const string BookingIdUsed = "wms.booking.id_used";
}

/// <summary>Texte und Reiter je Art (WR-45).</summary>
public static class WmsBookingTexts
{
    /// <summary>Text der Bewegung bzw. des Journals je Art; auf Auftrag mit «‹Nr›-M‹Etappe›».</summary>
    public static string For(WmsBookingKind kind, int orderNumber = 0, int taskNumber = 0) => kind switch
    {
        WmsBookingKind.Register => "Erfassung",
        WmsBookingKind.Store => "Einlagerung",
        WmsBookingKind.Dispose => "Entsorgung",
        WmsBookingKind.RelocateOut => "Umlagerung Ausgang",
        WmsBookingKind.RelocateIn => "Umlagerung Eingang",
        WmsBookingKind.IssueForOrder => $"Auslagerung auf Auftrag {BookingFormat.OrderTask(orderNumber, taskNumber)}".TrimEnd(),
        WmsBookingKind.ReceiveForOrder => $"Einlagerung auf Auftrag {BookingFormat.OrderTask(orderNumber, taskNumber)}".TrimEnd(),
        WmsBookingKind.Relocate => "Umlagerung",
        WmsBookingKind.AlignStock => "Angleichung an Bestand",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art der WMS-Buchung."),
    };

    /// <summary>Reiter an <see cref="IStockBookingService"/>; <c>null</c> = keine Lagerbuchung (Erfassen, Angleichen).</summary>
    public static BookingMode? ModeOf(WmsBookingKind kind) => kind switch
    {
        WmsBookingKind.Store or WmsBookingKind.RelocateIn or WmsBookingKind.ReceiveForOrder => BookingMode.Store,
        WmsBookingKind.Dispose or WmsBookingKind.RelocateOut or WmsBookingKind.IssueForOrder => BookingMode.Remove,
        WmsBookingKind.Relocate => BookingMode.Move,
        _ => null,
    };

    /// <summary>Bewegung im Seriennummer-Journal je Art (3.6).</summary>
    public static SerialMove MoveOf(WmsBookingKind kind) => kind switch
    {
        WmsBookingKind.Register => SerialMove.Captured,
        WmsBookingKind.Store or WmsBookingKind.RelocateIn or WmsBookingKind.ReceiveForOrder => SerialMove.Inbound,
        WmsBookingKind.Relocate => SerialMove.Relocation,
        _ => SerialMove.Outbound,
    };

    /// <summary>Die Art braucht eine Quelle (WR-43).</summary>
    public static bool NeedsSource(WmsBookingKind kind) => ModeOf(kind) is BookingMode.Remove or BookingMode.Move;

    /// <summary>Die Art braucht ein Ziel (WR-44).</summary>
    public static bool NeedsTarget(WmsBookingKind kind) => ModeOf(kind) is BookingMode.Store or BookingMode.Move;

    /// <summary>Die Art ist ein Abschluss auf Auftrag (WR-53, WR-54).</summary>
    public static bool IsOrderKind(WmsBookingKind kind) => kind is WmsBookingKind.IssueForOrder or WmsBookingKind.ReceiveForOrder;

    /// <summary>Menge als Text («3», «2.5»).</summary>
    public static string Quantity(decimal value) => WarehouseValues.FormatQuantity(value);

    /// <summary>Zeile «Zeile 3, Seriennummer A-1: » bzw. «Zeile 3: » für Meldungen.</summary>
    public static string Prefix(int lineNumber, string? serialNumber) =>
        string.IsNullOrEmpty(serialNumber)
            ? string.Create(CultureInfo.InvariantCulture, $"Zeile {lineNumber}: ")
            : string.Create(CultureInfo.InvariantCulture, $"Zeile {lineNumber}, Seriennummer {serialNumber}: ");
}

/// <summary>
/// Nummer eines neuen Artikelcodes (WR-24): Mengenartikel, die in Helios angelegt werden, haben keinen; der
/// Buchungsdienst legt ihn bei der ersten Buchung an, damit das Journal die Menge am Code führt (F-WK-09, WR-91, WR-96).
/// </summary>
public static class WmsItemCodeNumber
{
    /// <summary>Länge der Endung «-‹8 Zeichen der Id›».</summary>
    public const int SuffixLength = 9;

    /// <summary>Die Artikelnummer ohne Leerzeichen (WR-20), höchstens 200 Zeichen; ohne Nummer die Id des Artikels.</summary>
    public static string Of(string? itemNumber, Guid itemId)
    {
        var compact = string.Concat((itemNumber ?? string.Empty).Where(character => !char.IsWhiteSpace(character)));
        if (compact.Length == 0)
        {
            return itemId.ToString("N", CultureInfo.InvariantCulture);
        }

        return compact.Length > WmsBookingEngine.MaxCodeLength ? compact[..WmsBookingEngine.MaxCodeLength] : compact;
    }

    /// <summary>Die Nummer mit der Endung «-‹8 Zeichen der Id›», wenn die Nummer im WMS schon belegt ist.</summary>
    public static string WithSuffix(string number, Guid itemId)
    {
        ArgumentNullException.ThrowIfNull(number);
        var head = number.Length > WmsBookingEngine.MaxCodeLength - SuffixLength ? number[..(WmsBookingEngine.MaxCodeLength - SuffixLength)] : number;
        return string.Create(CultureInfo.InvariantCulture, $"{head}-{itemId.ToString("N", CultureInfo.InvariantCulture)[..8]}");
    }
}

/// <summary>Ein gebuchtes Stück bzw. eine Menge vor der Verdichtung.</summary>
/// <param name="InputLine">Zeile des Aufrufers.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="Quantity">Menge (1 je Seriennummer).</param>
/// <param name="SourceLocationId">Quellfach.</param>
/// <param name="TargetLocationId">Zielfach.</param>
/// <param name="Text">Text der Bewegung.</param>
public sealed record WmsStockPiece(int InputLine, Guid ItemId, decimal Quantity, Guid? SourceLocationId, Guid? TargetLocationId, string Text);

/// <summary>Eine verdichtete Zeile an den Buchungsweg mit den Zeilen des Aufrufers, aus denen sie stammt.</summary>
/// <param name="Line">Zeile an <see cref="IStockBookingService"/>.</param>
/// <param name="InputLines">Die Zeilen des Aufrufers, aufsteigend und ohne Doppel.</param>
public sealed record WmsCondensedLine(StockBookingLineInput Line, IReadOnlyList<int> InputLines);

/// <summary>
/// WR-45: je Artikel, Fach (beim Umlagern je Fachpaar) und Text eine Zeile an den Buchungsweg; Seriennummern gezählt,
/// Mengen summiert; ohne Auftrag, Etappe und Position (A-WK-04). Die Reihenfolge folgt dem ersten Stück; das
/// Original schrieb je Zeile die Id der letzten Schleife und verschluckte gleiche Paare (F-WK-08).
/// </summary>
public static class WmsStockLineCondenser
{
    /// <summary>Die verdichteten Zeilen, nummeriert ab 1.</summary>
    public static IReadOnlyList<WmsCondensedLine> Condense(IReadOnlyList<WmsStockPiece> pieces)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        var groups = new List<(WmsStockPiece First, decimal Quantity, SortedSet<int> Lines)>();
        var index = new Dictionary<(Guid Item, Guid? Source, Guid? Target, string Text), int>();
        foreach (var piece in pieces)
        {
            var key = (piece.ItemId, piece.SourceLocationId, piece.TargetLocationId, piece.Text);
            if (index.TryGetValue(key, out var at))
            {
                var group = groups[at];
                group.Lines.Add(piece.InputLine);
                groups[at] = (group.First, group.Quantity + piece.Quantity, group.Lines);
                continue;
            }

            index[key] = groups.Count;
            groups.Add((piece, piece.Quantity, new SortedSet<int> { piece.InputLine }));
        }

        return groups
            .Select((group, position) => new WmsCondensedLine(
                new StockBookingLineInput(
                    position + 1,
                    group.First.ItemId,
                    group.Quantity,
                    group.First.SourceLocationId,
                    group.First.TargetLocationId,
                    group.First.Text,
                    null,
                    null,
                    null),
                group.Lines.ToList()))
            .ToList();
    }
}

/// <summary>Gebuchte Zeile im Ergebnis des Vorgangs (<c>wms_bookings.result</c>), Grundlage des Belegs.</summary>
/// <param name="LineNumber">Zeile des Aufrufers.</param>
/// <param name="SerialNumber">Seriennummer.</param>
/// <param name="SerialNumberId">Id der Seriennummer.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="SourceLocationId">Quelle.</param>
/// <param name="TargetLocationId">Ziel.</param>
/// <param name="Text">Text der Bewegung.</param>
/// <param name="OrderLineId">Kundenartikel-Zeile.</param>
public sealed record WmsBookedLine(
    int LineNumber,
    string? SerialNumber,
    Guid? SerialNumberId,
    Guid ItemId,
    decimal Quantity,
    Guid? SourceLocationId,
    Guid? TargetLocationId,
    string Text,
    Guid? OrderLineId);

/// <summary>Inhalt der Spalte <c>wms_bookings.result</c> (<c>jsonb</c>): Ergebnis, Zeilen, Bewegungen (3.8).</summary>
/// <param name="SerialCount">Seriennummern.</param>
/// <param name="Quantity">Menge insgesamt.</param>
/// <param name="Issues">Warnungen.</param>
/// <param name="MovementIds">Bewegungen.</param>
/// <param name="Lines">Gebuchte Zeilen.</param>
/// <param name="StockBookingId">Die an den Buchungsweg gegebene Id (leer ohne Lagerbuchung).</param>
public sealed record WmsBookingRecord(
    int SerialCount,
    decimal Quantity,
    IReadOnlyList<WmsBookingIssue> Issues,
    IReadOnlyList<Guid> MovementIds,
    IReadOnlyList<WmsBookedLine> Lines,
    Guid? StockBookingId)
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Als JSON.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, _options);

    /// <summary>
    /// Liest das Ergebnis; <c>null</c>, wenn die Spalte leer ist oder ein anderes Format trägt (z. B. die Angleichung
    /// der Seriennummern an den Bestand, Art 9, WR-97). Fehlende Listen werden leer.
    /// </summary>
    public static WmsBookingRecord? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var record = JsonSerializer.Deserialize<WmsBookingRecord>(json, _options);
            return record is null
                ? null
                : record with
                {
                    Issues = record.Issues ?? [],
                    MovementIds = record.MovementIds ?? [],
                    Lines = record.Lines ?? [],
                };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Das gespeicherte Ergebnis als Antwort einer Wiederholung (WR-40).</summary>
    public WmsBookingResult ToRepeatedResult(Guid bookingId) =>
        new(bookingId, true, true, SerialCount, Quantity, Issues, MovementIds);
}
