using FluentValidation;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Bookings;

// Verträge des Buchungsdienstes (Entwurf «WMS-Kern» 4.5, 5, 8.6; Paket WB): Eingaben, Ergebnis, die Befehle
// Erfassen, Einlagern, Entsorgen, Umlagern Ausgang und Eingang, und die Abfragen Vorgang (Beleg), offene
// Umlagerungen, Bestand und Reservierung je Lagerkunde. Gebucht wird über IWmsBookingEngine (Teil 3, Handbuchung WH);
// die Befehle hier haben keine Route (8.6).

// ---------------------------------------------------------------------------
// Eingaben und Ergebnis
// ---------------------------------------------------------------------------

/// <summary>Eine Zeile einer WMS-Buchung (eine Seriennummer oder ein Mengenartikel mit Menge).</summary>
/// <param name="LineNumber">
/// Zeile des Aufrufers; muss nicht eindeutig sein (die Handbuchung gibt allen Seriennummern einer Maskenzeile deren
/// Nummer). Meldungen tragen die Zeile und nennen die Seriennummer im Text.
/// </param>
/// <param name="SerialNumber">Seriennummer; leer bei Mengenartikeln. Ein Artikelcode (Art 2) gilt als Mengenartikel.</param>
/// <param name="ItemId">Kundenartikel; mit Seriennummer muss die Nummer zu ihm gehören (<c>wms.serial.wrong_item</c>).</param>
/// <param name="ItemCode">Artikelcode eines Mengenartikels (WR-24): bestimmt nur den Artikel, nie den Ort.</param>
/// <param name="Quantity">Menge &gt; 0 bei Mengenartikeln; bei Seriennummern ohne Bedeutung (je Nummer 1).</param>
/// <param name="SourceLocationCode">Platzcode der Quelle (WR-33).</param>
/// <param name="SourceLocationId">Quelle; mit Seriennummer muss sie dort liegen (<c>wms.serial.not_at_source</c>, WR-43).</param>
/// <param name="TargetLocationCode">Platzcode des Ziels (WR-33, WR-44).</param>
/// <param name="TargetLocationId">Ziel (Fach).</param>
/// <param name="AssetNumber">Asset-Nr. (WR-27), nur beim Auslagern auf Auftrag.</param>
/// <param name="Description">
/// Eigene Beschreibung (Handbuchung): ersetzt den Text der Buchung in der Bewegung und steht in <c>Remarks</c> des
/// Seriennummer-Journals (WR-45, WR-96).
/// </param>
public sealed record WmsBookingLineInput(
    int LineNumber,
    string? SerialNumber,
    Guid? ItemId,
    string? ItemCode,
    decimal Quantity,
    string? SourceLocationCode,
    Guid? SourceLocationId,
    string? TargetLocationCode,
    Guid? TargetLocationId,
    string? AssetNumber,
    string? Description = null);

/// <summary>Eine WMS-Buchung (ein Vorgang, WR-40).</summary>
/// <param name="BookingId">Vorgangsschlüssel des Aufrufers; derselbe noch einmal bucht nicht (WR-40).</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="Lines">Die Zeilen.</param>
/// <param name="Origin">Herkunft: 1 Maske (Handbuchung), 2 Gerät.</param>
/// <param name="RegisterMissingSerials">
/// Nur Einlagern: unbekannte Nummern (mit <see cref="WmsBookingLineInput.ItemId"/>) im selben Vorgang erfassen und
/// einlagern (WR-47, WR-93).
/// </param>
public sealed record WmsBookingInput(
    Guid BookingId,
    Guid ClientId,
    IReadOnlyList<WmsBookingLineInput> Lines,
    int Origin,
    bool RegisterMissingSerials = false);

/// <summary>Meldung zu einer Zeile (Fehler oder Warnung).</summary>
/// <param name="LineNumber">Zeile des Aufrufers; 0 = die ganze Buchung.</param>
/// <param name="Rule">Regelname (<c>wms.*</c> bzw. <c>warehouse.booking.*</c>).</param>
/// <param name="Message">Meldung (deutsch), mit Seriennummer bzw. Artikel.</param>
/// <param name="IsWarning">Warnung: verhindert die Buchung nicht (WR-41).</param>
public sealed record WmsBookingIssue(int LineNumber, string Rule, string Message, bool IsWarning);

/// <summary>Ergebnis einer WMS-Buchung.</summary>
/// <param name="BookingId">Der Vorgang.</param>
/// <param name="Applied">Gebucht; <c>false</c> = nichts geändert, Fehler in <paramref name="Issues"/>.</param>
/// <param name="WasRepeated">Der Vorgang war schon gebucht; das gespeicherte Ergebnis (WR-40).</param>
/// <param name="SerialCount">Gebuchte bzw. erfasste Seriennummern.</param>
/// <param name="Quantity">Gebuchte Menge insgesamt (Seriennummern zählen je 1, Mengenartikel mit ihrer Menge).</param>
/// <param name="Issues">Fehler (nichts gebucht) bzw. Warnungen.</param>
/// <param name="MovementIds">Die Lagerbewegungen (in der Reihenfolge der verdichteten Zeilen).</param>
public sealed record WmsBookingResult(
    Guid BookingId,
    bool Applied,
    bool WasRepeated,
    int SerialCount,
    decimal Quantity,
    IReadOnlyList<WmsBookingIssue> Issues,
    IReadOnlyList<Guid> MovementIds);

/// <summary>Grenzen des Buchungsdienstes.</summary>
public static class WmsBookingLimits
{
    /// <summary>Höchstens so viele Zeilen (Seriennummern) je Vorgang (wie die Handbuchung, WR-90).</summary>
    public const int MaxLines = 2_000;

    /// <summary>Höchstens so viele Zeilen je Seite der Listen.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchstens so viele Kundenartikel liefert <see cref="ListReservedItems"/>.</summary>
    public const int MaxReservedItems = 2_000;

    /// <summary>Höchstens so viele Ids je Abfrage (Blöcke).</summary>
    public const int MaxIdsPerQuery = 500;

    /// <summary>Sprache der Artikelbezeichnungen.</summary>
    public const string Language = "de";
}

// ---------------------------------------------------------------------------
// Befehle (ohne Route; Rechte der Maske «Handscanner», 4.9)
// ---------------------------------------------------------------------------

/// <summary>
/// Erfassen (WR-47): neue Nummern erhalten Zustand 0; schon vorhandene werden je Zeile gemeldet
/// (<c>wms.serial.exists</c>), die übrigen erfasst (zeilenweise, Ausnahme zu WR-41).
/// </summary>
/// <param name="BookingId">Vorgangsschlüssel.</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="ItemId">Kundenartikel des Lagerkunden mit Seriennummern.</param>
/// <param name="Numbers">Die Nummern (Zeile = Stelle in der Liste, ab 1).</param>
public sealed record RegisterSerialNumbers(Guid BookingId, Guid ClientId, Guid ItemId, IReadOnlyList<string> Numbers)
    : ICommand<WmsBookingResult>;

/// <summary>Freies Einlagern (Art 2, <see cref="BookingMode.Store"/>).</summary>
/// <param name="Input">Die Buchung.</param>
public sealed record StoreWms(WmsBookingInput Input) : ICommand<WmsBookingResult>;

/// <summary>Entsorgen (Art 3, <see cref="BookingMode.Remove"/>).</summary>
/// <param name="Input">Die Buchung.</param>
public sealed record DisposeWms(WmsBookingInput Input) : ICommand<WmsBookingResult>;

/// <summary>Umlagern Ausgang (Art 4): Abgang am Quellfach und offene Umlagerung (WR-46).</summary>
/// <param name="Input">Die Buchung.</param>
public sealed record RelocateOut(WmsBookingInput Input) : ICommand<WmsBookingResult>;

/// <summary>Umlagern Eingang (Art 5): Zugang am Zielfach, Umlagerung abgeschlossen bzw. vermindert (WR-46).</summary>
/// <param name="Input">Die Buchung.</param>
public sealed record RelocateIn(WmsBookingInput Input) : ICommand<WmsBookingResult>;

/// <summary>Prüft die Form des Erfassens.</summary>
public sealed class RegisterSerialNumbersValidator : AbstractValidator<RegisterSerialNumbers>
{
    /// <summary>Regeln.</summary>
    public RegisterSerialNumbersValidator()
    {
        RuleFor(command => command.BookingId).NotEmpty();
        RuleFor(command => command.ClientId).NotEmpty();
        RuleFor(command => command.ItemId).NotEmpty();
        RuleFor(command => command.Numbers)
            .NotNull()
            .Must(numbers => numbers is { Count: > 0 and <= WmsBookingLimits.MaxLines })
            .WithMessage($"Es werden 1 bis {WmsBookingLimits.MaxLines} Seriennummern erfasst.");
    }
}

/// <summary>Prüft die Form einer Buchung (die Regeln je Zeile meldet der Buchungsdienst).</summary>
public sealed class WmsBookingInputValidator : AbstractValidator<WmsBookingInput>
{
    /// <summary>Regeln.</summary>
    public WmsBookingInputValidator()
    {
        RuleFor(input => input.BookingId).NotEmpty();
        RuleFor(input => input.ClientId).NotEmpty();
        RuleFor(input => input.Origin)
            .Must(origin => origin is WmsBookingEngine.OriginMask or WmsBookingEngine.OriginDevice)
            .WithMessage("Herkunft 1 (Maske) oder 2 (Gerät).");
        RuleFor(input => input.Lines)
            .NotNull()
            .Must(lines => lines is { Count: > 0 and <= WmsBookingLimits.MaxLines })
            .WithMessage($"Eine Buchung hat 1 bis {WmsBookingLimits.MaxLines} Zeilen.");
        When(input => input.Lines is not null, () =>
            RuleForEach(input => input.Lines).NotNull().ChildRules(line =>
            {
                line.RuleFor(row => row.LineNumber).GreaterThan(0);
                line.RuleFor(row => row.SerialNumber).MaximumLength(WmsBookingEngine.MaxCodeLength);
                line.RuleFor(row => row.ItemCode).MaximumLength(WmsBookingEngine.MaxCodeLength);
                line.RuleFor(row => row.SourceLocationCode).MaximumLength(WmsBookingEngine.MaxCodeLength);
                line.RuleFor(row => row.TargetLocationCode).MaximumLength(WmsBookingEngine.MaxCodeLength);
                line.RuleFor(row => row.AssetNumber).MaximumLength(WmsBookingEngine.MaxCodeLength);
                line.RuleFor(row => row.Description).MaximumLength(WarehouseValues.MovementTextMaxLength);
            }));
    }
}

/// <summary>Prüft <see cref="StoreWms"/>.</summary>
public sealed class StoreWmsValidator : AbstractValidator<StoreWms>
{
    /// <summary>Regeln.</summary>
    public StoreWmsValidator() => RuleFor(command => command.Input).NotNull().SetValidator(new WmsBookingInputValidator());
}

/// <summary>Prüft <see cref="DisposeWms"/>.</summary>
public sealed class DisposeWmsValidator : AbstractValidator<DisposeWms>
{
    /// <summary>Regeln.</summary>
    public DisposeWmsValidator() => RuleFor(command => command.Input).NotNull().SetValidator(new WmsBookingInputValidator());
}

/// <summary>Prüft <see cref="RelocateOut"/>.</summary>
public sealed class RelocateOutValidator : AbstractValidator<RelocateOut>
{
    /// <summary>Regeln.</summary>
    public RelocateOutValidator() => RuleFor(command => command.Input).NotNull().SetValidator(new WmsBookingInputValidator());
}

/// <summary>Prüft <see cref="RelocateIn"/>.</summary>
public sealed class RelocateInValidator : AbstractValidator<RelocateIn>
{
    /// <summary>Regeln.</summary>
    public RelocateInValidator() => RuleFor(command => command.Input).NotNull().SetValidator(new WmsBookingInputValidator());
}

// ---------------------------------------------------------------------------
// Abfragen (Recht «Kundenartikel ansehen»; Routen api/v1/warehouse/wms/…)
// ---------------------------------------------------------------------------

/// <summary>Beleg eines Vorgangs (WR-48; Teil 2 druckt).</summary>
/// <param name="BookingId">Vorgangsschlüssel.</param>
public sealed record GetWmsBooking(Guid BookingId) : IQuery<WmsBookingDto>;

/// <summary>
/// Offene Umlagerungen (WR-46), älteste zuerst. (WB) Zusätzlich zur Signatur der Filter nach dem Benutzer des
/// Ausgangs (Teil 3 WR-S43, «offene Umlagerungs-Ausgänge je Benutzer»).
/// </summary>
/// <param name="ClientId">Nur Kundenartikel dieses Lagerkunden.</param>
/// <param name="OlderThanDays">Nur Umlagerungen, die mindestens so viele Tage offen sind («Fehlumlagerungen»).</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">1 bis 200.</param>
/// <param name="StartedByUserId">Nur Ausgänge dieses Benutzers.</param>
public sealed record ListOpenRelocations(Guid? ClientId, int? OlderThanDays, int Page, int PageSize, Guid? StartedByUserId = null)
    : IQuery<PagedResult<WmsRelocationRowDto>>;

/// <summary>Bestand je Kundenartikel und Ort eines Lagerkunden, mit der Zahl der Seriennummern am Ort (WR-23).</summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="ItemId">Nur dieser Kundenartikel.</param>
/// <param name="LocationId">Nur dieser Ort.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">1 bis 200.</param>
public sealed record ListWmsStock(Guid ClientId, Guid? ItemId, Guid? LocationId, int Page, int PageSize)
    : IQuery<PagedResult<WmsStockRowDto>>;

/// <summary>Reservierte Kundenartikel eines Lagerkunden (WR-62) mit Bestand und verfügbarer Menge.</summary>
/// <param name="ClientId">Lagerkunde.</param>
public sealed record ListReservedItems(Guid ClientId) : IQuery<IReadOnlyList<WmsReservedItemDto>>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class GetWmsBookingValidator : AbstractValidator<GetWmsBooking>
{
    /// <summary>Regeln.</summary>
    public GetWmsBookingValidator() => RuleFor(query => query.BookingId).NotEmpty();
}

/// <summary>Prüft die Anfrage.</summary>
public sealed class ListOpenRelocationsValidator : AbstractValidator<ListOpenRelocations>
{
    /// <summary>Regeln.</summary>
    public ListOpenRelocationsValidator()
    {
        RuleFor(query => query.ClientId).NotEqual(Guid.Empty).When(query => query.ClientId is not null);
        RuleFor(query => query.StartedByUserId).NotEqual(Guid.Empty).When(query => query.StartedByUserId is not null);
        RuleFor(query => query.OlderThanDays).InclusiveBetween(0, 3_650).When(query => query.OlderThanDays is not null);
        RuleFor(query => query.Page).GreaterThan(0);
        RuleFor(query => query.PageSize).InclusiveBetween(1, WmsBookingLimits.MaxPageSize);
    }
}

/// <summary>Prüft die Anfrage.</summary>
public sealed class ListWmsStockValidator : AbstractValidator<ListWmsStock>
{
    /// <summary>Regeln.</summary>
    public ListWmsStockValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty();
        RuleFor(query => query.ItemId).NotEqual(Guid.Empty).When(query => query.ItemId is not null);
        RuleFor(query => query.LocationId).NotEqual(Guid.Empty).When(query => query.LocationId is not null);
        RuleFor(query => query.Page).GreaterThan(0);
        RuleFor(query => query.PageSize).InclusiveBetween(1, WmsBookingLimits.MaxPageSize);
    }
}

/// <summary>Prüft die Anfrage.</summary>
public sealed class ListReservedItemsValidator : AbstractValidator<ListReservedItems>
{
    /// <summary>Regeln.</summary>
    public ListReservedItemsValidator() => RuleFor(query => query.ClientId).NotEmpty();
}

// ---------------------------------------------------------------------------
// Datensätze der Abfragen
// ---------------------------------------------------------------------------

/// <summary>Beleg eines Vorgangs.</summary>
/// <param name="BookingId">Vorgangsschlüssel.</param>
/// <param name="Kind">Art.</param>
/// <param name="KindText">Art als Text («Einlagerung», …).</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="TaskId">Etappe (Buchung auf Auftrag).</param>
/// <param name="UserId">Buchender Benutzer.</param>
/// <param name="Origin">1 Maske, 2 Gerät.</param>
/// <param name="BookedAt">Zeitpunkt.</param>
/// <param name="SerialCount">Seriennummern.</param>
/// <param name="Quantity">Menge insgesamt.</param>
/// <param name="Lines">Die gebuchten Zeilen.</param>
/// <param name="Issues">Warnungen der Buchung.</param>
/// <param name="MovementIds">Lagerbewegungen.</param>
public sealed record WmsBookingDto(
    Guid BookingId,
    WmsBookingKind Kind,
    string KindText,
    Guid? ClientId,
    Guid? TaskId,
    Guid? UserId,
    int Origin,
    DateTimeOffset BookedAt,
    int SerialCount,
    decimal Quantity,
    IReadOnlyList<WmsBookingLineDto> Lines,
    IReadOnlyList<WmsBookingIssue> Issues,
    IReadOnlyList<Guid> MovementIds);

/// <summary>Zeile des Belegs.</summary>
/// <param name="LineNumber">Zeile des Aufrufers.</param>
/// <param name="SerialNumber">Seriennummer; leer bei Mengenartikeln.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="SourceLocationId">Quelle.</param>
/// <param name="SourcePath">Pfad der Quelle (R-L10).</param>
/// <param name="TargetLocationId">Ziel.</param>
/// <param name="TargetPath">Pfad des Ziels.</param>
/// <param name="Text">Text der Bewegung.</param>
/// <param name="OrderLineId">Kundenartikel-Zeile (Buchung auf Auftrag).</param>
public sealed record WmsBookingLineDto(
    int LineNumber,
    string? SerialNumber,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    decimal Quantity,
    Guid? SourceLocationId,
    string SourcePath,
    Guid? TargetLocationId,
    string TargetPath,
    string Text,
    Guid? OrderLineId);

/// <summary>Offene Umlagerung.</summary>
/// <param name="RelocationId">Die Umlagerung.</param>
/// <param name="OutBookingId">Vorgang des Ausgangs.</param>
/// <param name="ClientId">Lagerkunde des Artikels.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung.</param>
/// <param name="SerialNumberId">Seriennummer; leer bei Mengenartikeln.</param>
/// <param name="SerialNumber">Nummer.</param>
/// <param name="Quantity">Menge des Ausgangs.</param>
/// <param name="OpenQuantity">Noch offen.</param>
/// <param name="FromLocationId">Herkunftsfach.</param>
/// <param name="FromPath">Pfad des Herkunftsfachs.</param>
/// <param name="StartedAt">Zeitpunkt des Ausgangs.</param>
/// <param name="StartedByUserId">Benutzer des Ausgangs.</param>
/// <param name="OpenDays">Ganze Tage offen.</param>
/// <param name="IsOverdue">Länger offen als <c>OpenRelocationWarnDays</c> («Fehlumlagerung»).</param>
public sealed record WmsRelocationRowDto(
    Guid RelocationId,
    Guid OutBookingId,
    Guid? ClientId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    Guid? SerialNumberId,
    string? SerialNumber,
    decimal Quantity,
    decimal OpenQuantity,
    Guid FromLocationId,
    string FromPath,
    DateTimeOffset StartedAt,
    Guid? StartedByUserId,
    int OpenDays,
    bool IsOverdue);

/// <summary>Bestand eines Kundenartikels an einem Ort.</summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung.</param>
/// <param name="HasSerialNumbers">Artikel mit Seriennummern.</param>
/// <param name="LocationId">Ort.</param>
/// <param name="LocationPath">Pfad (R-L10).</param>
/// <param name="Quantity">Bestand.</param>
/// <param name="SerialCount">Seriennummern an Lager (Zustand 1, 2) am Ort; leer bei Mengenartikeln.</param>
/// <param name="StockSince">«Bestand seit».</param>
public sealed record WmsStockRowDto(
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    bool HasSerialNumbers,
    Guid LocationId,
    string LocationPath,
    decimal Quantity,
    int? SerialCount,
    DateTimeOffset StockSince);

/// <summary>Reservierter Kundenartikel (WR-62).</summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung.</param>
/// <param name="Stock">Bestand über alle Orte.</param>
/// <param name="Reserved">Reserviert: Σ (Menge − gelieferte Menge, ≥ 0) der Zeilen der Richtung 1 im Stand &lt; 25.</param>
/// <param name="Available">Verfügbar = Bestand − reserviert.</param>
public sealed record WmsReservedItemDto(
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    decimal Stock,
    decimal Reserved,
    decimal Available);
