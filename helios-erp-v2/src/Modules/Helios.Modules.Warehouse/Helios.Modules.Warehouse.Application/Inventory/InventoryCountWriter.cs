using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Inventory;

/// <summary>Eine Zählung (Maske «Zählung erfassen», später der Scanner).</summary>
/// <param name="LocationId">Gezählter Ort: Fach, Container oder Liftvan.</param>
/// <param name="ItemId">Gezählter Artikel.</param>
/// <param name="Quantity">Gezählte Menge ab 0, höchstens zwei Nachkommastellen.</param>
/// <param name="SerialNumber">Seriennummer; je Lauf einmal (R-L41).</param>
public sealed record InventoryCountInput(Guid LocationId, Guid ItemId, decimal Quantity, string? SerialNumber);

/// <summary>
/// Andockstelle für Zählungen, die nicht aus der Maske kommen (Entwurf «Lager» 6.6; später der Scanner des WMS):
/// dieselben Regeln wie «Zählung erfassen» (R-L41), ohne Benutzer der Sitzung und ohne Rechteprüfung. Der
/// Aufrufer hat Recht und Bereich geprüft und speichert selbst (eine Speicherung je Befehl).
/// </summary>
/// <remarks>
/// Abweichung von der Signatur im Entwurf (dort <c>Task</c> ohne Ergebnis): Eine Zählung kann an einer Regel
/// scheitern, und der Aufrufer muss das auswerten, bevor er speichert. Darum ein <see cref="Result{TValue}"/> wie bei
/// <c>IStockBookingService</c> – der Scanner wertet es aus und speichert nur bei Erfolg.
/// </remarks>
public interface IInventoryCountWriter
{
    /// <summary>
    /// Fügt dem Lauf die Zählungen an: alle oder keine, 1 bis <see cref="InventoryLimits.MaxCountsPerCall"/> je
    /// Aufruf (ein grösserer Stapel wird abgelehnt; der Aufrufer teilt ihn auf).
    /// </summary>
    /// <param name="runId">Der Lauf.</param>
    /// <param name="counts">Die Zählungen.</param>
    /// <param name="userId">Zählender Benutzer.</param>
    /// <param name="ct">Abbruchsignal.</param>
    /// <returns>
    /// Die Ids der neuen Zählungen in der Reihenfolge der Eingabe. Fehler: Lauf nicht gefunden, Lauf verbucht
    /// (<c>warehouse.inventory.closed</c>) oder aus dem Altsystem (<c>warehouse.inventory.history_read_only</c>),
    /// zu viele oder keine Zählungen (<c>warehouse.inventory.too_many_rows</c>), Ort unbekannt oder ausserhalb der
    /// Lagerhäuser des Bereichs des Laufs (<c>warehouse.inventory.location_invalid</c>), Artikel unbekannt, Menge
    /// ungültig, Seriennummer im Lauf schon gezählt. Nach einem Fehler steht keine Zählung dieses Aufrufs im Lauf.
    /// </returns>
    Task<Result<IReadOnlyList<Guid>>> AddAsync(Guid runId, IReadOnlyList<InventoryCountInput> counts, Guid? userId, CancellationToken ct);
}

/// <summary>Umsetzung von <see cref="IInventoryCountWriter"/>; Herkunft der Zählungen «Scanner».</summary>
public sealed class InventoryCountWriter(
    IInventoryRunRepository runs,
    IWarehouseTreeReader trees,
    IWarehouseItemCatalog items,
    IDateTimeProvider clock)
    : IInventoryCountWriter
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<Guid>>> AddAsync(
        Guid runId,
        IReadOnlyList<InventoryCountInput> counts,
        Guid? userId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(counts);
        var run = await runs.GetAsync(InventoryRunId.From(runId), ct).ConfigureAwait(false);
        if (run is null)
        {
            return Result.Fail(WarehouseErrors.InventoryRunNotFound(runId));
        }

        var added = await InventoryCounting
            .AddAsync(run, counts, userId, InventoryCountOrigin.Scanner, trees, items, clock, ct)
            .ConfigureAwait(false);
        if (added.IsSuccess)
        {
            InventorySupport.MarkChanged(runs, run);
        }

        return added;
    }
}

/// <summary>Zählungen anfügen (R-L41): gemeinsam für die Maske und <see cref="IInventoryCountWriter"/>.</summary>
internal static class InventoryCounting
{
    /// <summary>Meldung zu einem Ort, an dem dieser Lauf nicht zählt.</summary>
    public const string LocationMessage =
        "Gezählt wird an einem Fach, Container oder Liftvan in einem Lagerhaus des Bereichs dieser Inventur.";

    /// <summary>
    /// Prüft Orte (im Lager, im Bereich des Laufs) und Artikel (im Artikelstamm) aller Zählungen und fügt sie dann
    /// an. Scheitert eine Zählung an einer Regel des Laufs (Seriennummer doppelt, Menge), bleibt keine stehen. Ein
    /// Lauf aus dem Altsystem nimmt keine Zählung an (Historie, Reg. C-088).
    /// </summary>
    public static async Task<Result<IReadOnlyList<Guid>>> AddAsync(
        InventoryRun run,
        IReadOnlyList<InventoryCountInput> counts,
        Guid? userId,
        InventoryCountOrigin origin,
        IWarehouseTreeReader trees,
        IWarehouseItemCatalog items,
        IDateTimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (counts.Count is 0 or > InventoryLimits.MaxCountsPerCall || counts.Any(count => count is null))
        {
            return Result.Fail(WarehouseErrors.Rule(
                InventoryRuleNames.TooManyRows,
                $"Ein Aufruf erfasst 1 bis {InventoryLimits.MaxCountsPerCall} Zählungen."));
        }

        if (InventorySupport.IsHistory(run))
        {
            return Result.Fail(InventorySupport.History());
        }

        if (run.IsClosed)
        {
            return Result.Fail(WarehouseErrors.Rule(
                WarehouseRuleNames.InventoryClosed,
                "Die Inventur ist verbucht; nur die Bezeichnung lässt sich ändern."));
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        foreach (var count in counts)
        {
            var locationId = StorageLocationId.From(count.LocationId);
            if (count.LocationId == Guid.Empty || tree.Find(locationId) is null)
            {
                return Result.Fail(WarehouseErrors.LocationNotFound(count.LocationId));
            }

            if (!InventorySupport.IsUsable(tree, run, locationId))
            {
                return Result.Fail(WarehouseErrors.Rule(InventoryRuleNames.LocationInvalid, LocationMessage));
            }
        }

        var known = await InventorySupport.ItemsAsync(items, counts.Select(count => count.ItemId), cancellationToken).ConfigureAwait(false);
        if (counts.Any(count => !known.ContainsKey(count.ItemId)))
        {
            return Result.Fail(WarehouseErrors.ItemUnavailable());
        }

        var at = clock.UtcNow;
        var added = new List<InventoryCount>(counts.Count);
        try
        {
            foreach (var count in counts)
            {
                added.Add(run.AddCount(
                    StorageLocationId.From(count.LocationId),
                    count.ItemId,
                    count.Quantity,
                    count.SerialNumber ?? string.Empty,
                    userId,
                    origin,
                    at));
            }
        }
        catch (DomainException exception)
        {
            // Alle oder keine: was dieser Aufruf schon angefügt hat, fällt wieder weg.
            foreach (var count in added)
            {
                run.RemoveCount(count.Id);
            }

            return Result.Fail(WarehouseErrors.FromException(exception));
        }

        return Result.Ok<IReadOnlyList<Guid>>(added.Select(count => count.Id).ToList());
    }
}
