using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Goods;

/// <summary>
/// «Löschen» (R-KL-32): weich, nur Güter ohne Bestand; Güter mit Bestand werden mit «Eintrag ist gesperrt!»
/// gemeldet und bleiben. Ein Gut an Lager ohne Bestand (Altdaten) verlässt vorher den Lagerort
/// (<see cref="CustomerGood.EnsureDeletable"/>): Journalzeile «Auslagerung» mit Menge 0 und dem Auftrag der
/// Lagermiete-Zeile, Belegung des alten Orts ersetzt – alles in derselben Speicherung.
/// </summary>
public sealed class DeleteCustomerGoodsHandler(
    ICustomerGoodRepository goods,
    IGoodsJournalRepository journal,
    IGoodsReadStore store,
    IOccupancyWriter occupancy,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteCustomerGoods, GoodsBatchResult>
{
    /// <summary>Zusatz im Text der Journalzeile vor dem Löschen.</summary>
    public const string BookingText = "(Gut gelöscht)";

    public async Task<Result<GoodsBatchResult>> Handle(DeleteCustomerGoods command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.GoodsDelete);
        if (access.IsFailed)
        {
            return Result.Fail<GoodsBatchResult>(access.Errors);
        }

        var loaded = await CustomerGoodsLoading
            .LoadAsync(goods, [.. command.Goods.Select(item => (item.GoodId, item.ExpectedVersion))], cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return Result.Fail<GoodsBatchResult>(loaded.Errors);
        }

        var skipped = new List<LockedGood>();
        var releases = new List<GoodRelease>();
        var done = 0;
        try
        {
            foreach (var good in loaded.Value)
            {
                if (!GoodsRules.CanDelete(good.State))
                {
                    skipped.Add(GoodReleases.Locked(good));
                    continue;
                }

                var movement = good.EnsureDeletable();
                if (movement.HasMovement)
                {
                    releases.Add(new GoodRelease(good, movement, movement.RentAccountLineId ?? good.RentAccountLineId, BookingText));
                }

                goods.Remove(good);
                done++;
            }

            await GoodReleases.WriteAsync(releases, store, journal, occupancy, clock, currentUser, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException exception)
        {
            return Result.Fail<GoodsBatchResult>(CustomerStorageErrors.FromException(exception));
        }

        return Result.Ok(new GoodsBatchResult(done, skipped));
    }
}

/// <summary>
/// «Transfer» (R-KL-33): Güter ohne Bestand gehen zum Zielkunden (Zeile leer, Rücknahme 0); Güter mit Bestand werden
/// gemeldet (berichtigt F-KL-21). Ein Gut an Lager ohne Bestand (Altdaten) verlässt vorher den Lagerort
/// (<see cref="CustomerGood.TransferTo"/>): Journalzeile «Auslagerung» mit Menge 0 für den bisherigen Kunden und den
/// Auftrag der bisherigen Lagermiete-Zeile, Belegung des alten Orts ersetzt. Die Etiketten-Nr. bleibt (das Etikett
/// klebt am Gut, wie im Original). Der Zielkunde muss aktiv sein (der Transferdialog des Originals bietet nur aktive
/// Kunden an).
/// </summary>
public sealed class TransferCustomerGoodsHandler(
    ICustomerGoodRepository goods,
    IGoodsJournalRepository journal,
    IGoodsReadStore store,
    IOccupancyWriter occupancy,
    IWarehouseNames names,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<TransferCustomerGoods, GoodsBatchResult>
{
    public async Task<Result<GoodsBatchResult>> Handle(TransferCustomerGoods command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.GoodsEdit);
        if (access.IsFailed)
        {
            return Result.Fail<GoodsBatchResult>(access.Errors);
        }

        var target = await CustomerGoodsLoading.ActiveCustomerAsync(
            names,
            command.TargetCustomerId,
            caption => $"Der Zielkunde {caption} ist nicht aktiv; Güter lassen sich nur zu einem aktiven Kunden transferieren.",
            cancellationToken).ConfigureAwait(false);
        if (target.IsFailed)
        {
            return Result.Fail<GoodsBatchResult>(target.Errors);
        }

        var loaded = await CustomerGoodsLoading
            .LoadAsync(goods, [.. command.Goods.Select(item => (item.GoodId, item.ExpectedVersion))], cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return Result.Fail<GoodsBatchResult>(loaded.Errors);
        }

        var bookingText = BookingText(target.Value);
        var skipped = new List<LockedGood>();
        var releases = new List<GoodRelease>();
        var done = 0;
        try
        {
            foreach (var good in loaded.Value)
            {
                // Das Ziel ist der eigene Kunde: Fehler der Auswahl, die ganze Auswahl scheitert (Regel der Domäne).
                if (good.CustomerId != command.TargetCustomerId && !GoodsRules.CanTransfer(good.State))
                {
                    skipped.Add(GoodReleases.Locked(good));
                    continue;
                }

                var previousLine = good.RentAccountLineId;
                var movement = good.TransferTo(command.TargetCustomerId);
                if (movement.HasMovement)
                {
                    releases.Add(new GoodRelease(good, movement, movement.RentAccountLineId ?? previousLine, bookingText));
                }

                goods.Update(good);
                done++;
            }

            await GoodReleases.WriteAsync(releases, store, journal, occupancy, clock, currentUser, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException exception)
        {
            return Result.Fail<GoodsBatchResult>(CustomerStorageErrors.FromException(exception));
        }

        return Result.Ok(new GoodsBatchResult(done, skipped));
    }

    /// <summary>Zusatz im Text der Journalzeile: «(Transfer zu Kunde 30000202)», ohne Kundenstamm «(Transfer)».</summary>
    public static string BookingText(WarehouseCustomer? target) =>
        target is { Number: > 0 }
            ? $"(Transfer zu Kunde {target.Number.ToString(CultureInfo.InvariantCulture)})"
            : "(Transfer)";
}
