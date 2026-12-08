using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Application.Rental;

/// <summary>
/// Was eine definitive Storno-Gutschrift dem Mietkonto als frei meldet (Reg. C-092; Nachprüfung ST, offen 1 bis 3),
/// gemeinsam für das Abschliessen (<see cref="InvoiceFinalizer"/>) und den Abgleich 5.10.
/// </summary>
/// <remarks>
/// <para>
/// Gemeldet werden je betroffene Mietkonto-Position alle Perioden, die definitive Storno-Gutschriften freigegeben haben
/// (<see cref="IInvoiceSaveGuard.ListReleasedRentPeriodsAsync"/>, über den Index der Mietkonto-Position), nicht nur die
/// der eben gebuchten Gutschrift, je mit ihrer stornierten Rechnung und dem Kennzeichen «übernommene verbuchte
/// Rechnung». Bisher trug die Freigabe nur die Perioden der eigenen Rechnung; wurden zwei Rechnungen derselben Position
/// storniert, blieb «fakturiert bis» im Mietkonto je nach Reihenfolge auf der älteren stehen.
/// </para>
/// <para>
/// Ausgelassen wird eine freie Periode, die eine andere Rechnung inzwischen wieder hält (gleiche Position, gleiches
/// «von» und «bis», <see cref="IInvoiceSaveGuard.ListBilledRentPeriodsAsync"/>): Sie ist neu verrechnet, und das
/// Mietkonto darf nicht über sie zurückgehen. Die Perioden der Gutschrift selbst stehen immer in der Meldung
/// (<see cref="InvoiceLinks.CreditedRentPeriods"/>), auch ohne Umsetzung der Abfrage.
/// </para>
/// </remarks>
internal static class RentReleasePlan
{
    /// <summary>Die freien Perioden für die Nachmeldung der Gutschrift <paramref name="creditNote"/>; leer, wenn sie nichts freigibt.</summary>
    /// <param name="repository">Liest die stornierte Rechnung mit ihren Positionen.</param>
    /// <param name="guard">Abfragen der Sperre; <c>null</c>: nur die Perioden der Gutschrift, ohne Abgleich mit anderen Rechnungen.</param>
    /// <param name="creditNote">Die definitive Gutschrift mit ihren Positionen.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public static async Task<IReadOnlyList<ReleasedRentPeriod>> ForAsync(
        IInvoiceRepository repository,
        IInvoiceSaveGuard? guard,
        InvoiceDocument creditNote,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(creditNote);
        if (!InvoiceLinks.FreesRentPeriods(creditNote) || InvoiceLinks.RentPeriodKeys(creditNote).Count == 0)
        {
            return [];
        }

        var source = await repository.GetWithLinesAsync(InvoiceDocumentId.From(creditNote.SourceInvoiceId!.Value), cancellationToken).ConfigureAwait(false);
        var own = InvoiceLinks.CreditedRentPeriods(creditNote, source);
        if (source is null || own.Count == 0)
        {
            return [];
        }

        var periods = new List<ReleasedRentPeriod>(
            own.Select(key => new ReleasedRentPeriod(key.RentAccountLineId, key.DateFrom, key.DateTo, source.Id.Value, source.IsLegacy)));
        if (guard is null)
        {
            return periods;
        }

        IReadOnlyCollection<Guid> lines = [.. own.Select(key => key.RentAccountLineId).Distinct()];
        var released = await guard.ListReleasedRentPeriodsAsync(lines, cancellationToken).ConfigureAwait(false);
        periods.AddRange(released
            .Where(row => lines.Contains(row.RentAccountLineId))
            .Select(row => new ReleasedRentPeriod(row.RentAccountLineId, row.DateFrom, row.DateTo, row.InvoiceId, row.IsLegacy)));

        var held = (await guard.ListBilledRentPeriodsAsync(lines, creditNote.Id.Value, cancellationToken).ConfigureAwait(false))
            .Select(row => new RentPeriodKey(row.RentAccountLineId, row.DateFrom, row.DateTo))
            .ToHashSet();
        return
        [
            .. periods
                .Where(period => !held.Contains(new RentPeriodKey(period.RentAccountLineId, period.DateFrom, period.DateTo)))
                .Distinct()
                .OrderBy(period => period.RentAccountLineId)
                .ThenBy(period => period.DateFrom)
                .ThenBy(period => period.InvoiceId),
        ];
    }
}
