using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;

namespace Helios.Modules.Tablet.Application.Monitoring;

/// <summary>
/// Bezeichnungen für die Maske «Export Stammdaten für Tablet» und den Dialog «Transferstatus» (Entwurf
/// 5.6, 8.4). Texte ohne Inhalte der Dateien; Regelnamen erhalten einen deutschen Text, unbekannte
/// Namen bleiben, wie sie sind.
/// </summary>
public static class TabletLabels
{
    private static readonly char[] RuleSeparators = [',', ';'];

    private static readonly Dictionary<string, string> RuleTexts = new(StringComparer.Ordinal)
    {
        [TabletRules.TransferDisabled] = "Die Schnittstelle zum Tablet ist ausgeschaltet.",
        [TabletRules.TransferNotMarked] = "Die Etappe ist nicht zur Übertragung markiert.",
        [TabletRules.TransferNotScheduled] = "Die Etappe ist nicht übertragbar (Status, Tafel, Zuteilungen oder Dossier).",
        [TabletRules.TransferNoLeader] = "Kein Teamleiter mit Personalnummer.",
        [TabletRules.TransferFinished] = "Die Etappe ist auf dem Tablet abgeschlossen.",
        [TabletRules.TransferPending] = "Für die Etappe ist bereits eine Datei unterwegs.",
        [TabletRules.TransferForeignWriter] = "Im Ordner liegt eine Datei, die Helios nicht geschrieben hat.",
        [TabletRules.ReturnUnknownTask] = "Die Etappe der Rückdatei ist nicht zu finden.",
        [TabletRules.ReturnForeignCompany] = "Die Rückdatei gehört zu einer fremden Firma.",
        [TabletRules.ReturnUnreadable] = "Die Rückdatei ist nicht lesbar.",
        [TabletRules.KeysVehicleRange] = "Ein Fahrzeugschlüssel läge auf oder über 100 000.",
        [TabletRules.KeysCounterMissing] = "Die Zähler der Schlüssel sind noch nicht eingerichtet (Einführung).",
        [TabletRules.FormatInvalid] = "Die Angaben für die Datei sind ungültig.",
        [TabletRules.ReturnUnknownResource] = "Ressource unbekannt; Position übersprungen.",
        [TabletRules.ReturnUnknownItem] = "Artikel unbekannt; Materialzeile übersprungen.",
        [TabletRules.ReturnAssignmentMissing] = "Zuteilung nicht mehr vorhanden; Ressource über die Nummer bestimmt.",
        [TabletRules.ReturnNumberUnreadable] = "Eine Zahl war nicht lesbar.",
        [TabletRules.ReturnTimeUnreadable] = "Eine Zeit war nicht lesbar und wurde weggelassen.",
        [TabletRules.ReturnTimeCapped] = "Eine Zeit über Mitternacht gilt als 23:59.",
        [TabletRules.ReturnRowLocked] = "Verrechnete oder an den Lohn übertragene Zeile blieb unverändert.",
        [TabletRules.ReturnDuplicateResource] = "Dieselbe Ressource kam mehrfach; nur die erste Zeile gilt.",
        [TabletReturnRules.ResourceMerged] = "Dieselbe Ressource kam am selben Tag mehrfach; zusammengezählt.",
        [TabletRules.ReturnSignatureUnreadable] = "Eine Unterschrift war nicht lesbar.",
        [TabletRules.ReturnAttachmentUnknownType] = "Dateityp eines Anhangs unbekannt; abgelegt als .bin.",
        [TabletRules.ReturnPositionTypeUnknown] = "Unbekannte Art einer Position; übersprungen.",
        [TabletRules.ReturnOrderMismatch] = "Element mit anderer Kennung übersprungen.",
    };

    /// <summary>Art eines Laufs.</summary>
    public static string RunKind(int kind) => kind switch
    {
        TabletRunKinds.OrdersNightly => "Aufträge (Abend)",
        TabletRunKinds.OrderSingle => "Auftrag (einzeln)",
        TabletRunKinds.MasterData => "Stammdaten",
        TabletRunKinds.Inbound => "Einlesen",
        TabletRunKinds.AutoClose => "Automatisch schliessen",
        TabletRunKinds.Compare => "Vergleich",
        _ => string.Empty,
    };

    /// <summary>Auslöser eines Laufs.</summary>
    public static string RunTrigger(int trigger) => trigger switch
    {
        TabletRunTriggers.Schedule => "Zeitplan",
        TabletRunTriggers.User => "Benutzer",
        TabletRunTriggers.Retry => "Wiederholung",
        _ => string.Empty,
    };

    /// <summary>Zustand eines Laufs.</summary>
    public static string RunState(int state) => state switch
    {
        TabletRunStates.Running => "läuft",
        TabletRunStates.Finished => "beendet",
        TabletRunStates.FinishedWithErrors => "beendet mit Fehlern",
        TabletRunStates.Failed => "gescheitert",
        _ => string.Empty,
    };

    /// <summary>Art einer Hindatei.</summary>
    public static string FileKind(int fileKind) => fileKind switch
    {
        TabletFileKinds.Order => "Auftrag",
        TabletFileKinds.Users => "Mitarbeiter",
        TabletFileKinds.Vehicles => "Fahrzeuge",
        TabletFileKinds.Items => "Artikel",
        _ => string.Empty,
    };

    /// <summary>Zustand einer Hindatei.</summary>
    public static string OutboundFileState(int state) => state switch
    {
        TabletOutboundFileStates.Created => "erzeugt",
        TabletOutboundFileStates.Written => "geschrieben",
        TabletOutboundFileStates.PickedUp => "abgeholt",
        TabletOutboundFileStates.Stuck => "hängt",
        TabletOutboundFileStates.Withdrawn => "zurückgezogen",
        TabletOutboundFileStates.Failed => "gescheitert",
        _ => string.Empty,
    };

    /// <summary>Zustand einer Rückdatei.</summary>
    public static string InboundState(int state) => state switch
    {
        TabletInboundStates.Read => "gelesen",
        TabletInboundStates.Booked => "verbucht",
        TabletInboundStates.BookedWithWarnings => "verbucht mit Warnungen",
        TabletInboundStates.Failed => "Fehler",
        TabletInboundStates.Duplicate => "Duplikat",
        TabletInboundStates.Replaced => "ersetzt",
        _ => string.Empty,
    };

    /// <summary>Art eines Ereignisses (Spalte «Typ» des Dialogs «Transferstatus»).</summary>
    public static string EventKind(int kind) => TabletTransferEventKinds.Label(kind);

    /// <summary>Deutscher Text zu einem Regelnamen; ein unbekannter Name bleibt, leer bleibt leer.</summary>
    public static string Rule(string? rule)
    {
        if (string.IsNullOrWhiteSpace(rule))
        {
            return string.Empty;
        }

        var name = rule.Trim();
        return RuleTexts.TryGetValue(name, out var text) ? text : name;
    }

    /// <summary>Regelnamen aus dem Feld «Warnungen» (durch Komma getrennt), ohne doppelte, in der Reihenfolge des Felds.</summary>
    public static IReadOnlyList<string> SplitRules(string? rules) =>
        string.IsNullOrWhiteSpace(rules)
            ? []
            : rules.Split(RuleSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();
}
