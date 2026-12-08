using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Rental.Integration;

/// <summary>
/// Periodenquelle der Rechnung (Angebot <see cref="ListOpenRentPeriods"/>, Entwurf «Mietkonto» 4.6, Reg.
/// C-078): eine Regel für Einzelrechnung und Serie, ohne Nebenwirkung (R-38). Nur Anmeldung (V M-9).
/// </summary>
/// <remarks>
/// <para>
/// Positionen (R-30): alle nicht geschlossenen Positionen beider Kontoarten der nicht gelöschten Aufträge
/// des Dossiers laut Auftrag (über <see cref="IRentOrderDirectory"/>, nie die Anzeigekopie), wahlweise nur
/// der genannten Aufträge (höchstens 200). Ob eine Position etwas zu fakturieren hat (Saldo &gt; 0 oder
/// Mietende nach dem fakturierten Ende), entscheidet <see cref="RentPeriodCalculator"/>.
/// </para>
/// <para>
/// Fakturiert bis (R-31, Gesamtplan 3.6) ist das Späteste aus <c>LegacyBilledThrough</c>,
/// <c>LastInvoicedThrough</c> und dem «bis», das die Rechnung über <see cref="IRentInvoicedPeriods"/>
/// meldet (auch Entwürfe). Ohne diesen Port gelten nur die beiden ersten (Entwurf 6.1). Reg. C-092: Perioden, die
/// eine Storno-Gutschrift freigegeben hat, meldet die Rechnung nicht mehr, und die beiden eigenen Felder gehen mit
/// der Nachmeldung der Gutschrift zurück (<see cref="ReleaseRentInvoiced"/>); die Perioden werden wieder angeboten.
/// </para>
/// <para>
/// Reg. C-091: Jede Periode trägt den «Festpreis je Periode» ihrer Position; die Menge bleibt die tatsächliche. Wie
/// die Rechnung daraus Festpreis × Periodenzahl macht, entscheidet sie (R-39: Preis bleibt bei der Rechnung).
/// </para>
/// </remarks>
public sealed class ListOpenRentPeriodsHandler(
    IRentIntegrationReadStore store,
    IRentOrderDirectory orders,
    IRentInvoicedPeriods invoicedPeriods,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<ListOpenRentPeriods, IReadOnlyList<RentPeriodDto>>
{
    public async Task<Result<IReadOnlyList<RentPeriodDto>>> Handle(ListOpenRentPeriods query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<RentPeriodDto>>(new UnauthorizedError());
        }

        if (query.OrderIds is { Count: > RentIntegrationSupport.MaxIds })
        {
            return Result.Fail<IReadOnlyList<RentPeriodDto>>(
                RentIntegrationSupport.TooManyIds(nameof(ListOpenRentPeriods.OrderIds), query.OrderIds.Count));
        }

        var orderIds = await RentIntegrationSupport.OrdersOfDossierAsync(orders, query.DossierId, query.OrderIds, cancellationToken)
            .ConfigureAwait(false);
        if (orderIds.IsFailed)
        {
            return Result.Fail<IReadOnlyList<RentPeriodDto>>(orderIds.Errors);
        }

        if (orderIds.Value.Count == 0)
        {
            return Result.Ok<IReadOnlyList<RentPeriodDto>>([]);
        }

        var sources = await store.ListPeriodSourcesAsync(orderIds.Value, cancellationToken).ConfigureAwait(false);
        if (sources.Count == 0)
        {
            return Result.Ok<IReadOnlyList<RentPeriodDto>>([]);
        }

        var billed = await BilledThroughAsync(sources.Select(source => source.LineId), cancellationToken).ConfigureAwait(false);

        var periods = new List<RentPeriodDto>();
        foreach (var source in sources.OrderBy(s => s.OrderNumber).ThenBy(s => s.TaskNumber).ThenBy(s => s.EnteredAt).ThenBy(s => s.LineId))
        {
            var input = RentPeriodSources.ToInput(
                source,
                billed.TryGetValue(source.LineId, out var fromInvoices) ? fromInvoices : null,
                query.PeriodEnd,
                clock.SwissTimeZone);
            foreach (var segment in RentPeriodCalculator.Calculate(input))
            {
                periods.Add(new RentPeriodDto(
                    source.OrderId,
                    source.TaskId,
                    source.LineId,
                    source.ItemId,
                    segment.Quantity,
                    segment.Period,
                    segment.DateFrom,
                    segment.DateTo,
                    segment.IsFinal,
                    segment.HasReturns,
                    source.FixedPricePerPeriod));
            }
        }

        return Result.Ok<IReadOnlyList<RentPeriodDto>>(periods);
    }

    private async Task<Dictionary<Guid, DateOnly>> BilledThroughAsync(IEnumerable<Guid> lineIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, DateOnly>();
        if (!invoicedPeriods.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in RentIntegrationSupport.Chunks(lineIds))
        {
            foreach (var billing in await invoicedPeriods.GetAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                if (!result.TryGetValue(billing.RentAccountLineId, out var known) || billing.BilledThrough > known)
                {
                    result[billing.RentAccountLineId] = billing.BilledThrough;
                }
            }
        }

        return result;
    }
}

/// <summary>Überführt eine Position der Lesesicht in die Eingabe der reinen Periodenrechnung (4.6, 4.14).</summary>
public static class RentPeriodSources
{
    /// <summary>
    /// Eingabe für <see cref="RentPeriodCalculator"/>: Raster nach Lagermiete (R-33), Eingang in Schweizer
    /// Zeit, fakturiert bis als Spätestes der drei Quellen (R-31), das Journal als Bewegungen mit Vorzeichen
    /// (Lieferung +, Rücknahme, Verkauf und automatische Rücknahme −; eine übernommene Korrekturbuchung
    /// mit negativer Menge kehrt das Vorzeichen um).
    /// </summary>
    /// <param name="source">Die Position.</param>
    /// <param name="fromInvoices">Spätestes «bis» auf nicht gelöschten Rechnungen, sonst <c>null</c>.</param>
    /// <param name="periodEnd">Periodenende <c>E</c>.</param>
    /// <param name="swissTimeZone">Zeitzone für das Datum des Eingangs.</param>
    /// <returns>Die Eingabe der Periodenrechnung.</returns>
    public static RentPeriodInput ToInput(RentPeriodSourceRow source, DateOnly? fromInvoices, DateOnly periodEnd, TimeZoneInfo swissTimeZone)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(swissTimeZone);

        var enteredOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(source.EnteredAt, swissTimeZone).DateTime);
        var movements = source.Movements
            .OrderBy(movement => movement.ValueDate)
            .Select(movement =>
            {
                var signed = movement.MoveType == RentMoveType.Delivery ? movement.Quantity : -movement.Quantity;
                return new RentMovement(movement.ValueDate, signed, signed < 0);
            })
            .ToList();

        return new RentPeriodInput(
            source.IsWarehouseRent ? RentGridKind.Month : RentGridKind.HalfMonth,
            enteredOn,
            RentalValues.Latest(source.LegacyBilledThrough, source.LastInvoicedThrough, fromInvoices),
            periodEnd,
            movements);
    }
}
