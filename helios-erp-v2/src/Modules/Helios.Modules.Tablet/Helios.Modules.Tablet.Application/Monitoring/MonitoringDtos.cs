namespace Helios.Modules.Tablet.Application.Monitoring;

// Lesemodelle der Maske «Export Stammdaten für Tablet» und des Dialogs «Transferstatus» (Entwurf 5.6,
// 8.4). Sie tragen nie Inhalte der Dateien, Unterschriften, Stunden oder Zugangsdaten; Zeitpunkte in
// UTC, die Oberfläche zeigt sie in Schweizer Zeit.

/// <summary>Ein Lauf (Reiter «Läufe»).</summary>
/// <param name="Id">Id des Laufs.</param>
/// <param name="RunNumber">Lauf-Nr. (Spalte «ID» des Dialogs «Transferstatus»).</param>
/// <param name="Kind">Art (<c>TabletRunKinds</c>).</param>
/// <param name="KindLabel">Bezeichnung der Art.</param>
/// <param name="Trigger">Auslöser (<c>TabletRunTriggers</c>).</param>
/// <param name="TriggerLabel">Bezeichnung des Auslösers.</param>
/// <param name="BusinessDate">Tag des Abendlaufs; leer bei anderen Läufen.</param>
/// <param name="State">Zustand (<c>TabletRunStates</c>).</param>
/// <param name="StateLabel">Bezeichnung des Zustands.</param>
/// <param name="StartedAt">Beginn (UTC).</param>
/// <param name="FinishedAt">Ende (UTC); leer, solange der Lauf läuft.</param>
/// <param name="RequestedByUserId">Auslösender Benutzer; leer beim Zeitplan.</param>
/// <param name="Remarks">Zusammenfassung ohne Inhalte.</param>
public sealed record TabletRunDto(
    Guid Id,
    int RunNumber,
    int Kind,
    string KindLabel,
    int Trigger,
    string TriggerLabel,
    DateOnly? BusinessDate,
    int State,
    string StateLabel,
    DateTime StartedAt,
    DateTime? FinishedAt,
    Guid? RequestedByUserId,
    string Remarks);

/// <summary>Ein Ereignis eines Laufs (Einzelheiten zu einem Lauf oder einer Hindatei).</summary>
/// <param name="Id">Id des Ereignisses.</param>
/// <param name="RunId">Der Lauf.</param>
/// <param name="OccurredAt">Zeitpunkt (UTC).</param>
/// <param name="Kind">Art (<c>TabletTransferEventKinds</c>).</param>
/// <param name="KindLabel">Bezeichnung der Art.</param>
/// <param name="TaskId">Die Etappe; leer bei Ereignissen einer Liste.</param>
/// <param name="ExternalOrderId">Kennung <c>ORDER_ID</c> («300-00001-A1»); leer bei Listen.</param>
/// <param name="Text">Bemerkung ohne Inhalte.</param>
/// <param name="Rule">Regelname des Grunds oder leer.</param>
/// <param name="RuleText">Deutscher Text zum Regelnamen oder leer.</param>
public sealed record TabletEventDto(
    Guid Id,
    Guid RunId,
    DateTime OccurredAt,
    int Kind,
    string KindLabel,
    Guid? TaskId,
    string ExternalOrderId,
    string Text,
    string? Rule,
    string RuleText);

/// <summary>Eine Hindatei ohne Inhalt (Reiter «Hindateien»).</summary>
/// <param name="Id">Id der Datei.</param>
/// <param name="RunId">Der Lauf, der sie erzeugt hat.</param>
/// <param name="RunNumber">Lauf-Nr.; leer, wenn der Lauf nicht mehr zu finden ist.</param>
/// <param name="FileKind">Art (<c>TabletFileKinds</c>).</param>
/// <param name="FileKindLabel">Bezeichnung der Art.</param>
/// <param name="FileNumber">Datei-Nr. (zweite Zahl im Namen).</param>
/// <param name="FileName">Dateiname.</param>
/// <param name="ElementCount">Zahl der <c>ORDER</c>, <c>USER</c>, <c>VEHICLE</c> bzw. <c>Artikelstamm</c>.</param>
/// <param name="SizeBytes">Grösse in Bytes.</param>
/// <param name="IsDryRun">Die Datei ging in den Probeordner.</param>
/// <param name="State">Zustand (<c>TabletOutboundFileStates</c>).</param>
/// <param name="StateLabel">Bezeichnung des Zustands.</param>
/// <param name="CreatedAt">Erzeugt (UTC).</param>
/// <param name="WrittenAt">Im Ordner seit (UTC).</param>
/// <param name="PickedUpAt">Abgeholt (UTC).</param>
/// <param name="LastSeenName">Zuletzt gesehene Namensform im Ordner.</param>
/// <param name="ErrorText">Fehler ohne Inhalte der Datei.</param>
/// <param name="CanWithdraw">«Zurückziehen» ist möglich (geschrieben oder hängt).</param>
public sealed record TabletOutboundFileDto(
    Guid Id,
    Guid RunId,
    int? RunNumber,
    int FileKind,
    string FileKindLabel,
    int FileNumber,
    string FileName,
    int ElementCount,
    int SizeBytes,
    bool IsDryRun,
    int State,
    string StateLabel,
    DateTime CreatedAt,
    DateTime? WrittenAt,
    DateTime? PickedUpAt,
    string? LastSeenName,
    string? ErrorText,
    bool CanWithdraw);

/// <summary>Eine Warnung oder ein Grund: Regelname und deutscher Text.</summary>
/// <param name="Rule">Regelname.</param>
/// <param name="Text">Deutscher Text.</param>
public sealed record TabletRuleDto(string Rule, string Text);

/// <summary>Eine Rückdatei ohne Positionen und Infos (Reiter «Rückmeldungen»).</summary>
/// <param name="Id">Id der Rückdatei.</param>
/// <param name="RunId">Der Lauf, der sie eingelesen hat.</param>
/// <param name="RunNumber">Lauf-Nr.; leer, wenn der Lauf nicht mehr zu finden ist.</param>
/// <param name="FileName">Dateiname im Ordner «XOR2Dispo».</param>
/// <param name="ExternalOrderId">Kennung <c>ORDER_ID</c>.</param>
/// <param name="TaskId">Die Etappe; leer, solange sie nicht gefunden ist.</param>
/// <param name="State">Zustand (<c>TabletInboundStates</c>).</param>
/// <param name="StateLabel">Bezeichnung des Zustands.</param>
/// <param name="Attempts">Gescheiterte Versuche.</param>
/// <param name="ReceivedAt">Eingang (UTC).</param>
/// <param name="BookedAt">Verbucht (UTC).</param>
/// <param name="Warnings">Warnungen der Verbuchung (Regelnamen mit Text).</param>
/// <param name="LastError">Letzter Fehler ohne Inhalte.</param>
/// <param name="CanRetry">«Erneut verbuchen» ist möglich (gelesen oder Fehler).</param>
public sealed record TabletReturnMessageDto(
    Guid Id,
    Guid RunId,
    int? RunNumber,
    string FileName,
    string ExternalOrderId,
    Guid? TaskId,
    int State,
    string StateLabel,
    int Attempts,
    DateTime ReceivedAt,
    DateTime? BookedAt,
    IReadOnlyList<TabletRuleDto> Warnings,
    string? LastError,
    bool CanRetry);

/// <summary>
/// Eine Zeile des Dialogs «Transferstatus» in der Tafel, in der Reihenfolge der Spalten des Originals
/// (ID, Auftrags-Nr., Datum, Bemerkung, Typ, Fehler; <c>xsp_MOBJ_GetLogAndError</c>). Der Adapter des
/// Hosts für <c>IMobileTransferLog</c> der Disposition übernimmt sie Feld für Feld.
/// </summary>
/// <param name="RunNumber">Lauf-Nr. (Spalte «ID»); 0, wenn der Lauf nicht mehr zu finden ist.</param>
/// <param name="OrderNumber">Kennung <c>ORDER_ID</c> («300-00001-A1»).</param>
/// <param name="OccurredAt">Zeitpunkt (UTC).</param>
/// <param name="Remarks">Bemerkung ohne Inhalte.</param>
/// <param name="Kind">Bezeichnung der Art («gesendet», «nicht gesendet», …).</param>
/// <param name="Error">Grund als Text; leer ohne Grund.</param>
public sealed record TaskTransferEventDto(int RunNumber, string OrderNumber, DateTime OccurredAt, string Remarks, string Kind, string Error);

/// <summary>Ein Ordner der Schnittstelle und ob er erreichbar ist.</summary>
/// <param name="Folder">Schlüssel des Ordners (<c>TabletFolderKind</c> als Text, z. B. «Outbound»).</param>
/// <param name="Label">Bezeichnung («Dispo2XOR», «XOR2Dispo», «Archiv» …).</param>
/// <param name="Configured">Der Ordner ist eingestellt.</param>
/// <param name="Reachable">Erreichbar; leer, wenn nicht geprüft (Schnittstelle aus oder Ordner nicht eingestellt).</param>
/// <param name="Path">Pfad, nur für Benutzer mit <c>tablet.transfer.admin</c>; sonst leer.</param>
public sealed record TabletFolderStatusDto(string Folder, string Label, bool Configured, bool? Reachable, string? Path);

/// <summary>
/// Schalter, Zeiten und Ordner der Schnittstelle (Route <c>GET settings</c>, 8.4). Pfade, Firmenschlüssel
/// und Adresse des Dokumentdienstes sehen nur Benutzer mit <c>tablet.transfer.admin</c>; Zugangsdaten
/// erscheinen nie, nur ob ein Dienstkonto gesetzt ist (nur Administratoren, ohne Namen).
/// </summary>
public sealed record TabletSettingsDto
{
    /// <summary>Hauptschalter.</summary>
    public required bool Enabled { get; init; }

    /// <summary>Richtung Hindateien.</summary>
    public required bool OutboundEnabled { get; init; }

    /// <summary>Richtung Rückdateien.</summary>
    public required bool InboundEnabled { get; init; }

    /// <summary>Probelauf: Hindateien gehen in den Probeordner, Rückdateien werden nicht verbucht.</summary>
    public required bool DryRun { get; init; }

    /// <summary>Hindateien werden geschrieben (Hauptschalter und Richtung).</summary>
    public required bool OutboundActive { get; init; }

    /// <summary>Rückdateien werden gelesen (Hauptschalter und Richtung).</summary>
    public required bool InboundActive { get; init; }

    /// <summary>Uhrzeit des Abendlaufs, Schweizer Zeit, «HH:mm».</summary>
    public required string NightlyTime { get; init; }

    /// <summary>Abstand zwischen Listen und Aufträgen in Minuten.</summary>
    public required int MasterDataLeadMinutes { get; init; }

    /// <summary>Takt des Einlesens in Sekunden.</summary>
    public required int InboundIntervalSeconds { get; init; }

    /// <summary>Ab wann eine Hindatei hängt, in Minuten.</summary>
    public required int StuckAfterMinutes { get; init; }

    /// <summary>Frist für «automatisch schliessen» in Monaten.</summary>
    public required int AutoCloseAfterMonths { get; init; }

    /// <summary>Etappe nach der Rückmeldung auf 30 heben (Reg. C-075: nein).</summary>
    public required bool RaiseStatusOnReturn { get; init; }

    /// <summary>Versuche je Rückdatei, dann Fehlerordner.</summary>
    public required int MaxInboundAttempts { get; init; }

    /// <summary>Tage, die der Inhalt geschriebener Hindateien gespeichert bleibt.</summary>
    public required int KeepContentDays { get; init; }

    /// <summary>Die Ordner mit Erreichbarkeit.</summary>
    public required IReadOnlyList<TabletFolderStatusDto> Folders { get; init; }

    /// <summary>Der Benutzer sieht die Angaben der Einführung (Pfade, Schlüssel).</summary>
    public required bool ShowsAdministration { get; init; }

    /// <summary>Erste Zahl im Dateinamen; nur für Administratoren.</summary>
    public string? CompanyFileKey { get; init; }

    /// <summary><c>comp_id</c> der Wurzel; nur für Administratoren.</summary>
    public uint? PortalCompanyId { get; init; }

    /// <summary>Ein Dienstkonto für die Ablage ist gesetzt (Reg. C-072); nur für Administratoren, ohne Namen.</summary>
    public bool? HasShareAccount { get; init; }

    /// <summary>Adresse für <c>ORDER_SUPPLEMENT</c>; nur für Administratoren.</summary>
    public string? DocumentBaseUrl { get; init; }
}
