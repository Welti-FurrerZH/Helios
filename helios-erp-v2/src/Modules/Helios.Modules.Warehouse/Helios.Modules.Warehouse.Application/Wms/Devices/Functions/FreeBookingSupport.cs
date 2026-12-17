using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Functions;

/// <summary>Texte und Hilfen der freien Buchungen am Scanner (WR-S24, WR-S27, WR-S41 bis WR-S43).</summary>
internal static class FreeBookingSupport
{
    /// <summary>«Artikel bereits an Lager» (<c>MoveInViewModel.cs:163-306</c>).</summary>
    public const string AlreadyInStock = "Artikel bereits an Lager";

    /// <summary>«Dieser Artikel ist bereits ausgelagert» (<c>MoveOutViewModel.cs:186</c>).</summary>
    public const string AlreadyIssued = "Dieser Artikel ist bereits ausgelagert.";

    /// <summary>Nicht an Lager (erfasst, ohne Fach).</summary>
    public const string NotInStock = "Dieser Artikel ist nicht an Lager.";

    /// <summary>Entsorgt.</summary>
    public const string Disposed = "Dieser Artikel ist entsorgt.";

    /// <summary>Verkauft (ERP).</summary>
    public const string Sold = "Dieser Artikel ist verkauft.";

    /// <summary>Unterwegs zwischen Ausgang und Eingang einer Umlagerung.</summary>
    public const string InTransit = "Dieser Artikel ist in Umlagerung.";

    /// <summary>Umlagern Eingang: nur Codes in Umlagerung (WR-S43).</summary>
    public const string NotInTransit = "Dieser Artikel ist nicht in Umlagerung.";

    /// <summary>
    /// WR-S24: Meldung je Ursache, wenn die Zustandsregel von Teil 1 (<see cref="IWmsScanLookup.CheckForPurposeAsync"/>)
    /// den Code für die Buchung ablehnt. Heute fassten die Seiten die Ursachen zusammen («bereits an Lager» auch bei
    /// unbekannt, B-S02). Ohne eigene Meldung gilt die von Teil 1.
    /// </summary>
    public static string Refusal(WmsBookingKind kind, WmsCodeInfo code, WmsCodeCheck check)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(check);
        if (check.Rule == WmsRuleNames.SerialWrongClient)
        {
            return $"{code.Code} gehört einem anderen Lagerkunden.";
        }

        if (!code.IsSerialItem || check.Rule != WmsRuleNames.SerialState)
        {
            return check.Message;
        }

        var text = (kind, code.State) switch
        {
            (WmsBookingKind.Store, SerialState.InStock or SerialState.InStockReturned) => code.LocationCode.Length > 0
                ? $"{AlreadyInStock} (Fach {code.LocationCode})."
                : $"{AlreadyInStock}.",
            (WmsBookingKind.RelocateIn, not SerialState.InTransit) => NotInTransit,
            (_, SerialState.Issued) => AlreadyIssued,
            (_, SerialState.Disposed) => Disposed,
            (_, SerialState.Sold) => Sold,
            (WmsBookingKind.RelocateOut, SerialState.InTransit) => "Dieser Artikel ist bereits in Umlagerung.",
            (_, SerialState.InTransit) => InTransit,
            (_, SerialState.Captured) => NotInStock,
            _ => null,
        };
        return text is null ? check.Message : $"{code.Code}: {text}";
    }

    /// <summary>
    /// Vorgangsschlüssel je Lagerkunde einer Liste: der erste Lagerkunde bucht unter dem Schlüssel des Geräts (die
    /// Wiederholung findet ihn, WR-S27), jeder weitere unter einem daraus abgeleiteten Schlüssel (bitweise mit der Id
    /// des Lagerkunden verknüpft; derselbe Abschluss ergibt dieselben Schlüssel).
    /// </summary>
    public static Guid BookingIdFor(Guid bookingId, Guid clientId, int index)
    {
        if (index == 0)
        {
            return bookingId;
        }

        Span<byte> booking = stackalloc byte[16];
        Span<byte> client = stackalloc byte[16];
        bookingId.TryWriteBytes(booking);
        clientId.TryWriteBytes(client);
        for (var i = 0; i < booking.Length; i++)
        {
            booking[i] ^= client[i];
        }

        var derived = new Guid(booking);
        return derived == Guid.Empty || derived == bookingId ? Guid.CreateVersion7() : derived;
    }

    /// <summary>Meldung von Teil 1 als Zeile des Abschlusses; Zeile 0 nennt die ganze Buchung.</summary>
    public static ScanIssueDto ToIssue(ScanDraft draft, WmsBookingIssue issue, IReadOnlyDictionary<Guid, string>? itemNumbers)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(issue);
        var line = draft.Lines.FirstOrDefault(candidate => candidate.LineNumber == issue.LineNumber);
        var number = line is not null && itemNumbers is not null ? itemNumbers.GetValueOrDefault(line.ItemId, string.Empty) : string.Empty;
        return new ScanIssueDto(issue.LineNumber, line?.Code ?? string.Empty, number, issue.Rule, issue.Message);
    }

    /// <summary>Text einer Menge für Meldungen («12», «2.5»).</summary>
    public static string Quantity(decimal value) => ScanDraftViews.FormatQuantity(value);

    /// <summary>Kurzform eines Kundenartikels für Meldungen.</summary>
    public static string ItemText(WmsCodeInfo code) => $"{code.ItemNumber} {code.ItemName}".Trim();

    /// <summary>Sprache der Texte am Gerät.</summary>
    public static string Language => WmsValues.DefaultLanguage;
}
