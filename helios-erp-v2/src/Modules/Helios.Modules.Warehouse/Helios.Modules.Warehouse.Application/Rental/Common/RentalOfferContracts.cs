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
    bool HasReturns);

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

/// <summary>Abschlussprüfung des Dossiers (R-43).</summary>
public sealed record GetDossierRentFacts(Guid DossierId) : IQuery<DossierRentFactsDto>;

/// <summary>Offene Mietartikel eines Dossiers.</summary>
/// <param name="HasOpenRentItems">Mindestens ein offener Mietartikel.</param>
/// <param name="OpenLineCount">Anzahl offener Positionen.</param>
public sealed record DossierRentFactsDto(bool HasOpenRentItems, int OpenLineCount);

/// <summary>Debitor-Sperre des Auftrags (R-44): hat der Auftrag offene Güter?</summary>
public sealed record GetOrderRentGoods(Guid OrderId) : IQuery<bool>;
