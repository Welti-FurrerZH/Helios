using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Serials;

// Seriennummern des WMS (Entwurf «WMS-Kern» 3.6, 4.3, 6.6, 8.5; Paket WL): die Verträge für die Teile 2 bis 5 und die
// Datensätze der Abfragen. Die Verträge lesen ohne Verfolgung bzw. ändern verfolgte Entitäten und speichern nicht
// (GP 1.1); der Befehl des Aufrufers speichert einmal.

/// <summary>
/// Scan am Gerät und Lagerinformation (Kern 6.6; ersetzt Teil 3 <c>IWmsScanLookup</c>,
/// <c>IWmsDeviceCatalog.GetBinContentAsync</c> und Teil 5 <c>IWmsSerialLookup</c>). Liest ohne Verfolgung; Rechte prüft
/// der Aufrufer. Gesucht wird unter den nicht gelöschten Codes des WMS (Herkunft 2).
/// </summary>
public interface IWmsScanLookup
{
    /// <summary>Seriennummer oder Artikelcode (Art 2); <c>null</c> = unbekannt. Gibt es beide, gilt die Seriennummer.</summary>
    Task<WmsCodeInfo?> FindCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>Die Codes der Herkunft WMS zu den Ids (in Blöcken zu 500); unbekannte, gelöschte und solche des ERP fehlen.</summary>
    Task<IReadOnlyList<WmsCodeInfo>> FindManyAsync(IReadOnlyCollection<Guid> serialIds, CancellationToken cancellationToken);

    /// <summary>Platzcode «Lager-Geschoss-Regal-Fach» auflösen (WR-33); ohne eindeutiges Fach mit Regelname.</summary>
    Task<WmsBinRefDto> ResolveLocationCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>
    /// Zustandsregel je Buchungsart (WR-21, WR-42; Teil 3 WR-S24): ob der Code für die Buchung taugt, sonst Regel und
    /// Meldung mit der Ursache. Mit <paramref name="taskId"/> muss der Code zum Lagerkunden der Etappe gehören.
    /// </summary>
    Task<WmsCodeCheck> CheckForPurposeAsync(WmsBookingKind kind, WmsCodeInfo code, Guid? taskId, CancellationToken cancellationToken);

    /// <summary>
    /// Inhalt eines Orts: Kundenartikel mit Bestand und Seriennummern an Lager (Zustand 1, 2); <c>null</c>, wenn es den
    /// Ort nicht gibt oder er gelöscht ist.
    /// </summary>
    Task<WmsBinContentDto?> GetBinContentAsync(Guid locationId, string language, CancellationToken cancellationToken);

    /// <summary>Fachhinweise und Fachwahl am Gerät: die Fächer (Art Fach, nicht gelöscht, in einem Lagerhaus) mit Bestand des Kundenartikels, jüngster Bestand zuerst (höchstens 200).</summary>
    Task<IReadOnlyList<WmsItemLocationDto>> GetItemLocationsAsync(Guid itemId, CancellationToken cancellationToken);
}

/// <summary>Ein gelesener Code (Teil 3 6.1 und Teil 5 <c>WmsSerialInfo</c>, Kern 6.6).</summary>
/// <param name="SerialId">Zeile in <c>serial_numbers</c>.</param>
/// <param name="Code">Seriennummer bzw. Artikelcode.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung (Deutsch).</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="IsSerialItem">Seriennummer eines Stücks (<c>false</c> = Artikelcode eines Mengenartikels).</param>
/// <param name="State">Zustand (3.14); «an Lager» = 1, 2.</param>
/// <param name="LocationId">Fach (an Lager, WR-22).</param>
/// <param name="LocationCode">Platzcode des Fachs, sonst Pfad; leer ohne Fach.</param>
/// <param name="LastIssueTaskId">Etappe der letzten Auslagerung auf Auftrag (Zustand 3, Teil 5).</param>
public sealed record WmsCodeInfo(
    Guid SerialId,
    string Code,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    Guid ClientId,
    bool IsSerialItem,
    SerialState State,
    Guid? LocationId,
    string LocationCode,
    Guid? LastIssueTaskId)
{
    /// <summary>An Lager (Zustand 1 oder 2).</summary>
    public bool IsInStock => State is SerialState.InStock or SerialState.InStockReturned;
}

/// <summary>Ergebnis der Zustandsregel (Teil 3 <c>WmsCodeCheck</c>).</summary>
/// <param name="IsAllowed">Der Code taugt für die Buchung (auch mit Warnung).</param>
/// <param name="Rule">Regelname der Ablehnung bzw. der Warnung; leer ohne.</param>
/// <param name="Message">Meldung (deutsch); leer ohne.</param>
/// <param name="IsWarning">Erlaubt, aber mit Warnung (z. B. <c>wms.serial.was_disposed</c>).</param>
public sealed record WmsCodeCheck(bool IsAllowed, string? Rule, string Message, bool IsWarning);

/// <summary>Inhalt eines Orts.</summary>
/// <param name="LocationId">Der Ort.</param>
/// <param name="Code">Platzcode, sonst Pfad.</param>
/// <param name="Path">Pfad (R-L10).</param>
/// <param name="Items">Kundenartikel nach Artikelnummer.</param>
public sealed record WmsBinContentDto(Guid LocationId, string Code, string Path, IReadOnlyList<WmsBinItemDto> Items);

/// <summary>Ein Kundenartikel im Ort.</summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung in der Sprache.</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="HasSerialNumbers">Artikel mit Seriennummern.</param>
/// <param name="Quantity">Bestand am Ort (<c>stock_balances</c>).</param>
/// <param name="SerialCount">Seriennummern an Lager (Zustand 1, 2) am Ort.</param>
/// <param name="SerialNumbers">Die Nummern, nach Nummer (höchstens 5'000 je Ort).</param>
/// <param name="Card">Karte des Kundenartikels für das Gerät (Teil 3 6.1 <c>WmsBinItem.Item</c>): Masse über 0, Farbe, Material, Lagerkunde, Bild.</param>
public sealed record WmsBinItemDto(
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    Guid ClientId,
    bool HasSerialNumbers,
    decimal Quantity,
    int SerialCount,
    IReadOnlyList<string> SerialNumbers,
    WmsItemCard Card);

/// <summary>Ein Ort mit Bestand eines Kundenartikels (Fachhinweis).</summary>
/// <param name="LocationId">Der Ort.</param>
/// <param name="LocationCode">Platzcode, sonst Pfad.</param>
/// <param name="Quantity">Bestand.</param>
/// <param name="StockSince">«Bestand seit».</param>
public sealed record WmsItemLocationDto(Guid LocationId, string LocationCode, decimal Quantity, DateTimeOffset StockSince);

/// <summary>
/// Seriennummern für Masken, Etiketten und Lieferschein (Kern 6.6; ersetzt Teil 2 «Seriennummern, Etiketten,
/// <c>WmsSerialStates.Text</c>»). Zustandstexte nach <c>SerialStateRules.Text</c>.
/// </summary>
public interface IWmsSerialReader
{
    /// <summary>Die Seriennummern (Art 1) eines Kundenartikels, nach Nummer, geblättert (Seitengrösse 1 bis 500).</summary>
    Task<PagedResult<WmsSerialRowDto>> ListByItemAsync(Guid itemId, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>
    /// Seriennummern des WMS, die mit <paramref name="prefix"/> beginnen, im Sichtbereich der Lagerkunden des Benutzers,
    /// nach Nummer (höchstens <paramref name="take"/>, 1 bis 200).
    /// </summary>
    Task<IReadOnlyList<WmsSerialRowDto>> SearchAsync(string prefix, int take, CancellationToken cancellationToken);

    /// <summary>Seriennummern der Kundenartikel-Zeilen (höchstens 500 Zeilen, 5'000 Nummern), nach Zeile und Nummer.</summary>
    Task<IReadOnlyList<WmsSerialRowDto>> ListByLinesAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken);

    /// <summary>Daten der Seriennummer-Etiketten (Teil 2 WR-M60), nur Herkunft WMS; unbekannte und solche des ERP fehlen.</summary>
    Task<IReadOnlyList<WmsSerialLabelDto>> ListLabelsAsync(IReadOnlyCollection<Guid> serialIds, CancellationToken cancellationToken);

    /// <summary>Setzt das Druckkennzeichen (nur Herkunft WMS; verfolgt, speichert nicht); liefert die Zahl der geänderten Seriennummern.</summary>
    Task<int> MarkPrintedAsync(IReadOnlyCollection<Guid> serialIds, CancellationToken cancellationToken);
}

/// <summary>Eine Seriennummer in Listen.</summary>
/// <param name="Id">Zeile in <c>serial_numbers</c>.</param>
/// <param name="Origin">Herkunft (1 ERP, 2 WMS).</param>
/// <param name="Kind">Art (1 Seriennummer, 2 Artikelcode).</param>
/// <param name="Number">Nummer.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="ItemNumber">Artikelnummer (Kundenartikel; leer für Artikel des Moduls Artikel).</param>
/// <param name="ItemName">Bezeichnung.</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="State">Zustand.</param>
/// <param name="StateText">Zustand als Text («eingelagert», …).</param>
/// <param name="LocationId">Fach.</param>
/// <param name="LocationCode">Platzcode, sonst Pfad.</param>
/// <param name="OrderLineId">Kundenartikel-Zeile.</param>
/// <param name="OrderPositionId">Auftragsposition.</param>
/// <param name="IsPrinted">Etikett gedruckt.</param>
public sealed record WmsSerialRowDto(
    Guid Id,
    DataOrigin Origin,
    SerialKind Kind,
    string Number,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    Guid? ClientId,
    SerialState State,
    string StateText,
    Guid? LocationId,
    string LocationCode,
    Guid? OrderLineId,
    Guid? OrderPositionId,
    bool IsPrinted);

/// <summary>Daten eines Seriennummer-Etiketts (Teil 2 <c>WmsSerialLabel</c>).</summary>
/// <param name="SerialId">Die Seriennummer.</param>
/// <param name="SerialNumber">Nummer (QR-Code und Text).</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung.</param>
/// <param name="ClientAbbreviation">Kürzel des Lagerkunden.</param>
/// <param name="IsPrinted">Schon gedruckt.</param>
public sealed record WmsSerialLabelDto(
    Guid SerialId,
    string SerialNumber,
    string ItemNumber,
    string ItemName,
    string ClientAbbreviation,
    bool IsPrinted);
