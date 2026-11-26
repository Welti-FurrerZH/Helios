using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Tablet.Application.Inbound;

// Eingang der Schnittstelle zum Tablet (Paket X4; Entwurf 5.5, 6.3, 7.3 V4 und V6). Der Dienst
// TabletInboundWorker (Infrastruktur) ruft je Mandant und Schritt, unter der Sperre «tablet-inbound»:
//
//   await sender.Send(new ReceiveReturnFiles(), ct);                         // 5.5 Schritte 1 bis 4
//   foreach (var id in await queue.ListPendingAsync(maxAttempts, take, ct))
//       if ((await sender.Send(new BookReturnMessage(id), ct)).IsFailed) break;   // 5.5 Schritte 5 bis 7
//
// Die Maske (Paket X5) ruft RetryReturnMessage («Erneut verbuchen») und CompareInboundFiles (V4); die
// Maske «Auftragsdetail rückmelden» und Paket X6 lesen GetTaskTabletReturn und GetTabletAttachment.
// Stunden, Kilometer, Liefermengen und Status schreibt das Modul nur über ITabletOrderWriter.

/// <summary>Feste Werte des Eingangs.</summary>
public static class TabletInboundRules
{
    /// <summary>Name des Hintergrunddienstes (Systembenutzer <c>system:tablet-inbound</c>).</summary>
    public const string JobName = "tablet-inbound";

    /// <summary>Name der Sperre je Mandant: Dienst und «Erneut verbuchen» laufen nie zugleich.</summary>
    public const string StepLockName = "tablet-inbound";

    /// <summary>Höchstzahl Rückdateien je Schritt.</summary>
    public const int MaxFilesPerStep = 200;

    /// <summary>Höchstzahl Verbuchungen je Schritt.</summary>
    public const int MaxBookingsPerStep = 100;

    /// <summary>Höchstzahl Dateien eines Vergleichslaufs (V4).</summary>
    public const int MaxCompareFiles = 500;

    /// <summary>Höchstzahl Einzelbefunde im Bericht eines Vergleichslaufs.</summary>
    public const int MaxCompareDetails = 2000;

    /// <summary>Grösste Menge einer Position (Spalte <c>numeric(12,3)</c>).</summary>
    public const decimal MaxQuantity = 999_999_999.999m;

    /// <summary>Unterordner der Rückdateien im Archiv und im Fehlerordner (5.5 Schritt 7).</summary>
    public const string ArchiveSubfolder = "XOR2Dispo";

    /// <summary>
    /// Recht für Rückmeldung und Anhänge einer Etappe (Entwurf 5.6, 6.3). Der Text ist derselbe wie
    /// <c>FeedbackPermissions.View</c> des Auftrags; das Modul Tablet verweist nicht auf den Auftrag.
    /// </summary>
    public const string FeedbackViewPermission = "order.feedback.view";

    /// <summary>Regel: Die Rückdatei ist bereits verbucht oder ersetzt.</summary>
    public const string ReturnNotRetryable = "tablet.return.not_retryable";

    /// <summary>Regel: Das Einlesen läuft gerade (Sperre besetzt).</summary>
    public const string ReturnBusy = "tablet.return.busy";

    /// <summary>Regel: Der Ordner «XOR2Dispo» ist nicht erreichbar.</summary>
    public const string FolderUnavailable = "tablet.return.folder_unavailable";

    /// <summary>Regel: Die Verbuchung im Auftrag ist ohne eigenen Regelnamen gescheitert.</summary>
    public const string ReturnBookingFailed = "tablet.return.booking_failed";

    /// <summary>Rechte des Systembenutzers: genau <c>tablet.transfer.run</c> (Entwurf 5).</summary>
    public static IReadOnlyCollection<string> JobPermissions { get; } = [TabletPermissions.Run];
}

/// <summary>5.5 Schritte 1 bis 4: neue Rückdateien lesen und aufnehmen; Rückgabe: Zahl der neuen.</summary>
public sealed record ReceiveReturnFiles : ICommand<int>;

/// <summary>5.5 Schritte 5 bis 7: eine aufgenommene Rückdatei verbuchen (Dienst).</summary>
/// <remarks>
/// Erfolg mit <see cref="ReturnBookingDto.Booked"/> = <c>false</c>, wenn die Rückdatei bereits
/// verbucht ist oder ein Fehler festgehalten wurde, ohne dass ein anderes Modul geschrieben hat
/// (Etappe unbekannt). Scheitert die Verbuchung im Auftrag, ist der Fehler festgehalten und das
/// Ergebnis ein Fehler: Der Aufrufer beendet dann den Schritt (der Scope wird verworfen).
/// </remarks>
public sealed record BookReturnMessage(Guid MessageId) : ICommand<ReturnBookingDto>;

/// <summary>«Erneut verbuchen» aus der Maske (5.5, XF-08); scheitert mit dem Grund, wenn nicht verbucht.</summary>
public sealed record RetryReturnMessage(Guid MessageId) : ICommand<ReturnBookingDto>;

/// <summary>Vergleich V4 (7.3): Rückdateien aus dem Vergleichsordner rechnen und mit dem Bestand vergleichen; verbucht wird nichts.</summary>
public sealed record CompareInboundFiles : ICommand<InboundCompareReportDto>;

/// <summary>Jüngste verbuchte Rückmeldung einer Etappe (6.3); <c>null</c> ohne.</summary>
public sealed record GetTaskTabletReturn(Guid TaskId) : IQuery<TaskTabletReturnDto?>;

/// <summary>Ein Anhang einer Etappe mit Inhalt (6.3).</summary>
public sealed record GetTabletAttachment(Guid AttachmentId) : IQuery<TabletAttachmentDto>;

/// <summary>Ergebnis einer Verbuchung.</summary>
/// <param name="MessageId">Die Rückdatei.</param>
/// <param name="ExternalOrderId">Kennung <c>ORDER_ID</c>.</param>
/// <param name="TaskId">Die Etappe; leer, solange sie nicht gefunden ist.</param>
/// <param name="State">Zustand der Rückdatei (<c>TabletInboundStates</c>).</param>
/// <param name="Attempts">Zahl der gescheiterten Versuche.</param>
/// <param name="Booked"><c>true</c>, wenn in diesem Aufruf verbucht wurde.</param>
/// <param name="Message">Meldung ohne Inhalte der Datei.</param>
/// <param name="Rule">Regelname des Grunds bzw. der ersten Warnung; leer ohne.</param>
/// <param name="Warnings">Regelnamen der Warnungen.</param>
/// <param name="ChangedRows">Geänderte Zeilen und Positionen im Auftrag.</param>
public sealed record ReturnBookingDto(
    Guid MessageId,
    string ExternalOrderId,
    Guid? TaskId,
    int State,
    int Attempts,
    bool Booked,
    string Message,
    string? Rule,
    IReadOnlyList<string> Warnings,
    int ChangedRows);

/// <summary>Rückmeldung einer Etappe vom Tablet (6.3) ohne Stunden; die Stunden stehen in der Rückmeldung des Auftrags.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="MessageId">Die jüngste verbuchte Rückdatei.</param>
/// <param name="ExternalOrderId">Kennung <c>ORDER_ID</c>.</param>
/// <param name="State">Zustand der Rückdatei (2 oder 3).</param>
/// <param name="ReceivedAt">Eingang (UTC).</param>
/// <param name="BookedAt">Verbuchung (UTC).</param>
/// <param name="SignerName">Unterzeichner.</param>
/// <param name="Signer2Name">Zweiter Unterzeichner.</param>
/// <param name="WorkStart">Arbeitsbeginn.</param>
/// <param name="WorkEnd">Arbeitsende.</param>
/// <param name="RiskAnalysis">Risikoanalyse; leer, wenn nicht geliefert.</param>
/// <param name="Warnings">Regelnamen der Warnungen.</param>
/// <param name="Texts">Texte der Rückdatei (Zusatzangaben, Rapporttext, Bemerkungen, Notizen).</param>
/// <param name="Attachments">Alle Anhänge der Etappe (Unterschriften und Dokumente), ohne Inhalt.</param>
/// <param name="ReturnCount">Zahl der verbuchten Rückdateien der Etappe (auch ersetzte).</param>
public sealed record TaskTabletReturnDto(
    Guid TaskId,
    Guid MessageId,
    string ExternalOrderId,
    int State,
    DateTime ReceivedAt,
    DateTime? BookedAt,
    string? SignerName,
    string? Signer2Name,
    TimeOnly? WorkStart,
    TimeOnly? WorkEnd,
    bool? RiskAnalysis,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<TabletReturnTextDto> Texts,
    IReadOnlyList<TabletAttachmentInfoDto> Attachments,
    int ReturnCount);

/// <summary>Ein Text der Rückdatei (<c>INFO</c> ohne Anhang, XR-31).</summary>
/// <param name="InfoType"><c>INFOTYPE_ID</c>.</param>
/// <param name="Label">Bezeichnung der Art, z. B. «Rapporttext».</param>
/// <param name="Question">Frage bzw. Text (<c>DESCRIPTION1</c>).</param>
/// <param name="Answer">Antwort (<c>DESCRIPTION2</c>); leer ohne.</param>
/// <param name="EmployeeNumber">Personalnummer bei Bemerkungen und Notizen.</param>
public sealed record TabletReturnTextDto(int InfoType, string Label, string Question, string? Answer, int? EmployeeNumber);

/// <summary>Ein Anhang ohne Inhalt.</summary>
/// <param name="AttachmentId">Der Anhang.</param>
/// <param name="Kind">1 Unterschrift, 2 zweite Unterschrift, 3 Dokument.</param>
/// <param name="FileName">Dateiname ohne Pfad.</param>
/// <param name="MediaType">Medientyp.</param>
/// <param name="SizeBytes">Grösse.</param>
/// <param name="IsFiled"><c>true</c>, wenn er in der Dokumentablage liegt (Paket X6).</param>
public sealed record TabletAttachmentInfoDto(Guid AttachmentId, int Kind, string FileName, string MediaType, int SizeBytes, bool IsFiled);

/// <summary>Ein Anhang mit Inhalt.</summary>
public sealed record TabletAttachmentDto(Guid AttachmentId, Guid TaskId, int Kind, string FileName, string MediaType, byte[] Content);

/// <summary>
/// Bericht des Vergleichs V4 (7.3): Zahlen je Feld und Befund, ohne Werte; die Einzelbefunde mit Werten
/// sieht nur, wer den Vergleich starten darf (<c>tablet.transfer.admin</c>).
/// </summary>
/// <param name="RunId">Der Lauf (Art 6).</param>
/// <param name="RunNumber">Lauf-Nr.</param>
/// <param name="Files">Gelesene Dateien.</param>
/// <param name="Compared">Verglichene Dateien (Etappe gefunden).</param>
/// <param name="Unreadable">Nicht lesbare Dateien.</param>
/// <param name="ForeignCompany">Dateien einer fremden Firma (XR-32).</param>
/// <param name="UnknownTask">Dateien, deren Etappe fehlt (XR-33).</param>
/// <param name="Failed">Dateien, deren Vergleich an einem Port scheiterte.</param>
/// <param name="Counts">Zahl je Feld und Befund.</param>
/// <param name="Differences">Einzelbefunde (ohne «gleich»), höchstens <see cref="TabletInboundRules.MaxCompareDetails"/>.</param>
/// <param name="DifferencesTruncated"><c>true</c>, wenn Einzelbefunde fehlen.</param>
/// <param name="RowValuesCompared"><c>true</c>, wenn Stunden, Kilometer und Pause verglichen wurden (Port <see cref="ITabletReportRowSource"/> angeschlossen).</param>
public sealed record InboundCompareReportDto(
    Guid RunId,
    int RunNumber,
    int Files,
    int Compared,
    int Unreadable,
    int ForeignCompany,
    int UnknownTask,
    int Failed,
    IReadOnlyList<InboundCompareCountDto> Counts,
    IReadOnlyList<InboundCompareDifferenceDto> Differences,
    bool DifferencesTruncated,
    bool RowValuesCompared);

/// <summary>Zahl der Befunde eines Felds.</summary>
/// <param name="Field">«Zeile», «Stunden», «Kilometer», «Pause», «Liefermenge», «Position».</param>
/// <param name="Finding">«gleich», «fehlt», «zusätzlich», «anderer Wert», «übersprungen (Regel)».</param>
/// <param name="Count">Anzahl.</param>
public sealed record InboundCompareCountDto(string Field, string Finding, int Count);

/// <summary>Ein Einzelbefund: «erwartet» ist, was Helios verbuchen würde, «Bestand» das übernommene.</summary>
public sealed record InboundCompareDifferenceDto(string FileName, string ExternalOrderId, string Field, string Finding, string? Expected, string? Actual);

/// <summary>Rückdateien, die auf die Verbuchung warten (Infrastruktur, Index <c>(tenant_id, state)</c>).</summary>
public interface ITabletInboundQueue
{
    /// <summary>
    /// Ids der Rückdateien im Zustand 1 sowie im Zustand 4 mit weniger als <paramref name="maxAttempts"/>
    /// Versuchen; zuerst Zustand 1, je nach Eingang; höchstens <paramref name="take"/>.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListPendingAsync(int maxAttempts, int take, CancellationToken cancellationToken);
}

/// <summary>
/// Trägt den Dateinamen eines Anhangs nach, sobald die Etappe bekannt ist (XR-30; Infrastruktur). Das
/// Einlesen legt Dokumente ohne Namen als «&lt;ORDER_ID&gt;-Anhang» an; die Verbuchung setzt den Namen mit
/// Kunde und Datum der Etappe. Gespeichert wird mit der Verbuchung (eine Transaktion).
/// </summary>
public interface ITabletAttachmentNames
{
    /// <summary>Setzt den Dateinamen (ohne Pfad, höchstens <see cref="Domain.Inbound.TabletAttachment.FileNameMaxLength"/> Zeichen).</summary>
    /// <param name="attachment">Der Anhang, verfolgt.</param>
    /// <param name="fileName">Der neue Name (<see cref="Domain.Returns.ReturnPlanner.DocumentFileName"/>).</param>
    void Rename(Domain.Inbound.TabletAttachment attachment, string fileName);
}

/// <summary>Werte einer bestehenden Ist-Zeile für den Vergleich V4 (Zulieferung <c>FindTabletTask</c> des Auftrags).</summary>
/// <param name="RowId">Die Zeile.</param>
/// <param name="AssignmentId">Zuteilung; leer ohne.</param>
/// <param name="ResourceKind">Art der Ressource.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="DateFrom">Datum.</param>
/// <param name="Hours">Stunden.</param>
/// <param name="Kilometres">Kilometer.</param>
/// <param name="BreakHours">Pause.</param>
/// <param name="Origin">Herkunft: 0 Übernahme, 1 Maske, 2 Schnittstelle.</param>
/// <param name="IsLocked">Verrechnet oder an den Lohn übertragen.</param>
public sealed record TabletReportRowValues(
    Guid RowId,
    Guid? AssignmentId,
    int ResourceKind,
    Guid ResourceId,
    DateOnly DateFrom,
    decimal Hours,
    decimal Kilometres,
    decimal BreakHours,
    int Origin,
    bool IsLocked);

/// <summary>
/// Port Tablet -&gt; Auftrag, nur für den Vergleich V4: Werte der Ist-Zeilen einer Etappe. Der Datensatz
/// <c>TabletStateReportRow</c> des Ports <c>ITabletOrderSource</c> trägt keine Stunden, Kilometer und
/// Pausen. Der Adapter im Host ruft <c>FindTabletTask</c> und bildet <c>ReportRows</c> ab. Ohne Adapter
/// vergleicht V4 nur Zeilen und Liefermengen.
/// </summary>
public interface ITabletReportRowSource
{
    /// <summary><c>true</c>, wenn ein Adapter angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Ist-Zeilen der Etappe mit Werten; leer ohne Etappe oder Rückmeldung.</summary>
    Task<Result<IReadOnlyList<TabletReportRowValues>>> ListAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: keine Werte.</summary>
public sealed class UnavailableTabletReportRowSource : ITabletReportRowSource
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "tablet_report_row_source";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<TabletReportRowValues>>> ListAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletReportRowValues>>([]));
}
