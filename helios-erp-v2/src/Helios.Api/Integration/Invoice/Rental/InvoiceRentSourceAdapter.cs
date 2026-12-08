using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using MediatR;

namespace Helios.Api.Integration.Invoice.Rental;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceRentSource"/> (P-R10, Rechnung → Mietkonto; Gesamtplan 3.6): offene
/// Perioden über <see cref="ListOpenRentPeriods"/>, Nachmeldung über <see cref="ConfirmRentInvoiced"/>,
/// offene Mietartikel über <see cref="GetDossierRentFacts"/>, Freigabe einer Storno-Gutschrift (Reg. C-092) über
/// <see cref="ReleaseRentInvoiced"/>. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// <para>
/// Mehr als 200 Aufträge gehen in Teilen an das Mietkonto, die Ergebnisse aneinander; <see cref="RentPeriodDto"/>
/// wird Feld für Feld zu <see cref="RentPeriodLine"/>. Die Perioden kennen kein <c>Result</c>: Ein Fehler bricht
/// mit einer Ausnahme ab (<see cref="InvoiceIntegrationFailure"/>), statt still «keine Perioden» zu melden.
/// </para>
/// <para>
/// Nachmeldung und Freigabe reichen Fehler unverändert zurück und sind wiederholbar (ME R-41, Reg. C-092); beide
/// schicken alle Perioden in einem Aufruf, das Mietkonto liest die Positionen in Teilen zu 200. Offene Mietartikel
/// sind bei einem Fehler «unbekannt» (<c>null</c>).
/// </para>
/// </remarks>
internal sealed class InvoiceRentSourceAdapter(ISender sender) : IInvoiceRentSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<RentPeriodLine>> ListOpenPeriodsAsync(
        Guid dossierId,
        IReadOnlyCollection<Guid>? orderIds,
        DateOnly periodEnd,
        CancellationToken cancellationToken)
    {
        // Ohne Aufträge: ein Aufruf für das ganze Dossier; sonst je 200 Aufträge einer.
        var parts = orderIds is null
            ? new IReadOnlyList<Guid>?[] { null }
            : [.. InvoiceIntegrationIds.Chunks(orderIds)];

        var result = new List<RentPeriodLine>();
        foreach (var part in parts)
        {
            var periods = await sender.Send(new ListOpenRentPeriods(dossierId, part, periodEnd), cancellationToken);
            if (periods.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListOpenRentPeriods), periods);
            }

            result.AddRange(periods.Value.Select(period => new RentPeriodLine(
                period.OrderId,
                period.TaskId,
                period.RentAccountLineId,
                period.ItemId,
                period.Quantity,
                period.Period,
                period.DateFrom,
                period.DateTo,
                period.IsFinalInvoice,
                period.HasReturns,
                period.FixedPricePerPeriod)));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<Result> ConfirmInvoicedAsync(Guid invoiceId, IReadOnlyCollection<InvoicedRentPeriod> periods, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(periods);

        var confirmed = await sender.Send(
            new ConfirmRentInvoiced(
                invoiceId,
                [
                    .. periods.Select(period => new RentInvoicedPeriodInput(
                        period.RentAccountLineId,
                        period.Quantity,
                        period.Period,
                        period.DateFrom,
                        period.DateTo,
                        period.IsFinalInvoice)),
                ]),
            cancellationToken);
        return confirmed.IsFailed ? Result.Fail(confirmed.Errors) : Result.Ok();
    }

    /// <inheritdoc />
    public async Task<bool?> HasOpenRentItemsAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        var facts = await sender.Send(new GetDossierRentFacts(dossierId), cancellationToken);
        return facts.IsSuccess ? facts.Value.HasOpenRentItems : null;
    }

    /// <inheritdoc />
    public async Task<Result<RentReleaseOutcome>> ReleaseCreditedAsync(Guid invoiceId, IReadOnlyCollection<ReleasedRentPeriod> periods, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(periods);

        var released = await sender.Send(
            new ReleaseRentInvoiced(
                invoiceId,
                [
                    .. periods.Select(period => new RentReleasedPeriodInput(
                        period.RentAccountLineId,
                        period.DateFrom,
                        period.DateTo,
                        period.InvoiceId,
                        period.IsLegacyBooked)),
                ]),
            cancellationToken);
        return released.IsFailed
            ? Result.Fail<RentReleaseOutcome>(released.Errors)
            : Result.Ok(new RentReleaseOutcome(released.Value.ChangedLineCount, released.Value.StillBilledCount));
    }
}
