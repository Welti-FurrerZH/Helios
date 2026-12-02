using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Rental.Jobs;

/// <summary>
/// Handler von <see cref="RunRentAutoClose"/> (R-46 bis R-49): bucht den Saldo der ausgewählten Positionen als
/// «automatische Rücknahme» zurück und schliesst sie. Scheitert eine Position, laufen die übrigen; gespeichert
/// wird je Block von höchstens 200 Positionen.
/// </summary>
/// <remarks>
/// Auswahl (R-46): Positionen mit Auftragsposition, Artikelgruppe Art 3 ohne Lagermiete, Artikel ohne
/// Seriennummer, Saldo &gt; 0, auch geschlossene; die Auftragsposition muss laut Auftrag bestehen und nicht
/// gelöscht sein. Valuta (R-47) ist die späteste Valuta des Journals + 1 Tag, ohne Journal der Eingang + 1 Tag.
/// </remarks>
public sealed class RunRentAutoCloseHandler(
    IRentIntegrationReadStore store,
    IRentAccountLineRepository lines,
    IRentOrderDirectory orders,
    IRentJobCheckpoint checkpoint,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<RunRentAutoCloseHandler> logger)
    : ICommandHandler<RunRentAutoClose, RentJobResultDto>
{
    /// <summary>Höchstzahl der Kandidaten eines Laufs; der Rest folgt in der nächsten Nacht.</summary>
    public const int MaxCandidates = 100_000;

    public async Task<Result<RentJobResultDto>> Handle(RunRentAutoClose command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var allowed = RentalJobPermissions.Check(currentUser);
        if (allowed.IsFailed)
        {
            return Result.Fail<RentJobResultDto>(allowed.Errors);
        }

        if (!orders.IsAvailable)
        {
            return Result.Fail<RentJobResultDto>(IntegrationErrors.Unavailable(RentIntegrationSupport.OrderDirectoryPort));
        }

        var candidates = await store.ListAutoCloseCandidateIdsAsync(MaxCandidates, cancellationToken).ConfigureAwait(false);
        int processed = 0, changed = 0, failed = 0;
        foreach (var chunk in RentIntegrationSupport.Chunks(candidates))
        {
            var loaded = await lines.ListWithEntriesAsync(chunk.Select(RentAccountLineId.From).ToList(), cancellationToken).ConfigureAwait(false);
            var positions = await PositionsAsync(loaded, cancellationToken).ConfigureAwait(false);
            var now = clock.UtcNow;
            var changedInChunk = 0;
            foreach (var line in loaded)
            {
                processed++;
                if (!RentLineRules.IsAutoCloseCandidate(line)
                    || line.PositionId is not { } positionId
                    || !positions.TryGetValue(positionId, out var position)
                    || position.IsDeleted)
                {
                    continue;
                }

                try
                {
                    line.AutoReturn(RentLineRules.AutoReturnValueDate(RentBalance.LatestValueDate(line.Entries), line.EnteredAt), now);
                    changedInChunk++;
                }
                catch (BusinessRuleViolationException exception)
                {
                    failed++;
                    logger.LogWarning("Automatisch schliessen {RunDate}: Position {LineId} abgelehnt ({Rule}).", command.RunDate, line.Id, exception.Rule);
                }
            }

            var saved = await checkpoint.CommitAsync(cancellationToken).ConfigureAwait(false);
            if (saved.IsFailed)
            {
                failed += changedInChunk;
                logger.LogError("Automatisch schliessen {RunDate}: Ein Block von {Count} Positionen liess sich nicht speichern.", command.RunDate, changedInChunk);
                continue;
            }

            changed += changedInChunk;
        }

        logger.LogInformation(
            "Automatisch schliessen {RunDate}: {Processed} geprüft, {Changed} geschlossen, {Failed} gescheitert.",
            command.RunDate,
            processed,
            changed,
            failed);
        return Result.Ok(new RentJobResultDto(processed, changed, failed));
    }

    private async Task<Dictionary<Guid, RentPositionReference>> PositionsAsync(IReadOnlyList<RentAccountLine> loaded, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, RentPositionReference>();
        foreach (var chunk in RentIntegrationSupport.Chunks(loaded.Select(line => line.PositionId ?? Guid.Empty)))
        {
            foreach (var position in await orders.GetPositionsAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[position.PositionId] = position;
            }
        }

        return result;
    }
}
