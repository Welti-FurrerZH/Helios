using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Rental.Jobs;

/// <summary>
/// Handler von <see cref="RefreshRentLineReferences"/> (R-27): gleicht die Anzeigekopien der nicht geschlossenen
/// Positionen mit dem Auftrag (Nummern, Daten, Bereich, Sparte, Dispositionsbereich, «Auftrag gelöscht»), dem
/// Dossier (Nummer) und dem Artikel (Art der Gruppe, Lagermiete, Seriennummer) ab. Geändert wird nur, was sich
/// unterscheidet; gespeichert je Block von höchstens 200 Positionen.
/// </summary>
/// <remarks>
/// Ohne Auftrag scheitert der Lauf. Ohne Namen bleibt die Dossiernummer, solange das Dossier dasselbe ist;
/// ohne Artikelstamm bleibt die Momentaufnahme des Artikels.
/// </remarks>
public sealed class RefreshRentLineReferencesHandler(
    IRentAccountLineRepository lines,
    IRentOrderDirectory orders,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IRentJobCheckpoint checkpoint,
    ICurrentUser currentUser,
    ILogger<RefreshRentLineReferencesHandler> logger)
    : ICommandHandler<RefreshRentLineReferences, RentJobResultDto>
{
    /// <summary>Höchstzahl der Blöcke eines Laufs (Schutz gegen eine Schleife; 75'000 Positionen brauchen 375).</summary>
    public const int MaxBatches = 2_000;

    public async Task<Result<RentJobResultDto>> Handle(RefreshRentLineReferences command, CancellationToken cancellationToken)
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

        int processed = 0, changed = 0, failed = 0;
        RentAccountLineId? after = null;
        for (var batchNumber = 0; batchNumber < MaxBatches; batchNumber++)
        {
            var batch = await lines.ListOpenForRefreshAsync(after, RentIntegrationSupport.MaxIds, cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            var last = batch[^1].Id;
            if (after is { } previous && last == previous)
            {
                break;
            }

            after = last;
            var tasks = await TaskReferencesAsync(batch, cancellationToken).ConfigureAwait(false);
            var dossierNumbers = await DossierNumbersAsync(tasks.Values, cancellationToken).ConfigureAwait(false);
            var snapshots = await ItemsAsync(batch, cancellationToken).ConfigureAwait(false);

            var changedInBatch = 0;
            foreach (var line in batch)
            {
                processed++;
                try
                {
                    if (Refresh(line, tasks, dossierNumbers, snapshots))
                    {
                        changedInBatch++;
                    }
                }
                catch (BusinessRuleViolationException exception)
                {
                    failed++;
                    logger.LogWarning("Anzeigekopien: Position {LineId} abgelehnt ({Rule}).", line.Id, exception.Rule);
                }
            }

            var saved = await checkpoint.CommitAsync(cancellationToken).ConfigureAwait(false);
            if (saved.IsFailed)
            {
                failed += changedInBatch;
                logger.LogError("Anzeigekopien: Ein Block von {Count} Positionen liess sich nicht speichern.", changedInBatch);
            }
            else
            {
                changed += changedInBatch;
            }

            if (batch.Count < RentIntegrationSupport.MaxIds)
            {
                break;
            }
        }

        logger.LogInformation("Anzeigekopien: {Processed} geprüft, {Changed} nachgeführt, {Failed} gescheitert.", processed, changed, failed);
        return Result.Ok(new RentJobResultDto(processed, changed, failed));
    }

    /// <summary>Führt die Kopien einer Position nach; <c>true</c>, wenn sich etwas geändert hat.</summary>
    internal static bool Refresh(
        RentAccountLine line,
        IReadOnlyDictionary<Guid, RentTaskReference> tasks,
        IReadOnlyDictionary<Guid, long?>? dossierNumbers,
        IReadOnlyDictionary<Guid, RentItemSnapshot>? snapshots)
    {
        var changed = false;
        if (tasks.TryGetValue(line.TaskId, out var task) && task.OrderId == line.OrderId)
        {
            var dossierId = task.DossierId is { } id && id != Guid.Empty ? id : (Guid?)null;
            long? dossierNumber = dossierId is null
                ? null
                : dossierNumbers is not null
                    ? dossierNumbers.TryGetValue(dossierId.Value, out var number) ? number : null
                    : dossierId == line.DossierId ? line.DossierNumber : null;
            var reference = new RentLineReference(
                line.OrderId,
                line.TaskId,
                line.PositionId,
                task.OrderNumber,
                task.OrderDate,
                task.TaskNumber,
                dossierId,
                dossierNumber,
                task.DepartmentId,
                task.BranchId,
                task.SchedulingDepartmentId,
                task.IsOrderDeleted);
            if (reference != line.Reference)
            {
                line.UpdateReferences(reference);
                changed = true;
            }
        }

        if (snapshots is not null && snapshots.TryGetValue(line.ItemId, out var item) && item != line.Item)
        {
            line.UpdateItem(item);
            changed = true;
        }

        return changed;
    }

    private async Task<Dictionary<Guid, RentTaskReference>> TaskReferencesAsync(IReadOnlyList<RentAccountLine> batch, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, RentTaskReference>();
        foreach (var chunk in RentIntegrationSupport.Chunks(batch.Select(line => line.TaskId)))
        {
            foreach (var task in await orders.GetTaskReferencesAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[task.TaskId] = task;
            }
        }

        return result;
    }

    private async Task<Dictionary<Guid, long?>?> DossierNumbersAsync(IEnumerable<RentTaskReference> tasks, CancellationToken cancellationToken)
    {
        if (!names.IsAvailable)
        {
            return null;
        }

        var result = new Dictionary<Guid, long?>();
        foreach (var chunk in RentIntegrationSupport.Chunks(tasks.Select(task => task.DossierId ?? Guid.Empty)))
        {
            foreach (var dossier in await names.GetDossiersAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[dossier.Id] = dossier.Number;
            }
        }

        return result;
    }

    private async Task<Dictionary<Guid, RentItemSnapshot>?> ItemsAsync(IReadOnlyList<RentAccountLine> batch, CancellationToken cancellationToken)
    {
        if (!items.IsAvailable)
        {
            return null;
        }

        var result = new Dictionary<Guid, RentItemSnapshot>();
        foreach (var chunk in RentIntegrationSupport.Chunks(batch.Select(line => line.ItemId)))
        {
            foreach (var item in await items.GetManyAsync(chunk, RentIntegrationSupport.Language, cancellationToken).ConfigureAwait(false))
            {
                result[item.Id] = new RentItemSnapshot(item.Id, item.GroupTypeNumber, item.IsWarehouseRent, item.HasSerialNumbers);
            }
        }

        return result;
    }
}
