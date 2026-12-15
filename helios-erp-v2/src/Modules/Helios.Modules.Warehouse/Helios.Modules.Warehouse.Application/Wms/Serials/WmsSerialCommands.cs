using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Serials;

// Befehle zu Etiketten (Entwurf «WMS-Kern» WR-25, 8.5; Teil 2 WR-M60): Nummern reservieren, «gedruckt» setzen.
// Recht «Kundenartikel bearbeiten» (4.9).

/// <summary>Gemeinsame Hilfen der Seriennummer-Befehle.</summary>
internal static class WmsSerialCommandSupport
{
    /// <summary>Die Ids der Seriennummern, deren Lagerkunde der Benutzer sieht (WR-03), in Blöcken zu 500.</summary>
    public static async Task<IReadOnlyList<Guid>> VisibleSerialIdsAsync(
        IWmsScanLookup lookup,
        IWmsClientDirectory clients,
        IReadOnlyCollection<Guid> serialIds,
        CancellationToken cancellationToken)
    {
        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<Guid>(serialIds.Count);
        foreach (var chunk in serialIds.Distinct().Chunk(WmsSerialLimits.ChunkSize))
        {
            var found = await lookup.FindManyAsync(chunk, cancellationToken).ConfigureAwait(false);
            result.AddRange(found.Where(code => WmsSerialAccess.CanSee(visible, code.ClientId)).Select(code => code.SerialId));
        }

        return result;
    }
}

// ---------------------------------------------------------------------------
// Etikettennummern reservieren
// ---------------------------------------------------------------------------

/// <summary>
/// Etikettennummern reservieren (WR-25; berichtigt F-WK-23): <paramref name="Count"/> (1 bis 1000) Nummern
/// «‹Nummer des Lagerkunden, 8 Stellen›-‹Zähler, 8 Stellen›» aus dem Zähler <c>wms-serial-label:‹Nr›</c>; reserviert,
/// noch nicht erfasst (erfasst wird beim ersten Einlagern bzw. mit «Seriennummern erfassen»).
/// </summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="Count">Anzahl.</param>
public sealed record ReserveSerialLabelNumbers(Guid ClientId, int Count) : ICommand<IReadOnlyList<string>>;

/// <summary>Prüft die Form.</summary>
public sealed class ReserveSerialLabelNumbersValidator : AbstractValidator<ReserveSerialLabelNumbers>
{
    /// <summary>Höchstens so viele Nummern je Aufruf.</summary>
    public const int MaxCount = 1_000;

    /// <summary>Regeln.</summary>
    public ReserveSerialLabelNumbersValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty();
        RuleFor(command => command.Count).InclusiveBetween(1, MaxCount);
    }
}

/// <summary>Reserviert die Nummern über <see cref="IWmsCounter"/> (eigene Sperre des Zählers, speichert mit dem Befehl).</summary>
public sealed class ReserveSerialLabelNumbersHandler(IWmsCounter counter, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<ReserveSerialLabelNumbers, IReadOnlyList<string>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<string>>> Handle(ReserveSerialLabelNumbers command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var permission = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsEdit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (command.Count is < 1 or > ReserveSerialLabelNumbersValidator.MaxCount)
        {
            return Result.Fail(WarehouseErrors.Rule(
                WmsRuleNames.SerialLabelCount,
                $"Es lassen sich 1 bis {ReserveSerialLabelNumbersValidator.MaxCount} Etikettennummern auf einmal reservieren."));
        }

        var client = await clients.GetAsync(command.ClientId, cancellationToken).ConfigureAwait(false);
        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsDeleted || !WmsSerialAccess.CanSee(visible, client.Id))
        {
            return Result.Fail(WmsSerialAccess.ClientNotFound(command.ClientId));
        }

        try
        {
            var numbers = await counter.ReserveSerialLabelsAsync(client.Number, command.Count, cancellationToken).ConfigureAwait(false);
            return Result.Ok(numbers);
        }
        catch (Helios.Shared.Domain.Exceptions.DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Etikett gedruckt
// ---------------------------------------------------------------------------

/// <summary>
/// «Etikett gedruckt» setzen (Teil 2 WR-M60): für die sichtbaren Seriennummern der Liste (1 bis 1000); Ergebnis =
/// Zahl der geänderten (schon gedruckte zählen nicht).
/// </summary>
/// <param name="SerialIds">Die Seriennummern.</param>
public sealed record MarkSerialsPrinted(IReadOnlyList<Guid> SerialIds) : ICommand<int>;

/// <summary>Prüft die Form.</summary>
public sealed class MarkSerialsPrintedValidator : AbstractValidator<MarkSerialsPrinted>
{
    /// <summary>Regeln.</summary>
    public MarkSerialsPrintedValidator() => WmsSerialAccess.ValidIds(RuleFor(command => command.SerialIds));
}

/// <summary>Setzt das Kennzeichen über <see cref="IWmsSerialReader.MarkPrintedAsync"/> (verfolgt, speichert mit dem Befehl).</summary>
public sealed class MarkSerialsPrintedHandler(
    IWmsSerialReader reader,
    IWmsScanLookup lookup,
    IWmsClientDirectory clients,
    ICurrentUser currentUser)
    : ICommandHandler<MarkSerialsPrinted, int>
{
    /// <inheritdoc />
    public async Task<Result<int>> Handle(MarkSerialsPrinted command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var permission = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsEdit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var allowed = await WmsSerialCommandSupport.VisibleSerialIdsAsync(lookup, clients, command.SerialIds, cancellationToken).ConfigureAwait(false);
        return allowed.Count == 0
            ? Result.Ok(0)
            : Result.Ok(await reader.MarkPrintedAsync(allowed, cancellationToken).ConfigureAwait(false));
    }
}
