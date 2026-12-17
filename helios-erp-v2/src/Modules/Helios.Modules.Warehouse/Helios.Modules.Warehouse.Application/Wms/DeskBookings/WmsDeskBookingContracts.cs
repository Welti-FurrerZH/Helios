using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

// Handbuchung der Kundenartikel im Reiter «Artikel-Lagerung» der Maske «Lager» (Entwurf «WMS-Kern» 4.12, 8.9; Paket WH):
// der Befehl, die Auswahllisten, die Vorprüfung der Seriennummern und der Vorschlag «aus Auftrag übernehmen».

// ---------------------------------------------------------------------------
// Buchen
// ---------------------------------------------------------------------------

/// <summary>Eine Zeile der Handbuchung (eine Zeile der Maske).</summary>
/// <param name="LineNumber">Zeile der Maske, ab 1; bleibt in allen Meldungen erhalten.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="Quantity">Menge; bei Kundenartikeln mit Seriennummern die Anzahl der Nummern (WR-91).</param>
/// <param name="SerialNumbers">Seriennummern (nur Kundenartikel mit Seriennummern); leer bei Mengenartikeln.</param>
/// <param name="SourceLocationId">Quellfach (Auslagern, Umlagern).</param>
/// <param name="TargetLocationId">Zielfach (Einlagern, Umlagern).</param>
/// <param name="Description">Beschreibung; Text der Bewegung und Bemerkung des Seriennummer-Journals (WR-96).</param>
public sealed record WmsDeskLineInput(
    int LineNumber,
    Guid ItemId,
    decimal Quantity,
    IReadOnlyList<string>? SerialNumbers,
    Guid? SourceLocationId,
    Guid? TargetLocationId,
    string Description);

/// <summary>
/// Handbuchung der Kundenartikel eines Lagerkunden (WR-90 bis WR-96): alle Zeilen oder keine (WR-41); wiederholt mit
/// derselben <paramref name="BookingId"/> liefert sie das gespeicherte Ergebnis (WR-40).
/// </summary>
/// <param name="BookingId">Id des Vorgangs; die Maske behält sie, bis die Buchung gelingt.</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="Mode">Unterreiter (Einlagern 1, Auslagern 2, Umlagern 3).</param>
/// <param name="TaskId">Etappe aus «aus Auftrag übernehmen»; nie beim Umlagern (WR-93).</param>
/// <param name="RegisterNewSerials">Schalter «neue Seriennummern erfassen» (nur Einlagern ohne Etappe, WR-47).</param>
/// <param name="Lines">1 bis 200 Zeilen mit höchstens 2'000 Seriennummern.</param>
public sealed record BookWmsDesk(
    Guid BookingId,
    Guid ClientId,
    BookingMode Mode,
    Guid? TaskId,
    bool RegisterNewSerials,
    IReadOnlyList<WmsDeskLineInput> Lines)
    : ICommand<WmsBookingResult>;

/// <summary>
/// Prüft die Form der Handbuchung (Antwort 400); die Regeln je Zeile meldet der Befehl als <see cref="WmsBookingIssue"/>.
/// </summary>
public sealed class BookWmsDeskValidator : AbstractValidator<BookWmsDesk>
{
    /// <summary>Regeln.</summary>
    public BookWmsDeskValidator()
    {
        RuleFor(command => command.BookingId).NotEmpty();
        RuleFor(command => command.ClientId)
            .NotEmpty()
            .WithErrorCode(WmsDeskRuleNames.ClientRequired)
            .WithMessage("Wählen Sie den Lagerkunden.");
        RuleFor(command => command.Mode).IsInEnum();
        RuleFor(command => command.TaskId)
            .Must(taskId => taskId is null || taskId.Value != Guid.Empty)
            .WithMessage("Die Etappe ist ungültig.");
        RuleFor(command => command.Lines)
            .NotNull()
            .Must(lines => lines is { Count: > 0 and <= WmsDeskLimits.MaxLines })
            .WithMessage($"Eine Buchung hat 1 bis {WmsDeskLimits.MaxLines} Zeilen.");
        When(command => command.Lines is not null, () =>
        {
            RuleForEach(command => command.Lines).NotNull().ChildRules(line =>
            {
                line.RuleFor(row => row.LineNumber).GreaterThan(0);
                line.RuleFor(row => row.ItemId).NotEmpty();
                line.RuleFor(row => row.Description).MaximumLength(WmsDeskLimits.MaxDescriptionLength);
                line.RuleForEach(row => row.SerialNumbers)
                    .NotNull()
                    .MaximumLength(WmsDeskLimits.MaxSerialLength)
                    .WithErrorCode(WmsRuleNames.SerialNumberTooLong)
                    .WithMessage($"Eine Seriennummer hat höchstens {WmsDeskLimits.MaxSerialLength} Zeichen.");
            });
            RuleFor(command => command.Lines)
                .Must(lines => lines.Where(line => line is not null).Select(line => line.LineNumber).Distinct().Count() == lines.Count)
                .WithMessage("Die Zeilennummern sind eindeutig.");
            RuleFor(command => command.Lines)
                .Must(lines => lines.Sum(line => line?.SerialNumbers?.Count ?? 0) <= WmsDeskLimits.MaxSerials)
                .WithErrorCode(WmsDeskRuleNames.TooManySerials)
                .WithMessage("Eine Buchung hat höchstens 2'000 Seriennummern.");
        });
    }
}

/// <summary>Was die Regeln über einen Ort der Zeile wissen müssen (WR-94).</summary>
/// <param name="LocationId">Ort.</param>
/// <param name="Code">Platzcode bzw. Bezeichnung für Meldungen.</param>
/// <param name="IsBin">Art 4 (Fach); Container und Liftvans sind für Kundenartikel keine Orte.</param>
/// <param name="IsStored">Eingelagert (liegt unter einem Lagerhaus).</param>
/// <param name="IsDeleted">Gelöscht oder unbekannt.</param>
/// <param name="IsInWmsWarehouse">Das Lagerhaus trägt das Kennzeichen «WMS-Lagerhaus».</param>
/// <param name="IsInScope">Im Sichtbereich des Benutzers (<c>LE</c> R-L21).</param>
public sealed record WmsDeskLocationFacts(
    Guid LocationId,
    string Code,
    bool IsBin,
    bool IsStored,
    bool IsDeleted,
    bool IsInWmsWarehouse,
    bool IsInScope);

/// <summary>Was <see cref="WmsDeskLineRules"/> über eine Zeile wissen muss (WR-91, WR-92, WR-94).</summary>
/// <param name="LineNumber">Zeile der Maske.</param>
/// <param name="Mode">Unterreiter.</param>
/// <param name="ItemKnown">Kundenartikel des Lagerkunden der Buchung.</param>
/// <param name="ItemActive">Aktiv und nicht gelöscht.</param>
/// <param name="HasSerialNumbers">Kundenartikel mit Seriennummern.</param>
/// <param name="Quantity">Menge der Zeile.</param>
/// <param name="SerialNumbers">Seriennummern der Zeile, wie erfasst.</param>
/// <param name="Source">Quelle; leer ohne Angabe.</param>
/// <param name="Target">Ziel; leer ohne Angabe.</param>
/// <param name="Description">Beschreibung.</param>
/// <param name="DuplicateOfLine">Frühere Zeile mit demselben Kundenartikel und Fach (umlagern: Fachpaar).</param>
/// <param name="HasTask">Die Buchung nennt eine Etappe.</param>
/// <param name="ItemNumber">Nummer des Kundenartikels für Meldungen (leer, wenn unbekannt).</param>
/// <param name="ClientName">Name des Lagerkunden für Meldungen.</param>
public sealed record WmsDeskLineFacts(
    int LineNumber,
    BookingMode Mode,
    bool ItemKnown,
    bool ItemActive,
    bool HasSerialNumbers,
    decimal Quantity,
    IReadOnlyList<string> SerialNumbers,
    WmsDeskLocationFacts? Source,
    WmsDeskLocationFacts? Target,
    string Description,
    int? DuplicateOfLine,
    bool HasTask,
    string ItemNumber = "",
    string ClientName = "");

// ---------------------------------------------------------------------------
// Abfragen der Maske (lesen ohne Verfolgung; Lagerkunde und Fächer nur im Sichtbereich)
// ---------------------------------------------------------------------------

/// <summary>Aktive, nicht gelöschte Lagerkunden im Sichtbereich, nach Nummer (Zeile «Lagerkunde» der Maske «Lager»).</summary>
public sealed record ListWmsDeskClients : IQuery<IReadOnlyList<WmsDeskClientDto>>;

/// <summary>Ein Lagerkunde der Auswahl.</summary>
public sealed record WmsDeskClientDto(Guid ClientId, int Number, string Abbreviation, string Name);

/// <summary>
/// Gruppen der Kundenartikel des Lagerkunden für die Auswahl «Artikelgruppe» (Teil 2 4.8 (e); Nachzug W6, Befund P6 OA):
/// nicht gelöscht, nach Reihenfolge und Name wie das Original (<c>usp_ITEM_GetItemGroup.sql:157</c>), höchstens
/// <see cref="WmsDeskLimits.MaxGroups"/>. Unter den Rechten der Handbuchung (WR-99), ohne Recht der Gruppen-Maske.
/// </summary>
/// <param name="ClientId">Lagerkunde.</param>
public sealed record ListWmsDeskGroups(Guid ClientId) : IQuery<IReadOnlyList<WmsDeskGroupDto>>;

/// <summary>Eine Gruppe der Auswahl.</summary>
/// <param name="GroupId">Gruppe.</param>
/// <param name="Number">Nummer.</param>
/// <param name="Name">Bezeichnung (Deutsch).</param>
public sealed record WmsDeskGroupDto(Guid GroupId, string Number, string Name);

/// <summary>Aktive, nicht gelöschte Kundenartikel des Lagerkunden mit Bestand und reservierter Menge (WR-62).</summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="Search">Suche über Nummer, Zusatznummern und Name.</param>
/// <param name="GroupId">Gruppe.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">1 bis <see cref="WmsDeskLimits.MaxPageSize"/>.</param>
public sealed record ListWmsDeskItems(Guid ClientId, string? Search, Guid? GroupId, int Page = 1, int PageSize = 50)
    : IQuery<PagedResult<WmsDeskItemDto>>;

/// <summary>Ein Kundenartikel; <c>null</c> = kein Kundenartikel (z. B. ein gezogener Bestandsknoten eines Artikels des Moduls Artikel).</summary>
public sealed record GetWmsDeskItem(Guid ItemId) : IQuery<WmsDeskItemDto?>;

/// <summary>Ein Kundenartikel der Auswahl.</summary>
public sealed record WmsDeskItemDto(
    Guid ItemId,
    Guid ClientId,
    string Number,
    string Name,
    Guid? GroupId,
    string GroupName,
    bool HasSerialNumbers,
    bool HasAssetNumber,
    decimal Stock,
    decimal Reserved);

/// <summary>Fächer mit Bestand des Kundenartikels im Sichtbereich, nach Platzcode (höchstens <paramref name="Take"/>).</summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="Search">Suche über den Platzcode.</param>
/// <param name="Take">1 bis <see cref="WmsDeskLimits.MaxTake"/>.</param>
public sealed record ListWmsDeskSources(Guid ItemId, string? Search = null, int Take = 200) : IQuery<IReadOnlyList<WmsDeskSourceDto>>;

/// <summary>Ein Quellfach mit Bestand und Zahl der Seriennummern an Lager.</summary>
public sealed record WmsDeskSourceDto(Guid LocationId, string Code, string Path, decimal Quantity, int SerialCount);

/// <summary>Zielfächer nach WR-94 (Fach, eingelagert, nicht gelöscht, unter einem WMS-Lagerhaus, im Sichtbereich), nach Platzcode.</summary>
/// <param name="Search">Suche über Platzcode und Pfad.</param>
/// <param name="Take">1 bis <see cref="WmsDeskLimits.MaxTake"/>.</param>
public sealed record ListWmsDeskTargets(string? Search, int Take = 100) : IQuery<IReadOnlyList<WmsDeskTargetDto>>;

/// <summary>Ein Zielfach.</summary>
public sealed record WmsDeskTargetDto(Guid LocationId, string Code, string Path);

/// <summary>Seriennummern des Kundenartikels an Lager (Zustand 1, 2) im Fach, nach Nummer, höchstens 2'000.</summary>
public sealed record ListWmsDeskSerials(Guid ItemId, Guid LocationId) : IQuery<IReadOnlyList<WmsDeskSerialDto>>;

/// <summary>Eine Seriennummer im Fach.</summary>
public sealed record WmsDeskSerialDto(Guid SerialId, string Number, SerialState State, string StateText);

/// <summary>
/// Vorprüfung der Seriennummern im Dialog (ändert nichts): dieselben Regeln und Regelnamen wie die Buchung (WR-91, WR-93, WR-43).
/// </summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="ItemId">Kundenartikel der Zeile.</param>
/// <param name="Mode">Unterreiter.</param>
/// <param name="SourceLocationId">Quellfach (Auslagern, Umlagern).</param>
/// <param name="ForTask">Die Zeile gehört zu einer Buchung «aus Auftrag».</param>
/// <param name="RegisterNewSerials">Schalter «neue Seriennummern erfassen».</param>
/// <param name="Numbers">1 bis <see cref="WmsDeskLimits.MaxSerials"/> Nummern, je höchstens 200 Zeichen.</param>
public sealed record CheckWmsDeskSerials(
    Guid ClientId,
    Guid ItemId,
    BookingMode Mode,
    Guid? SourceLocationId,
    bool ForTask,
    bool RegisterNewSerials,
    IReadOnlyList<string> Numbers)
    : IQuery<IReadOnlyList<WmsDeskSerialCheckDto>>;

/// <summary>Ergebnis der Vorprüfung je Nummer (in der Reihenfolge der Eingabe).</summary>
/// <param name="Number">Die Nummer (ohne Leerzeichen am Rand).</param>
/// <param name="IsKnown">Die Nummer ist erfasst.</param>
/// <param name="State">Zustand; leer, wenn unbekannt.</param>
/// <param name="LocationCode">Fach der Nummer; leer ohne Fach.</param>
/// <param name="Rule">Regelname; leer, wenn die Nummer gebucht werden kann.</param>
/// <param name="Message">Meldung zur Regel.</param>
/// <param name="IsWarning">Die Regel ist eine Warnung und verhindert die Buchung nicht.</param>
public sealed record WmsDeskSerialCheckDto(
    string Number,
    bool IsKnown,
    SerialState? State,
    string? LocationCode,
    string? Rule,
    string? Message,
    bool IsWarning);

/// <summary>
/// Etappen des Lagerkunden mit offenen Kundenartikel-Zeilen der Richtung (Stand &lt; 25, nicht gelöscht), nach Auftragsnummer
/// absteigend, ohne Datumsfenster.
/// </summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="Direction">Auslagerung (Unterreiter «Auslagern») oder Einlagerung («Einlagern»).</param>
/// <param name="Search">Suche über Auftrags-Nr. und Auftraggeber.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">1 bis <see cref="WmsDeskLimits.MaxPageSize"/>.</param>
public sealed record ListWmsDeskTasks(Guid ClientId, WmsDirection Direction, string? Search, int Page = 1, int PageSize = 50)
    : IQuery<PagedResult<WmsDeskTaskDto>>;

/// <summary>Eine Etappe der Auswahl; eine fremde Sperre steht in <paramref name="LockedByName"/>.</summary>
public sealed record WmsDeskTaskDto(
    Guid TaskId,
    long? DossierNumber,
    int OrderNumber,
    int TaskNumber,
    DateOnly DateFrom,
    string CustomerName,
    int OpenLineCount,
    string? LockedByName);

/// <summary>Vorschlag «aus Auftrag übernehmen»: je offene Kundenartikel-Zeile der Richtung die offene Menge (höchstens 200 Zeilen).</summary>
public sealed record ProposeWmsDeskLines(Guid TaskId, WmsDirection Direction) : IQuery<IReadOnlyList<WmsDeskLineProposalDto>>;

/// <summary>Eine vorgeschlagene Zeile; die Quelle nur, wenn genau ein Fach Bestand hat.</summary>
public sealed record WmsDeskLineProposalDto(
    Guid LineId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    bool HasSerialNumbers,
    decimal OpenQuantity,
    Guid? SourceLocationId,
    string? SourceCode);
