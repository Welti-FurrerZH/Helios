using FluentValidation;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Tablet.Application.Outbound;

// Befehle des Ausgangs (Entwurf 5.1 bis 5.4, 8.3; Paket X3). Aufrufer: die Maske «Export Stammdaten
// für Tablet» und die Tafel (Paket X5, über die Disposition), der Hintergrunddienst
// TabletOutboundWorker. Ohne Route, nur über ISender:
//
//   var result = await sender.Send(new TransferTaskNow(taskId), cancellationToken);   // «Transfer manuell»
//   var runId  = await sender.Send(new SendMasterData(TabletFileKinds.Users), cancellationToken);
//   var report = await sender.Send(new CompareOutboundFiles(TabletFileKinds.Order), cancellationToken);
//
// Hindateien werden nur über ITabletFolder geschrieben (im Probelauf nur in den Probeordner);
// Dateinamen entstehen nur aus eigenen Zahlen (CompanyFileKey, tablet.file_number_seq).

/// <summary>
/// Abendlauf eines Tages (5.1): Listen schreiben, alte Etappen automatisch schliessen, danach alle
/// markierten Etappen senden. Jeder Teil entsteht je Tag genau einmal; ein erneuter Aufruf am selben
/// Tag setzt fort, wo der Lauf steht (die Aufträge folgen, sobald die Listen abgeholt sind,
/// spätestens nach <c>MasterDataLeadMinutes</c>). Nur Systembenutzer (<c>tablet.transfer.run</c>).
/// </summary>
/// <param name="BusinessDate">Tag des Abendlaufs (Schweizer Zeit).</param>
/// <returns>Id des Laufs «Aufträge (Abend)», solange er noch nicht begonnen hat die des Laufs «Stammdaten».</returns>
public sealed record RunNightlyTransfer(DateOnly BusinessDate) : ICommand<Guid>;

/// <summary>«Transfer manuell» für eine Etappe (5.2, XR-02): dieselbe Auswahl wie der Abendlauf.</summary>
/// <param name="TaskId">Die Etappe.</param>
public sealed record TransferTaskNow(Guid TaskId) : ICommand<TaskTransferResultDto>;

/// <summary>Eine Stammdatenliste schreiben (5.3; Knöpfe «Mitarbeiter», «Fahrzeug», «Artikel»).</summary>
/// <param name="FileKind">2 Mitarbeiter, 3 Fahrzeuge, 4 Artikel (<see cref="TabletFileKinds"/>).</param>
/// <returns>Id des Laufs.</returns>
public sealed record SendMasterData(int FileKind) : ICommand<Guid>;

/// <summary>
/// Ein Schritt der Warteschlange (5.2 Wiederanlauf, 5.4): Abholung überwachen, erzeugte Dateien
/// schreiben (auch Aufträge, die auf eine Mitarbeiterliste warten, XR-06), Status 5 nachholen,
/// alte Inhalte leeren. Nur Systembenutzer.
/// </summary>
/// <returns>Zahl der Änderungen an Dateien und Etappen.</returns>
public sealed record ProcessOutboundQueue : ICommand<int>;

/// <summary>Eine Hindatei zurückziehen (5.4): löscht alle Namensformen im Ordner, Zustand 5.</summary>
/// <param name="FileId">Die Hindatei.</param>
public sealed record WithdrawOutboundFile(Guid FileId) : ICommand;

/// <summary>«Neu senden» (5.4): setzt den Übertragungsstatus 5 → 1 und sendet die Etappe wie <see cref="TransferTaskNow"/>.</summary>
/// <param name="TaskId">Die Etappe.</param>
public sealed record ResendTask(Guid TaskId) : ICommand<TaskTransferResultDto>;

/// <summary>
/// Zähler der Schlüssel einrichten (XR-16, Einführung 7.2 Schritt 3). Fahrzeug- und Artikelschlüssel
/// werden aus den Listen abgeleitet; die höchsten alten Schlüssel aus dem Altsystem (Erhebung 10.2
/// Punkt 5) gibt der Aufrufer mit, mindestens beim ersten Mal: Artikel ausser Liste und Zuteilungen
/// sind nur dort vollständig. Zähler werden nur angehoben, nie gesenkt.
/// </summary>
/// <param name="LegacyMaxima">Höchste alte Schlüssel je Art aus dem Altsystem; leer nur, wenn alle Zähler schon bestehen.</param>
public sealed record InitializeExternalKeys(ExternalKeyLegacyMaxima? LegacyMaxima = null) : ICommand<ExternalKeyCountersDto>;

/// <summary>
/// Vergleichslauf V1 bis V3 (7.3): die abgelegten Originaldateien aus <c>CompareFolder\Dispo2XOR</c>
/// gegen die Dateien, die Helios für dieselben Etappen bzw. Listen erzeugen würde. Verbucht und
/// schreibt nichts ausser dem Lauf. Der Bericht nennt nur Namen und Zahlen.
/// </summary>
/// <param name="FileKind">1 Auftrag (V1), 2 bis 4 Listen (V2); die Form (V3) wird immer geprüft.</param>
/// <param name="IncludeValues">Beispiele mit Werten beilegen (nur für die Anzeige in der Maske; nie in einen Bericht).</param>
public sealed record CompareOutboundFiles(int FileKind, bool IncludeValues = false) : ICommand<CompareReportDto>;

/// <summary>Ergebnis von «Transfer manuell» für die Tafel.</summary>
/// <param name="Sent"><c>true</c>, wenn die Datei im Ordner «Dispo2XOR» liegt (die Zelle wird P).</param>
/// <param name="ExternalOrderId">Kennung <c>ORDER_ID</c>, z. B. «300-00001-A1».</param>
/// <param name="Message">Text unter dem Knopf, z. B. «300-00001-A1 erfolgreich übermittelt!» oder der Grund.</param>
/// <param name="Rule">Regelname der Ablehnung (<c>tablet.transfer.*</c>) oder leer.</param>
public sealed record TaskTransferResultDto(bool Sent, string ExternalOrderId, string Message, string? Rule);

/// <summary>Stand der Zähler nach <see cref="InitializeExternalKeys"/>.</summary>
/// <param name="NextVehicle">Nächster Schlüssel eines neuen Fahrzeugs.</param>
/// <param name="NextAgencyVehicle">Nächster Schlüssel eines neuen Agenturfahrzeugs.</param>
/// <param name="NextItem">Nächster Schlüssel eines neuen Artikels.</param>
/// <param name="NextAssignment">Nächster Schlüssel einer neuen Zuteilung.</param>
/// <param name="Maxima">Die zugrunde gelegten höchsten alten Schlüssel.</param>
public sealed record ExternalKeyCountersDto(int NextVehicle, int NextAgencyVehicle, int NextItem, int NextAssignment, ExternalKeyLegacyMaxima Maxima);

/// <summary>Bericht eines Vergleichslaufs (7.3) ohne Werte (ausser <see cref="Samples"/> auf Wunsch).</summary>
/// <param name="RunId">Der Lauf (Art 6).</param>
/// <param name="FileKind">Art der verglichenen Dateien.</param>
/// <param name="FilesRead">Gelesene Originaldateien.</param>
/// <param name="FilesCompared">Verglichene Dateien.</param>
/// <param name="FilesEqual">Dateien ohne Abweichung (ohne Bytevergleich).</param>
/// <param name="FilesUnreadable">Nicht lesbare Originaldateien.</param>
/// <param name="FilesWithoutTask">Auftragsdateien mit mindestens einer nicht gefundenen Etappe.</param>
/// <param name="Attributes">Je Element und Attribut: gleich, fehlt, zusätzlich, anderer Wert.</param>
/// <param name="Form">Abweichungen der Form (V3) mit Zahl der Dateien.</param>
/// <param name="Files">Je Datei die Zahl der Abweichungen.</param>
/// <param name="Samples">Beispiele mit Werten; leer, ausser <c>IncludeValues</c> ist gesetzt.</param>
public sealed record CompareReportDto(
    Guid RunId,
    int FileKind,
    int FilesRead,
    int FilesCompared,
    int FilesEqual,
    int FilesUnreadable,
    int FilesWithoutTask,
    IReadOnlyList<CompareAttributeCountDto> Attributes,
    IReadOnlyList<CompareFormFindingDto> Form,
    IReadOnlyList<CompareFileDto> Files,
    IReadOnlyList<CompareValueSampleDto> Samples);

/// <summary>Zählung je Element und Attribut (bzw. Kindelement der Artikelliste).</summary>
/// <param name="Element">Element, z. B. <c>ORDER</c>.</param>
/// <param name="Name">Attribut; leer für ganze Elemente (fehlt bzw. zusätzlich).</param>
/// <param name="Equal">Gleich.</param>
/// <param name="Missing">Fehlt bei Helios.</param>
/// <param name="Extra">Zusätzlich bei Helios.</param>
/// <param name="Different">Anderer Wert.</param>
/// <param name="IsKnownDeviation">Bekannte, gewollte Abweichung (XF-01, XF-02, <c>ORDER_SUPPLEMENT</c>; 7.3).</param>
public sealed record CompareAttributeCountDto(string Element, string Name, int Equal, int Missing, int Extra, int Different, bool IsKnownDeviation);

/// <summary>Eine Abweichung der Form (V3), z. B. «Zeilenende»: Original «LF», Helios «CRLF».</summary>
public sealed record CompareFormFindingDto(string Check, string Original, string Helios, int Files);

/// <summary>Ergebnis je Originaldatei.</summary>
/// <param name="FileName">Name der Originaldatei.</param>
/// <param name="Elements">Zahl der <c>ORDER</c> / <c>USER</c> / <c>VEHICLE</c> / <c>Artikelstamm</c>.</param>
/// <param name="Differences">Zahl der Abweichungen.</param>
/// <param name="BytesEqual">Die Bytes sind gleich (strenger Vergleich).</param>
/// <param name="Problem">Grund, warum nicht oder nur teilweise verglichen wurde; leer sonst.</param>
public sealed record CompareFileDto(string FileName, int Elements, int Differences, bool BytesEqual, string? Problem);

/// <summary>Ein Beispiel mit Werten (nur für Benutzer mit <c>tablet.transfer.admin</c> in der Maske).</summary>
public sealed record CompareValueSampleDto(string FileName, string Path, string Name, string Kind, string? Original, string? Helios);

/// <summary>Name, Rechte und Sperre des Hintergrunddienstes <c>tablet-outbound</c> (Entwurf 5).</summary>
public static class TabletOutboundJob
{
    /// <summary>Name des Dienstes (Systembenutzer <c>system:tablet-outbound</c>).</summary>
    public const string Name = "tablet-outbound";

    /// <summary>Name der Sperre je Mandant: höchstens ein Schritt zugleich.</summary>
    public const string StepLockName = "tablet-outbound";

    /// <summary>
    /// Rechte des Systembenutzers: nur <c>tablet.transfer.run</c>. Die Zulieferungen aus Auftrag,
    /// Mitarbeiter und Artikel (Paket X2) nehmen dieses Recht an; die übrigen gebrauchten Abfragen
    /// verlangen nur die Anmeldung.
    /// </summary>
    public static IReadOnlyCollection<string> Permissions { get; } = [TabletPermissions.Run];
}

/// <summary>Regelnamen des Ausgangs, die <see cref="Domain.TabletRules"/> nicht kennt.</summary>
public static class TabletOutboundRules
{
    /// <summary>Die Datei ist schon abgeholt und kann nicht zurückgezogen werden.</summary>
    public const string PickedUp = "tablet.transfer.picked_up";

    /// <summary>Die Datei liegt nicht (mehr) im Ordner (zurückgezogen oder gescheitert).</summary>
    public const string NotInFolder = "tablet.transfer.not_in_folder";

    /// <summary>Die Datei ist gerade in Bearbeitung (XOR liest sie); später erneut versuchen.</summary>
    public const string FileInUse = "tablet.transfer.file_in_use";

    /// <summary>Das Schreiben in den Ordner ist gescheitert.</summary>
    public const string WriteFailed = "tablet.transfer.write_failed";

    /// <summary>Für die Einführung fehlen die höchsten alten Schlüssel (XR-16).</summary>
    public const string LegacyMaximaMissing = "tablet.keys.legacy_maxima_missing";

    /// <summary>Der Ordner der Vergleichsläufe ist nicht eingestellt oder nicht erreichbar (7.3).</summary>
    public const string CompareFolderMissing = "tablet.compare.folder_missing";

    /// <summary>Der Ordner «Dispo2XOR» fehlt oder ist nicht erreichbar: nichts geschrieben, Abholung nicht ausgewertet.</summary>
    public const string FolderUnreachable = "tablet.transfer.folder_unreachable";

    /// <summary>Die Kennung <c>ORDER_ID</c> gehört schon dem Stand einer anderen Etappe (z. B. einer gelöschten).</summary>
    public const string OrderIdTaken = "tablet.transfer.order_id_taken";

    /// <summary>Der Mandant ist nicht der in <c>Helios:Tablet:TenantId</c> eingestellte (oder keiner ist eingestellt).</summary>
    public const string OtherTenant = "tablet.transfer.other_tenant";
}

public sealed class RunNightlyTransferValidator : AbstractValidator<RunNightlyTransfer>
{
    public RunNightlyTransferValidator()
    {
        RuleFor(command => command.BusinessDate).NotEqual(default(DateOnly)).WithMessage("Der Tag des Abendlaufs fehlt.");
    }
}

public sealed class TransferTaskNowValidator : AbstractValidator<TransferTaskNow>
{
    public TransferTaskNowValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty().WithMessage("Die Etappe fehlt.");
    }
}

public sealed class ResendTaskValidator : AbstractValidator<ResendTask>
{
    public ResendTaskValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty().WithMessage("Die Etappe fehlt.");
    }
}

public sealed class SendMasterDataValidator : AbstractValidator<SendMasterData>
{
    public SendMasterDataValidator()
    {
        RuleFor(command => command.FileKind)
            .Must(TabletFileKinds.IsMasterData)
            .WithMessage("Bitte Mitarbeiter (2), Fahrzeuge (3) oder Artikel (4) wählen.");
    }
}

public sealed class WithdrawOutboundFileValidator : AbstractValidator<WithdrawOutboundFile>
{
    public WithdrawOutboundFileValidator()
    {
        RuleFor(command => command.FileId).NotEmpty().WithMessage("Die Datei fehlt.");
    }
}

public sealed class InitializeExternalKeysValidator : AbstractValidator<InitializeExternalKeys>
{
    public InitializeExternalKeysValidator()
    {
        RuleFor(command => command.LegacyMaxima)
            .Must(maxima => maxima is null
                || (maxima.MaxVehicle >= 0 && maxima.MaxAgencyVehicle >= 0 && maxima.MaxItem >= 0
                    && maxima.MaxNumericItemNumber >= 0 && maxima.MaxAssignment >= 0))
            .WithMessage("Die höchsten alten Schlüssel dürfen nicht negativ sein.");
    }
}

public sealed class CompareOutboundFilesValidator : AbstractValidator<CompareOutboundFiles>
{
    public CompareOutboundFilesValidator()
    {
        RuleFor(command => command.FileKind)
            .Must(TabletFileKinds.IsValid)
            .WithMessage("Bitte Auftrag (1), Mitarbeiter (2), Fahrzeuge (3) oder Artikel (4) wählen.");
    }
}
