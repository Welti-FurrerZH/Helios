using Helios.Modules.Disposition.Domain.Rules;

namespace Helios.Modules.Disposition.Application.AgencyOrders;

// Datensätze der Maske «Agentur Bestellung» (Entwurf Disposition 2.5, 5.5 und 8.5).

/// <summary>
/// Zeile der Liste links: eine Agentur mit Ressourcen auf disponierten Etappen des Tages oder mit
/// gespeicherter Bestellung (R-40).
/// </summary>
/// <param name="Id">Die gespeicherte Bestellung; leer, solange keine gespeichert ist.</param>
/// <param name="AgencyId">Die Agentur.</param>
/// <param name="AgencyName">Name der Agentur.</param>
/// <param name="SendTime">Versandzeit der Agentur als <c>HH:mm</c>; nur Anzeige (R-45).</param>
/// <param name="Status">1 bereit, 54 gesendet, 9 Fehler.</param>
/// <param name="SendNote">Versandvermerk; ohne gespeicherten Vermerk «noch nicht gesendet».</param>
/// <param name="CanReceiveOrders">Die Agentur hat einen Empfänger für Bestellungen (R-44).</param>
/// <param name="Version">Versionsmarke der gespeicherten Bestellung; leer ohne.</param>
/// <param name="ResourceCount">Anzahl der Agentur-Ressourcen auf disponierten Etappen des Tages (0: nur noch die gespeicherte Bestellung).</param>
public sealed record AgencyOrderRowDto(
    Guid? Id,
    Guid AgencyId,
    string AgencyName,
    string? SendTime,
    int Status,
    string SendNote,
    bool CanReceiveOrders,
    uint? Version,
    int ResourceCount);

/// <summary>Eine bestellte Ressource im Bereich «Ressourcen» (Original <c>usp_ORDE_GetTempResourceForTempGroup</c>).</summary>
/// <param name="Number">«Mitarbeiter Nr.» bzw. Fahrzeugnummer.</param>
/// <param name="Name">Name der Ressource.</param>
/// <param name="TimeFrom">«Zeit»: Beginn ab Depot; leer ohne Zeit.</param>
/// <param name="Duration">«Dauer» als <c>HH:mm</c>; leer ohne Zeiten.</param>
/// <param name="DossierNumber">Dossier-Nr. in der Schreibweise der Oberfläche; leer ohne Dossier.</param>
/// <param name="OrderLabel">«Auftrag»: Nr.-A-Etappe.</param>
/// <param name="Remarks">Bemerkung der Zuteilung.</param>
/// <param name="ResourceKind">3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="AssignmentId">Die Zuteilung (Schlüssel der Zeile).</param>
/// <param name="OrderId">Der Auftrag (für den Sprung in die Maske «Auftrag»).</param>
/// <param name="TaskId">Die Etappe.</param>
public sealed record AgencyOrderResourceDto(
    int Number,
    string Name,
    TimeOnly? TimeFrom,
    string Duration,
    string DossierNumber,
    string OrderLabel,
    string Remarks,
    int ResourceKind,
    Guid AssignmentId,
    Guid OrderId,
    Guid TaskId);

/// <summary>Ein Arbeitspapier im Bereich «Arbeitspapiere»: je Etappe der Bestellung eine Zeile.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="Label">«Auftrag»: Nr.-A-Etappe.</param>
/// <param name="IsIncluded">«mitsenden»: Auftragsschein und Lieferschein liegen der Mail bei.</param>
public sealed record AgencyOrderPaperDto(Guid TaskId, Guid OrderId, string Label, bool IsIncluded);

/// <summary>Die rechte Seite der Maske zur gewählten Agentur.</summary>
/// <param name="Id">Die gespeicherte Bestellung; leer, solange keine gespeichert ist.</param>
/// <param name="AgencyId">Die Agentur.</param>
/// <param name="AgencyName">Name der Agentur.</param>
/// <param name="Date">Der Tag.</param>
/// <param name="DepartmentId">Der Dispositionsbereich.</param>
/// <param name="Status">1 bereit, 54 gesendet, 9 Fehler.</param>
/// <param name="SendNote">Versandvermerk; ohne gespeicherten Vermerk «noch nicht gesendet».</param>
/// <param name="CanReceiveOrders">Die Agentur hat einen Empfänger für Bestellungen.</param>
/// <param name="Version">Versionsmarke der gespeicherten Bestellung; leer ohne.</param>
/// <param name="Remarks">«Bemerkungen» (formatierter Text).</param>
/// <param name="Resources">Die bestellten Ressourcen.</param>
/// <param name="Papers">Die Arbeitspapiere, je Etappe eines.</param>
public sealed record AgencyOrderDetailDto(
    Guid? Id,
    Guid AgencyId,
    string AgencyName,
    DateOnly Date,
    Guid DepartmentId,
    int Status,
    string SendNote,
    bool CanReceiveOrders,
    uint? Version,
    string Remarks,
    IReadOnlyList<AgencyOrderResourceDto> Resources,
    IReadOnlyList<AgencyOrderPaperDto> Papers);

/// <summary>Das Bestell-PDF (R-41).</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="FileName">Dateiname <c>Agenturbestellung-&lt;Agentur&gt;-&lt;Datum&gt;.pdf</c>.</param>
/// <param name="PageCount">Anzahl Seiten.</param>
public sealed record AgencyOrderPdf(byte[] Content, string FileName, int PageCount)
{
    /// <summary>Hinweise: was nicht angeschlossen war oder fehlte.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Ergebnis von «E-Mail senden».</summary>
/// <param name="Id">Die Bestellung.</param>
/// <param name="Status">54 gesendet oder 9 Fehler.</param>
/// <param name="SendNote">Versandvermerk: «Versendet am …» oder «Fehler: …».</param>
/// <param name="Warnings">Hinweise, z. B. fehlende Arbeitspapiere.</param>
public sealed record AgencyOrderSent(Guid Id, int Status, string SendNote, IReadOnlyList<string> Warnings)
{
    /// <summary>Die Mail ist hinausgegangen.</summary>
    public bool IsSent => Status == AgencyOrderRules.Sent;
}
