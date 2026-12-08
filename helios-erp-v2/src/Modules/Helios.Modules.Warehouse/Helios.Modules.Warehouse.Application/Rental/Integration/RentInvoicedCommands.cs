using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Rental.Integration;

/// <summary>
/// Nachmeldung der Rechnung (Angebot <see cref="ConfirmRentInvoiced"/>, Entwurf «Mietkonto» 4.7, R-40 bis
/// R-42): je Position das späteste gemeldete «bis» und die Rechnung; geschlossen wird mit Grund
/// «Abschlussrechnung», wenn eine Periode «Abschlussrechnung» trägt oder die Position ganz zurückgegeben ist
/// und das «bis» die letzte Rückgabe erreicht. Wiederholbar; unbekannte Positionen werden gezählt und
/// übergangen. Nur Anmeldung (V M-9).
/// </summary>
public sealed class ConfirmRentInvoicedHandler(
    IRentAccountLineRepository lines,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<ConfirmRentInvoicedHandler> logger)
    : ICommandHandler<ConfirmRentInvoiced>
{
    public async Task<Result> Handle(ConfirmRentInvoiced command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail(new UnauthorizedError());
        }

        if (command.InvoiceId == Guid.Empty)
        {
            return Result.Fail(new ValidationError(nameof(ConfirmRentInvoiced.InvoiceId), "Die Rechnung ist ein Pflichtfeld."));
        }

        var periods = (command.Periods ?? [])
            .Where(period => period is not null && period.RentAccountLineId != Guid.Empty && period.DateTo != default)
            .GroupBy(period => period.RentAccountLineId)
            .ToDictionary(group => group.Key, group => group.ToList());
        if (periods.Count == 0)
        {
            return Result.Ok();
        }

        var now = clock.UtcNow;
        var found = 0;
        foreach (var chunk in RentIntegrationSupport.Chunks(periods.Keys))
        {
            var loaded = await lines.ListWithEntriesAsync(chunk.Select(RentAccountLineId.From).ToList(), cancellationToken).ConfigureAwait(false);
            foreach (var line in loaded)
            {
                if (!periods.TryGetValue(line.Id.Value, out var linePeriods))
                {
                    continue;
                }

                found++;
                var through = linePeriods.Max(period => period.DateTo);
                line.ConfirmInvoiced(command.InvoiceId, through, Closes(line, linePeriods, through), now);
            }
        }

        var unknown = periods.Count - found;
        if (unknown > 0)
        {
            logger.LogWarning(
                "Nachmeldung der Rechnung {InvoiceId}: {UnknownCount} von {LineCount} Positionen sind dem Mietkonto unbekannt und wurden übergangen.",
                command.InvoiceId,
                unknown,
                periods.Count);
        }

        return Result.Ok();
    }

    /// <summary>
    /// R-41: schliesst bei einer Periode «Abschlussrechnung» oder wenn die Position ganz zurückgegeben ist (Saldo ≤ 0)
    /// und das späteste «bis» die letzte Rückgabe erreicht (<see cref="RentLineRules.ClosesOnInvoice"/>). Das Original
    /// schliesst schon, wenn die Position beim Speichern ganz zurückgegeben ist, ohne Blick auf «bis».
    /// </summary>
    internal static bool Closes(RentAccountLine line, IReadOnlyCollection<RentInvoicedPeriodInput> periods, DateOnly through) =>
        RentLineRules.ClosesOnInvoice(
            periods.Any(period => period.IsFinalInvoice),
            line.Balance,
            RentBalance.LastReturn(RentBalance.MovementsOf(line.Entries)),
            through);
}

/// <summary>
/// Nachmeldung einer definitiven Storno-Gutschrift (Angebot <see cref="ReleaseRentInvoiced"/>, Reg. C-092, Entscheid
/// 08.12.2026): je Position gehen «fakturiert bis» und eine Abschlussrechnung einer stornierten Rechnung zurück
/// (<see cref="RentAccountLine.ReleaseInvoiced"/>). Die nächste Rechnung bzw. Serie verrechnet die Perioden wieder; die
/// Sperre gegen Doppelfaktura bleibt bei der Rechnung. Wiederholbar; unbekannte Positionen werden gezählt und
/// übergangen. Nur Anmeldung (V M-9). Das Original gibt nichts frei.
/// </summary>
/// <remarks>
/// Berichtigt (Nachprüfung ST, offen 1 und 3): Die Rechnung schickt je Position alle freien Perioden mit ihrer
/// stornierten Rechnung und dem Kennzeichen «übernommene verbuchte Rechnung»; leere Rechnung heisst
/// <see cref="ReleaseRentInvoiced.InvoiceId"/>. Das Ergebnis zählt die freien Perioden dieser Rechnung, die noch vor
/// «fakturiert bis» liegen (<see cref="RentAccountLine.IsStillBilled"/>): Sie werden nicht von selbst wieder angeboten,
/// und die Rechnung warnt an der Gutschrift.
/// </remarks>
public sealed class ReleaseRentInvoicedHandler(
    IRentAccountLineRepository lines,
    ICurrentUser currentUser,
    ILogger<ReleaseRentInvoicedHandler> logger)
    : ICommandHandler<ReleaseRentInvoiced, RentReleaseResultDto>
{
    public async Task<Result<RentReleaseResultDto>> Handle(ReleaseRentInvoiced command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<RentReleaseResultDto>(new UnauthorizedError());
        }

        if (command.InvoiceId == Guid.Empty)
        {
            return Result.Fail<RentReleaseResultDto>(new ValidationError(nameof(ReleaseRentInvoiced.InvoiceId), "Die Rechnung ist ein Pflichtfeld."));
        }

        var periods = (command.Periods ?? [])
            .Where(period => period is not null && period.RentAccountLineId != Guid.Empty && period.DateFrom != default && period.DateFrom <= period.DateTo)
            .GroupBy(period => period.RentAccountLineId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(period => new RentReleasedPeriod(
                        period.DateFrom,
                        period.DateTo,
                        period.InvoiceId is { } invoice && invoice != Guid.Empty ? invoice : command.InvoiceId,
                        period.IsLegacyBooked))
                    .Distinct()
                    .ToList());
        if (periods.Count == 0)
        {
            return Result.Ok(new RentReleaseResultDto(0, 0));
        }

        var found = 0;
        var changed = 0;
        var stillBilled = 0;
        foreach (var chunk in RentIntegrationSupport.Chunks(periods.Keys))
        {
            var loaded = await lines.ListWithEntriesAsync(chunk.Select(RentAccountLineId.From).ToList(), cancellationToken).ConfigureAwait(false);
            foreach (var line in loaded)
            {
                if (!periods.TryGetValue(line.Id.Value, out var linePeriods))
                {
                    continue;
                }

                found++;
                if (line.ReleaseInvoiced(linePeriods))
                {
                    changed++;
                }

                stillBilled += linePeriods.Count(period => period.InvoiceId == command.InvoiceId && line.IsStillBilled(period));
            }
        }

        var unknown = periods.Count - found;
        if (unknown > 0)
        {
            logger.LogWarning(
                "Freigabe der Rechnung {InvoiceId}: {UnknownCount} von {LineCount} Positionen sind dem Mietkonto unbekannt und wurden übergangen.",
                command.InvoiceId,
                unknown,
                periods.Count);
        }

        if (stillBilled > 0)
        {
            logger.LogWarning(
                "Freigabe der Rechnung {InvoiceId}: {StillBilledCount} freie Perioden liegen noch vor «fakturiert bis» und werden nicht von selbst angeboten.",
                command.InvoiceId,
                stillBilled);
        }

        logger.LogInformation(
            "Freigabe der Rechnung {InvoiceId} (Storno-Gutschrift): {ChangedCount} von {LineCount} Positionen nachgeführt.",
            command.InvoiceId,
            changed,
            periods.Count);
        return Result.Ok(new RentReleaseResultDto(changed, stillBilled));
    }
}
