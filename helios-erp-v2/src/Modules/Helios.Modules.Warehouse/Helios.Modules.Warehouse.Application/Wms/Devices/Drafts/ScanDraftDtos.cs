using Helios.Modules.Warehouse.Domain.Wms.Devices;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;

// Antworten der Routen api/v1/warehouse/wms/scanner/… (Entwurf «Scanner-App» 8.2, 6.6).

/// <summary>Eine Scanliste, wie die App sie zeigt.</summary>
/// <param name="Id">Liste.</param>
/// <param name="Function">Funktion.</param>
/// <param name="TaskId">Etappe (6, 7).</param>
/// <param name="Title">Titel der Seite (Funktion bzw. «Auftrag &lt;Nr&gt;-M&lt;Etappe&gt;»).</param>
/// <param name="ClientId">Lagerkunde («Hinzufügen» bzw. der des Auftrags).</param>
/// <param name="ClientName">Name des Lagerkunden.</param>
/// <param name="ItemId">Gewählter Kundenartikel («Hinzufügen»).</param>
/// <param name="ItemName">«Nummer Name» des gewählten Kundenartikels.</param>
/// <param name="TargetCode">Platzcode des zuletzt gescannten Fachs (WR-S25).</param>
/// <param name="Items">Artikel der Liste; bei Aufträgen auch die noch nicht gescannten Positionen.</param>
/// <param name="CanComplete">Abschluss möglich (mindestens eine Zeile; Platz, wo verlangt; WR-S25, WR-S37).</param>
/// <param name="UncommittedCount">Zeilen ohne Zwischenspeichern (WR-S37).</param>
/// <param name="UpdatedAt">Zuletzt geändert («Offene Liste vom …»).</param>
/// <param name="Version">Versionsmarke vor dieser Änderung.</param>
public sealed record ScanDraftDto(
    Guid Id,
    ScanFunction Function,
    Guid? TaskId,
    string Title,
    Guid? ClientId,
    string ClientName,
    Guid? ItemId,
    string ItemName,
    string TargetCode,
    IReadOnlyList<ScanDraftItemDto> Items,
    bool CanComplete,
    int UncommittedCount,
    DateTimeOffset UpdatedAt,
    uint Version);

/// <summary>Ein Artikel der Liste (Kopf der aufklappbaren Gruppe).</summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikel-Nr.</param>
/// <param name="ItemName">Bezeichnung.</param>
/// <param name="IsSerial">Serienartikel.</param>
/// <param name="Ordered">Soll der Etappe (nur Aufträge).</param>
/// <param name="Scanned">Ist (Summe der Mengen, WR-S32).</param>
/// <param name="State">Farbe (WR-S32, WR-S37); freie Funktionen: offen.</param>
/// <param name="LocationHints">Fächer mit Menge («Fach (Menge)»; nur Auftrag Auslagern, WR-S32).</param>
/// <param name="Dimensions">«B/L/H» (freie Funktionen, wie <c>MoveInModel.wlh</c>).</param>
/// <param name="Color">Farbe des Artikels (freie Funktionen).</param>
/// <param name="Material">Material (freie Funktionen).</param>
/// <param name="Lines">Gescannte Codes.</param>
public sealed record ScanDraftItemDto(
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    bool IsSerial,
    decimal? Ordered,
    decimal Scanned,
    OrderLineState State,
    IReadOnlyList<string> LocationHints,
    string Dimensions,
    string Color,
    string Material,
    IReadOnlyList<ScanDraftLineDto> Lines);

/// <summary>Ein gescannter Code.</summary>
/// <param name="Id">Zeile.</param>
/// <param name="Code">Code.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="TargetCode">Fach des Zwischenspeicherns (Auftrag Einlagern).</param>
/// <param name="IsCommitted">Zwischengespeichert.</param>
public sealed record ScanDraftLineDto(Guid Id, string Code, decimal Quantity, string TargetCode, bool IsCommitted)
{
    /// <summary>Gewähltes Quellfach eines Mengenartikels (Fachwahl am Gerät, W6b); leer ohne.</summary>
    public string SourceCode { get; init; } = string.Empty;
}

/// <summary>Antwort auf einen Scan mit dem neuen Stand der Liste.</summary>
public sealed record ScanResultDto(
    ScanVerdict Verdict,
    string? Rule,
    string Message,
    ScanConfirmation Confirmation,
    decimal? SuggestedQuantity,
    ScanDraftDto Draft)
{
    /// <summary>
    /// Fächer der Rückfrage «Aus welchem Fach?» (Regel <c>wms.scanner.source_choice</c>, Fachwahl am Gerät, W6b): je Fach
    /// Id, Platzcode und Bestand, jüngster Bestand zuerst, höchstens 200; sonst leer.
    /// </summary>
    public IReadOnlyList<ScanSourceDto> Sources { get; init; } = [];
}

/// <summary>Ein Fach mit Bestand des Kundenartikels für die Rückfrage «Aus welchem Fach?».</summary>
/// <param name="LocationId">Das Fach (geht als <c>sourceLocationId</c> mit dem Scan zurück).</param>
/// <param name="Code">Platzcode, sonst Pfad.</param>
/// <param name="Quantity">Bestand im Fach.</param>
public sealed record ScanSourceDto(Guid LocationId, string Code, decimal Quantity);

/// <summary>Ergebnis eines Abschlusses (WR-S27).</summary>
/// <param name="BookingId">Vorgangsschlüssel vom Gerät.</param>
/// <param name="Booked">Gebucht (die Liste ist gelöscht).</param>
/// <param name="AlreadyBooked">Wiederholung: das Ergebnis der ersten Buchung.</param>
/// <param name="MovementCount">Anzahl Lagerbewegungen.</param>
/// <param name="Created">Neu angelegte Seriennummern («Hinzufügen»).</param>
/// <param name="Issues">
/// <c>Booked = false</c>: abgewiesene Zeilen (nichts gebucht, die Liste bleibt); <c>Booked = true</c>: nur Warnungen
/// von Teil 1 zur gelungenen Buchung (z. B. «Seriennummer hat kein Fach»).
/// </param>
public sealed record ScanCompletionDto(
    Guid BookingId,
    bool Booked,
    bool AlreadyBooked,
    int MovementCount,
    int Created,
    IReadOnlyList<ScanIssueDto> Issues);

/// <summary>Meldung zu einer Zeile des Abschlusses (Regel und Text von Teil 1).</summary>
public sealed record ScanIssueDto(int LineNumber, string Code, string ItemNumber, string Rule, string Message);

/// <summary>Kontext der App nach der Anmeldung (Benutzer, Standort, Rechte, Umgebung, offene Listen).</summary>
/// <param name="DisplayName">Name des Benutzers.</param>
/// <param name="PersonnelNumber">Personal-Nr.</param>
/// <param name="OrderGroup">Standort (<c>wms_user_settings</c>, Teil 1).</param>
/// <param name="Permissions">Rechte am Gerät (<c>warehouse.wms.scanner.*</c>, <c>warehouse.wms.tracking.*</c>).</param>
/// <param name="EnvironmentLabel">Band der Umgebung (z. B. «Test»), leer in der Produktion.</param>
/// <param name="OpenDrafts">Offene Listen des Benutzers.</param>
public sealed record ScannerContextDto(
    string DisplayName,
    int? PersonnelNumber,
    string OrderGroup,
    IReadOnlyList<string> Permissions,
    string EnvironmentLabel,
    IReadOnlyList<ScanDraftSummaryDto> OpenDrafts);

/// <summary>Eine offene Liste in der Übersicht.</summary>
public sealed record ScanDraftSummaryDto(Guid Id, ScanFunction Function, Guid? TaskId, int LineCount, DateTimeOffset UpdatedAt);
