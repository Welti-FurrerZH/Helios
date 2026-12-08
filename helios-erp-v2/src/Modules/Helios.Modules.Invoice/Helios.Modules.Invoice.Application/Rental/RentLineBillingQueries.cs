using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Application.Rental;

// Angebot der Rechnung an das Mietkonto (Entwurf Mietkonto 6.4 VM-4, Signaturen 8.6; Paket MV der
// Lager-Welle W1). Ohne Route, nur über ISender (Adapter RentInvoicedPeriodsAdapter im Host); es
// verlangt nur eine Anmeldung (Vertrag M-9) und liest nur.

/// <summary>
/// «Fakturiert bis» je Position des Mietkontos: das späteste «bis» ihrer Perioden
/// (<c>invoice_line_periods.rent_account_line_id</c>) auf nicht gelöschten Rechnungen der Art
/// «Rechnung». Positionen ohne solche Periode fehlen im Ergebnis.
/// </summary>
/// <remarks>
/// Gelesen wird über <see cref="IInvoiceSaveGuard.ListBilledRentPeriodsAsync"/> (Index auf der
/// Mietkonto-Position, gebündelt): Es zählen dieselben Perioden wie beim Speichern einer Einzelrechnung
/// und einer Rechnung der Serie (R-86), also auch Entwürfe; ohne übernommene verbuchte Rechnungen, deren
/// Zeit trägt im Mietkonto <c>LegacyBilledThrough</c> (Gesamtplan 3.6, Reg. C-067); übernommene Entwürfe
/// (Status 35) zählen (<c>InvoiceSaveGuard.HoldsRentPeriods</c>). Entscheid Reg. C-092 (08.12.2026, wie VM-4
/// und R-42 des Entwurfs): Eine Periode, die eine definitive Storno-Gutschrift ihrer Rechnung auf einer
/// unveränderten Abschrift trägt (eine Kulanzgutschrift gibt nichts frei), ist wieder frei und zählt nicht; das
/// Mietkonto setzt sein eigenes «fakturiert bis» über die Nachmeldung der Gutschrift zurück
/// (<c>IInvoiceRentSource.ReleaseCreditedAsync</c>, mit allen freien Perioden der Position, <c>RentReleasePlan</c>).
/// </remarks>
/// <param name="RentAccountLineIds">1 bis 200 Positionen des Mietkontos.</param>
public sealed record ListRentLineBillings(IReadOnlyList<Guid> RentAccountLineIds) : IQuery<IReadOnlyList<RentLineBillingDto>>;

/// <summary>Stand der Fakturierung einer Position des Mietkontos.</summary>
/// <param name="RentAccountLineId">Die Position des Mietkontos.</param>
/// <param name="BilledThrough">Das späteste «bis» ihrer fakturierten Perioden.</param>
/// <param name="LastInvoiceId">Die Rechnung mit dieser Periode.</param>
/// <param name="LastIsFinal">Diese Periode ist eine Abschlussrechnung.</param>
public sealed record RentLineBillingDto(Guid RentAccountLineId, DateOnly BilledThrough, Guid LastInvoiceId, bool LastIsFinal);

/// <summary>Regeln von <see cref="ListRentLineBillings"/>, rein und getestet.</summary>
public static class RentLineBillingRules
{
    /// <summary>
    /// Je Position die späteste Periode: grösstes «bis»; bei gleichem «bis» die definitive Rechnung vor
    /// dem Entwurf, dann die höhere Nummer, dann die Id (feste Reihenfolge).
    /// </summary>
    /// <param name="periods">Die zählenden Perioden.</param>
    public static IReadOnlyList<BilledRentPeriodRow> Latest(IEnumerable<BilledRentPeriodRow> periods)
    {
        ArgumentNullException.ThrowIfNull(periods);
        return
        [
            .. periods
                .GroupBy(period => period.RentAccountLineId)
                .Select(group => group
                    .OrderByDescending(period => period.DateTo)
                    .ThenByDescending(period => period.Number.HasValue)
                    .ThenByDescending(period => period.Number ?? 0L)
                    .ThenByDescending(period => period.InvoiceId)
                    .First()),
        ];
    }
}

public sealed class ListRentLineBillingsHandler(
    IInvoiceSaveGuard billedPeriods,
    IInvoiceRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListRentLineBillings, IReadOnlyList<RentLineBillingDto>>
{
    public async Task<Result<IReadOnlyList<RentLineBillingDto>>> Handle(ListRentLineBillings query, CancellationToken cancellationToken)
    {
        var signedIn = InvoiceSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var ids = InvoiceSupport.Ids((query.RentAccountLineIds ?? []).Select(id => (Guid?)id));
        if (ids.Count > InvoiceSupport.MaxIds)
        {
            return Result.Fail(new ValidationError(nameof(query.RentAccountLineIds), InvoiceMessages.TooManyIds));
        }

        if (ids.Count == 0)
        {
            return Result.Ok<IReadOnlyList<RentLineBillingDto>>([]);
        }

        var periods = await billedPeriods.ListBilledRentPeriodsAsync(ids, Guid.Empty, cancellationToken).ConfigureAwait(false);
        if (periods.Count == 0)
        {
            return Result.Ok<IReadOnlyList<RentLineBillingDto>>([]);
        }

        // R-86: Jede gelesene Periode zählt; was eine Storno-Gutschrift freigegeben hat, liest die Sperre nicht (Reg. C-092).
        var latest = RentLineBillingRules.Latest(periods);
        var finals = await FinalPeriodsAsync(latest, cancellationToken).ConfigureAwait(false);

        var order = ids.Select((id, index) => (id, index)).ToDictionary(entry => entry.id, entry => entry.index);
        IReadOnlyList<RentLineBillingDto> result =
        [
            .. latest
                .OrderBy(period => order.GetValueOrDefault(period.RentAccountLineId, int.MaxValue))
                .Select(period => new RentLineBillingDto(
                    period.RentAccountLineId,
                    period.DateTo,
                    period.InvoiceId,
                    finals.Contains((period.InvoiceId, period.RentAccountLineId, period.DateTo)))),
        ];
        return Result.Ok(result);
    }

    /// <summary>Welche der gewählten Perioden als Abschlussrechnung fakturiert sind (Rechnung, Position, «bis»).</summary>
    private async Task<HashSet<(Guid InvoiceId, Guid RentAccountLineId, DateOnly DateTo)>> FinalPeriodsAsync(
        IReadOnlyList<BilledRentPeriodRow> latest,
        CancellationToken cancellationToken)
    {
        var finals = new HashSet<(Guid, Guid, DateOnly)>();
        foreach (var chunk in InvoiceSupport.Chunks(latest.Select(period => period.InvoiceId).Distinct()))
        {
            foreach (var invoice in await repository.ListWithLinesAsync([.. chunk.Select(InvoiceDocumentId.From)], cancellationToken).ConfigureAwait(false))
            {
                foreach (var period in invoice.Lines.SelectMany(line => line.Periods))
                {
                    if (period.IsFinalInvoice && period.RentAccountLineId is { } line)
                    {
                        finals.Add((invoice.Id.Value, line, period.DateTo));
                    }
                }
            }
        }

        return finals;
    }
}
