using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Jobs;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Jobs;

/// <summary>
/// Umsetzung von <see cref="IRentJobCheckpoint"/>: speichert, was im Kontext des Lagers offen ist, und vergisst
/// danach alle verfolgten Objekte (Muster <c>SeriesRunCheckpoint</c>, hier mit <c>ChangeTracker.Clear()</c>).
/// </summary>
internal sealed class RentJobCheckpoint(WarehouseDbContext context) : IRentJobCheckpoint
{
    /// <summary>Regel des Fehlers, wenn ein Zwischenstand nicht gespeichert werden kann.</summary>
    public const string CheckpointFailedRule = "warehouse.rent.job_checkpoint_failed";

    public async Task<Result> CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            context.ChangeTracker.Clear();
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            context.ChangeTracker.Clear();
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Die Meldung nennt keine Einzelheiten der Datenbank; der Lauf protokolliert nur Anzahlen.
            context.ChangeTracker.Clear();
            var error = new BusinessRuleError(CheckpointFailedRule, "Der Zwischenstand des Nachtlaufs liess sich nicht speichern.");
            error.WithMetadata(BusinessRuleError.RuleMetadataKey, CheckpointFailedRule);
            return Result.Fail(error);
        }
    }

    public void Discard() => context.ChangeTracker.Clear();
}
