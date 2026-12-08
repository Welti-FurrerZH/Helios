using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Rental.Common;

// Angebote des Mietkontos an Rechnung, Dossier und Auftrag (Entwurf Mietkonto 6.2, 8.5 «M1»; Gesamtplan 3.4):
// nur die Datensätze. Handler: Paket MA (Rental/Integration/); ohne Route, nur Anmeldung (V M-9).

/// <summary>Periodenquelle der Rechnung (R-30 bis R-39).</summary>
/// <param name="DossierId">Dossier.</param>
/// <param name="OrderIds">Nur diese Aufträge (höchstens 200); <c>null</c>: alle Aufträge des Dossiers.</param>
/// <param name="PeriodEnd">Periodenende <c>E</c>.</param>
public sealed record ListOpenRentPeriods(Guid DossierId, IReadOnlyList<Guid>? OrderIds, DateOnly PeriodEnd)
    : IQuery<IReadOnlyList<RentPeriodDto>>;

/// <summary>Eine offene Mietperiode (Felder in der Reihenfolge von <c>RentPeriodLine</c> der Rechnung).</summary>
/// <param name="Quantity">Menge der Periode (höchster Saldo, R-35); auch mit Festpreis die tatsächliche Menge.</param>
/// <param name="FixedPricePerPeriod">
/// «Festpreis je Periode» der Position in CHF (Reg. C-091): Die Rechnung verrechnet Festpreis × <paramref name="Period"/>
/// statt Menge × Preis; <c>null</c> = kein Festpreis.
/// </param>
public sealed record RentPeriodDto(
    Guid OrderId,
    Guid TaskId,
    Guid RentAccountLineId,
    Guid ItemId,
    decimal Quantity,
    decimal Period,
    DateOnly DateFrom,
    DateOnly DateTo,
    bool IsFinalInvoice,
    bool HasReturns,
    decimal? FixedPricePerPeriod = null);

/// <summary>Nachmeldung der Rechnung nach dem Abschliessen (R-40 bis R-42); wiederholbar.</summary>
/// <param name="InvoiceId">Rechnung.</param>
/// <param name="Periods">Die fakturierten Perioden.</param>
public sealed record ConfirmRentInvoiced(Guid InvoiceId, IReadOnlyList<RentInvoicedPeriodInput> Periods) : ICommand;

/// <summary>Eine fakturierte Periode (gleichnamig zu <c>InvoicedRentPeriod</c> der Rechnung).</summary>
public sealed record RentInvoicedPeriodInput(
    Guid RentAccountLineId,
    decimal Quantity,
    decimal Period,
    DateOnly DateFrom,
    DateOnly DateTo,
    bool IsFinalInvoice);

/// <summary>
/// Nachmeldung einer definitiven Storno-Gutschrift (Reg. C-092, Entscheid 08.12.2026): Diese Perioden sind wieder frei;
/// «fakturiert bis» der Position geht zurück, eine von einer stornierten Rechnung geschlossene Abschlussrechnung wird
/// wieder offen. Wiederholbar; unbekannte Positionen werden gezählt und übergangen.
/// </summary>
/// <remarks>
/// Berichtigt (Nachprüfung ST, offen 1): <paramref name="Periods"/> trägt je Position alle Perioden, die definitive
/// Storno-Gutschriften freigegeben haben und die keine andere Rechnung wieder hält, je mit ihrer stornierten Rechnung;
/// so hängt «fakturiert bis» nicht von der Reihenfolge der Stornos ab.
/// </remarks>
/// <param name="InvoiceId">Die Rechnung, die die eben gebuchte Gutschrift storniert (<c>SourceInvoiceId</c>).</param>
/// <param name="Periods">Die freien Perioden der betroffenen Positionen.</param>
public sealed record ReleaseRentInvoiced(Guid InvoiceId, IReadOnlyList<RentReleasedPeriodInput> Periods) : ICommand<RentReleaseResultDto>;

/// <summary>Eine freigegebene Periode (gleichnamig zu <c>ReleasedRentPeriod</c> der Rechnung).</summary>
/// <param name="RentAccountLineId">Position des Mietkontos.</param>
/// <param name="DateFrom">Beginn der Periode.</param>
/// <param name="DateTo">Ende der Periode.</param>
/// <param name="InvoiceId">Die stornierte Rechnung, die die Periode verrechnet hatte; leer: <see cref="ReleaseRentInvoiced.InvoiceId"/>.</param>
/// <param name="IsLegacyBooked">
/// Die stornierte Rechnung ist eine übernommene verbuchte Rechnung; nur dann geht <c>LegacyBilledThrough</c> zurück
/// (Nachprüfung ST, offen 3).
/// </param>
public sealed record RentReleasedPeriodInput(
    Guid RentAccountLineId,
    DateOnly DateFrom,
    DateOnly DateTo,
    Guid? InvoiceId = null,
    bool IsLegacyBooked = false);

/// <summary>Ergebnis von <see cref="ReleaseRentInvoiced"/>.</summary>
/// <param name="ChangedLineCount">Positionen, deren «fakturiert bis» oder Abschluss sich geändert hat.</param>
/// <param name="StillBilledCount">
/// Freie Perioden der Rechnung <see cref="ReleaseRentInvoiced.InvoiceId"/>, die noch vor «fakturiert bis» ihrer Position
/// liegen und darum nicht von selbst wieder angeboten werden (Lücke oder abweichendes «bis» der Übernahme); die
/// Gutschrift erhält eine Warnung.
/// </param>
public sealed record RentReleaseResultDto(int ChangedLineCount, int StillBilledCount);

/// <summary>Abschlussprüfung des Dossiers (R-43).</summary>
public sealed record GetDossierRentFacts(Guid DossierId) : IQuery<DossierRentFactsDto>;

/// <summary>Offene Mietartikel eines Dossiers.</summary>
/// <param name="HasOpenRentItems">Mindestens ein offener Mietartikel.</param>
/// <param name="OpenLineCount">Anzahl offener Positionen.</param>
public sealed record DossierRentFactsDto(bool HasOpenRentItems, int OpenLineCount);

/// <summary>Debitor-Sperre des Auftrags (R-44): hat der Auftrag offene Güter?</summary>
public sealed record GetOrderRentGoods(Guid OrderId) : IQuery<bool>;
