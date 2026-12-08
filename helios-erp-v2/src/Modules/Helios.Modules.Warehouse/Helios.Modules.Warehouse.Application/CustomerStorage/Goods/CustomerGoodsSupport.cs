using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Goods;

/// <summary>Abbildung eines Guts auf die Zeile der Maske.</summary>
internal static class CustomerGoodMapping
{
    public static CustomerGoodDto ToDto(CustomerGood good, StorageLocationView locations)
    {
        ArgumentNullException.ThrowIfNull(good);
        ArgumentNullException.ThrowIfNull(locations);
        return new CustomerGoodDto(
            good.Id.Value,
            good.CustomerId,
            good.UniqueNumber,
            good.LabelNumber,
            good.IsCrate,
            good.Quantity,
            good.ReturnedQuantity,
            good.Balance,
            good.Owner,
            good.NetWeight,
            good.Description,
            good.Remarks,
            good.StoredSince,
            good.IsStored,
            locations.PathOf(good.LocationId),
            GoodsRules.CanChangeQuantity(good.State),
            good.Version);
    }
}

/// <summary>Laden der gewählten Güter mit Versionsmarke und Prüfung des Kunden.</summary>
internal static class CustomerGoodsLoading
{
    /// <summary>
    /// Lädt die Güter verfolgt in der Reihenfolge der Auswahl; fehlt eines oder weicht seine Versionsmarke ab,
    /// scheitert die ganze Auswahl (nichts wird geändert).
    /// </summary>
    public static async Task<Result<IReadOnlyList<CustomerGood>>> LoadAsync(
        ICustomerGoodRepository goods,
        IReadOnlyList<(Guid Id, uint ExpectedVersion)> requested,
        CancellationToken ct)
    {
        var ids = requested.Select(item => new CustomerGoodId(item.Id)).ToList();
        var loaded = (await goods.FindManyAsync(ids, ct).ConfigureAwait(false))
            .Where(good => !good.IsDeleted)
            .ToDictionary(good => good.Id.Value);
        var result = new List<CustomerGood>(requested.Count);
        foreach (var (id, expectedVersion) in requested)
        {
            if (!loaded.TryGetValue(id, out var good))
            {
                return Result.Fail<IReadOnlyList<CustomerGood>>(CustomerStorageErrors.GoodNotFound(id));
            }

            if (good.Version != expectedVersion)
            {
                return Result.Fail<IReadOnlyList<CustomerGood>>(CustomerStorageErrors.ConcurrentChange());
            }

            result.Add(good);
        }

        return Result.Ok<IReadOnlyList<CustomerGood>>(result);
    }

    /// <summary>
    /// Der Kunde muss bestehen und darf nicht gelöscht sein (nur geprüft, wenn der Kundenstamm angeschlossen ist);
    /// liefert ihn oder <c>null</c> ohne Anschluss.
    /// </summary>
    public static async Task<Result<WarehouseCustomer?>> CustomerAsync(IWarehouseNames names, Guid customerId, CancellationToken ct)
    {
        if (!names.IsAvailable)
        {
            return Result.Ok<WarehouseCustomer?>(null);
        }

        var customers = await names.GetCustomersAsync([customerId], ct).ConfigureAwait(false);
        var customer = customers.FirstOrDefault(candidate => candidate.Id == customerId);
        return customer is null || customer.IsDeleted
            ? Result.Fail<WarehouseCustomer?>(new NotFoundError("Kunde", customerId))
            : Result.Ok<WarehouseCustomer?>(customer);
    }

    /// <summary>
    /// Wie <see cref="CustomerAsync"/>, dazu muss der Kunde aktiv sein (Regel
    /// <see cref="CustomerGoodsRuleNames.CustomerInactive"/>): Das Original bietet in der Maske und im Transferdialog nur
    /// aktive Kunden an (<c>CustomerGoods.resolved.xml:165</c>, <c>:267</c>, <c>:280</c>, <c>:347</c>).
    /// </summary>
    public static async Task<Result<WarehouseCustomer?>> ActiveCustomerAsync(
        IWarehouseNames names,
        Guid customerId,
        Func<string, string> inactiveMessage,
        CancellationToken ct)
    {
        var customer = await CustomerAsync(names, customerId, ct).ConfigureAwait(false);
        if (customer.IsFailed || customer.Value is not { IsActive: false } inactive)
        {
            return customer;
        }

        return Result.Fail<WarehouseCustomer?>(CustomerStorageErrors.Rule(
            CustomerGoodsRuleNames.CustomerInactive,
            inactiveMessage(Caption(inactive))));
    }

    /// <summary>«30000202 Muster AG» bzw. der Name ohne Nummer.</summary>
    public static string Caption(WarehouseCustomer customer) =>
        customer.Number > 0
            ? $"{customer.Number.ToString(CultureInfo.InvariantCulture)} {customer.Name}".Trim()
            : customer.Name;
}

/// <summary>Regeln der Maske «Güter», die nicht aus der Domäne kommen.</summary>
public static class CustomerGoodsRuleNames
{
    /// <summary>«Neu» oder Ziel des Transfers: der Kunde ist nicht aktiv.</summary>
    public const string CustomerInactive = CustomerStorageRuleNames.GoodsPrefix + "customer_inactive";
}

/// <summary>
/// Ein Gut an Lager ohne Bestand (Altdaten), das vor dem Löschen oder dem Transfer den Lagerort verlässt
/// (<see cref="CustomerGood.EnsureDeletable"/>, <see cref="CustomerGood.TransferTo"/>).
/// </summary>
/// <param name="Good">Gut.</param>
/// <param name="Movement">Die Auslagerung (Menge 0, «von» = alter Ort).</param>
/// <param name="LineId">Lagermiete-Zeile der Bewegung; aus ihr kommt der Auftrag der Journalzeile.</param>
/// <param name="BookingText">Zusatz im Text der Journalzeile.</param>
internal sealed record GoodRelease(CustomerGood Good, GoodsMovementResult Movement, RentAccountLineId? LineId, string BookingText);

/// <summary>
/// Schreibt für die Auslagerungen vor dem Löschen bzw. Transfer die Journalzeilen (Auftrag aus der Lagermiete-Zeile
/// wie <c>usp_CUST_SaveCustRentGoods.sql:232-233</c>) und ersetzt die Belegung der alten Orte (R-KL-19) im selben
/// Befehl; gespeichert wird einmal am Ende des Befehls.
/// </summary>
internal static class GoodReleases
{
    public static async Task WriteAsync(
        IReadOnlyList<GoodRelease> releases,
        IGoodsReadStore store,
        IGoodsJournalRepository journal,
        IOccupancyWriter occupancy,
        IDateTimeProvider clock,
        ICurrentUser currentUser,
        CancellationToken ct)
    {
        if (releases.Count == 0)
        {
            return;
        }

        var lineIds = releases
            .Where(release => release.LineId is { IsEmpty: false })
            .Select(release => release.LineId!.Value)
            .Distinct()
            .ToList();
        var orders = lineIds.Count == 0
            ? new Dictionary<RentAccountLineId, GoodsLineOrder>()
            : await store.OrdersOfLinesAsync(lineIds, ct).ConfigureAwait(false);
        var today = clock.Today;
        var now = clock.UtcNow;
        var userId = currentUser.Id?.Value;
        foreach (var release in releases)
        {
            Guid? orderId = release.LineId is { } line && orders.TryGetValue(line, out var order) ? order.OrderId : null;
            var text = StorageTexts.GoodsJournal(GoodsMovement.Remove, release.Good.Description, release.BookingText, false);
            var entry = GoodsJournalEntry.Record(release.Good, orderId, release.Movement, text, today, now, userId);
            await journal.AddAsync(entry, ct).ConfigureAwait(false);
        }

        // Alter Ort jeder Auslagerung (ein neuer Ort entsteht hier nicht).
        IReadOnlyList<StorageLocationId> locations =
            [.. releases.Where(release => release.Movement.From is { IsEmpty: false }).Select(release => release.Movement.From!.Value).Distinct()];
        if (locations.Count > 0)
        {
            await occupancy.ReplaceAsync(locations, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Für die Meldung «Eintrag ist gesperrt!».</summary>
    public static LockedGood Locked(CustomerGood good) => new(good.Id.Value, good.LabelNumber, good.Description);
}
