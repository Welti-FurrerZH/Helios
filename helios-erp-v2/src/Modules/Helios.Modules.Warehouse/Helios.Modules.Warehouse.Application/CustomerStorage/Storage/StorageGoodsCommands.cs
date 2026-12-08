using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Storage;

public sealed class StoreGoodsValidator : AbstractValidator<StoreGoods>
{
    public StoreGoodsValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty().WithMessage("Der Auftrag ist ein Pflichtfeld.");
        RuleFor(command => command.RentAccountLineId).NotEmpty().WithMessage("Bitte die Lagermiete-Zeile wählen.");
        RuleFor(command => command.ValueDate).NotEqual(default(DateOnly)).WithMessage("Die Valuta ist ein Pflichtfeld.");
        RuleFor(command => command.Goods)
            .NotEmpty().WithMessage("Es ist kein Gut zum Speichern angegeben.")
            .Must(goods => goods is null || goods.Count <= StorageLimits.MaxGoodsPerCommand)
            .WithMessage($"Höchstens {StorageLimits.MaxGoodsPerCommand} Güter auf einmal.")
            .Must(goods => goods is null || goods.All(good => good is not null && good.GoodId != Guid.Empty))
            .WithMessage("Jede Zeile braucht ein Gut.");
    }
}

/// <summary>
/// «Speichern» der Gütertabelle (5.4, R-KL-19 bis R-KL-26), alles oder nichts: jede Zeile braucht einen Lagerort
/// (R-KL-21, die Meldung nennt Etiketten-Nr. und Beschreibung), nur Güter des Kunden des Auftrags (R-KL-26), neue Orte
/// nur wählbare im Sichtbereich (R-KL-01 bis R-KL-03, auf dem Server geprüft). Gut nicht an Lager → Einlagerung auf die
/// gewählte Zeile (nicht auf eine geschlossene, R-KL-17), anderer Ort → Umlagerung mit dem Bestand (F-KL-09), gleicher
/// Ort → keine Bewegung, nur das Nettogewicht (F-KL-08). Journal mit der Valuta des Dialogs (R-KL-22), Belegung der
/// alten und neuen Orte (R-KL-19). Recht <c>.edit</c>, Versionsmarke je Gut. Ein Gut an Lager muss an einer Zeile dieses
/// Auftrags hängen (sonst <see cref="StorageRuleNames.GoodOfOtherOrder"/>; das Original prüft nicht). Auf einem Auftrag
/// eines gelöschten Dossiers wird nicht eingelagert, umgelagert schon (R-KL-10).
/// </summary>
public sealed class StoreGoodsHandler(
    ICustomerStorageOrderDirectory orders,
    IRentAccountLineRepository lines,
    IRentAccountRepository accounts,
    ICustomerGoodRepository goods,
    IGoodsJournalRepository journal,
    IOccupancyWriter occupancy,
    IStorageLocations locations,
    IWarehouseNames names,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<StoreGoods, StoreGoodsResult>
{
    public async Task<Result<StoreGoodsResult>> Handle(StoreGoods command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageEdit);
        if (access.IsFailed)
        {
            return access;
        }

        var rows = command.Goods ?? [];
        if (rows.Select(row => row.GoodId).Distinct().Count() != rows.Count)
        {
            return Result.Fail(StorageErrors.GoodTwice());
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var order = await StorageAccess.LoadOrderAsync(orders, scope, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (order.IsFailed)
        {
            return order.ToResult();
        }

        if (order.Value.CustomerId is not { } customerId || customerId == Guid.Empty)
        {
            return Result.Fail(StorageErrors.OrderWithoutCustomer());
        }

        var loadedLine = await StorageAccess.LoadLineAsync(lines, accounts, scope, command.RentAccountLineId, null, withEntries: false, cancellationToken)
            .ConfigureAwait(false);
        if (loadedLine.IsFailed)
        {
            return loadedLine.ToResult();
        }

        var line = loadedLine.Value.Line;
        if (line.OrderId != order.Value.Id)
        {
            return Result.Fail(StorageErrors.LineOfOtherOrder());
        }

        var loaded = await StorageGoods.LoadAsync(goods, rows.Select(row => new GoodVersion(row.GoodId, row.ExpectedVersion)).ToList(), customerId, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var byId = loaded.Value;
        var lineOrders = await StorageGoods.OrdersOfLinesAsync(lines, byId.Values, line, cancellationToken).ConfigureAwait(false);
        var foreign = StorageGoods.StoredForOtherOrder(rows.Select(row => byId[row.GoodId]), lineOrders, order.Value.Id);
        if (foreign is not null)
        {
            return Result.Fail(StorageErrors.GoodOfOtherOrder(foreign.Caption));
        }

        var withoutLocation = rows
            .Where(row => row.LocationId is not { } location || location == Guid.Empty)
            .Select(row => byId[row.GoodId].Caption)
            .ToList();
        if (withoutLocation.Count > 0)
        {
            return Result.Fail(CustomerStorageErrors.LocationRequired(withoutLocation));
        }

        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in rows)
        {
            var target = StorageLocationId.From(row.LocationId!.Value);
            if (byId[row.GoodId].LocationId != target && !view.IsSelectable(target, scope))
            {
                return Result.Fail(CustomerStorageErrors.LocationNotSelectable(view.PathOf(target)));
            }
        }

        var storesIn = rows.Any(row => !byId[row.GoodId].IsStored);
        if (line.IsClosed && storesIn)
        {
            return Result.Fail(StorageErrors.LineClosed("Die Lagermiete-Zeile ist geschlossen; auf sie wird nicht eingelagert."));
        }

        if (storesIn && await StorageAccess.IsDossierDeletedAsync(names, order.Value.DossierId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(StorageErrors.DossierDeletedNoStoreIn());
        }

        var today = clock.Today;
        var now = clock.UtcNow;
        var userId = currentUser.Id?.Value;
        var touched = new List<StorageLocationId>();
        int storedIn = 0, relocated = 0, unchanged = 0;
        try
        {
            foreach (var row in rows)
            {
                var good = byId[row.GoodId];
                var previousLine = good.RentAccountLineId;
                good.SetNetWeight(row.NetWeight);
                var movement = good.Place(StorageLocationId.From(row.LocationId!.Value), line.Id, today);
                if (movement.Movement is not { } kind)
                {
                    unchanged++;
                    continue;
                }

                var orderId = kind == GoodsMovement.StoreIn ? line.OrderId : StorageGoods.OrderOf(previousLine, lineOrders, order.Value.Id);
                var text = StorageTexts.GoodsJournal(kind, good.Description, null, forCustomer: false);
                await journal.AddAsync(GoodsJournalEntry.Record(good, orderId, movement, text, command.ValueDate, now, userId), cancellationToken)
                    .ConfigureAwait(false);
                StorageGoods.AddPlaces(touched, movement);
                if (kind == GoodsMovement.StoreIn)
                {
                    storedIn++;
                }
                else
                {
                    relocated++;
                }
            }

            await occupancy.ReplaceAsync(touched, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException exception)
        {
            return Result.Fail(CustomerStorageErrors.FromException(exception));
        }

        return Result.Ok(new StoreGoodsResult(storedIn, relocated, unchanged));
    }
}

public sealed class BookGoodValidator : AbstractValidator<BookGood>
{
    public BookGoodValidator()
    {
        RuleFor(command => command.GoodId).NotEmpty().WithMessage("Das Gut ist ein Pflichtfeld.");
        RuleFor(command => command.Kind).IsInEnum().WithMessage("Der Typ ist ein Pflichtfeld (Einlagerung oder Auslagerung).");
        RuleFor(command => command.Quantity)
            .Must(quantity => CustomerStorageValues.IsPositiveQuantity(quantity) && GoodsRules.IsWholeQuantity(quantity))
            .WithMessage("Die Menge einer Buchung ist eine ganze Zahl grösser als 0.");
        RuleFor(command => command.ValueDate).NotEqual(default(DateOnly)).WithMessage("Die Valuta ist ein Pflichtfeld.");
        RuleFor(command => command.BookingText).MaximumLength(CustomerStorageValues.TextMaxLength)
            .WithMessage($"Der Buchungstext darf höchstens {CustomerStorageValues.TextMaxLength} Zeichen lang sein.");
    }
}

/// <summary>
/// Dialog «Buchung» am Gut (5.5, R-KL-27, R-KL-28; A-KL-22): nur für ein Gut an Lager, ganzzahlige Menge;
/// «Einlagerung» erhöht die Menge (nicht auf einer geschlossenen Zeile, R-KL-17; eine leere Ersteinlagerung wird
/// heute), «Auslagerung» höchstens den Bestand, ganz ausgelagert verlässt das Gut den Ort. Journal mit Valuta und Text
/// «Einlagerung: / Auslagerung: ‹Beschreibung› ‹Buchungstext›», Auftrag der Zeile; Belegung des Orts (R-KL-19). Recht
/// <c>.edit</c>, Versionsmarke des Guts; das Gut muss im Sichtbereich liegen (Auftragsbereich seiner Zeile, sonst sein
/// Ort). Auf einer Zeile eines gelöschten Dossiers keine «Einlagerung» (R-KL-10).
/// </summary>
public sealed class BookGoodHandler(
    ICustomerGoodRepository goods,
    IRentAccountLineRepository lines,
    IGoodsJournalRepository journal,
    IOccupancyWriter occupancy,
    IStorageLocations locations,
    IWarehouseNames names,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<BookGood>
{
    public async Task<Result> Handle(BookGood command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageEdit);
        if (access.IsFailed)
        {
            return access;
        }

        var good = command.GoodId == Guid.Empty ? null : await goods.GetByIdAsync(CustomerGoodId.From(command.GoodId), cancellationToken).ConfigureAwait(false);
        if (good is null || good.IsDeleted)
        {
            return Result.Fail(CustomerStorageErrors.GoodNotFound(command.GoodId));
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var line = good.RentAccountLineId is { } lineId ? await lines.GetByIdAsync(lineId, cancellationToken).ConfigureAwait(false) : null;
        if (!await IsVisibleAsync(good, line, scope, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(CustomerStorageErrors.GoodNotFound(command.GoodId));
        }

        if (good.Version != command.ExpectedVersion)
        {
            return Result.Fail(CustomerStorageErrors.ConcurrentChange());
        }

        if (command.Kind == GoodsBookingKind.StoreIn && line is { IsClosed: true })
        {
            return Result.Fail(StorageErrors.LineClosed("Die Lagermiete-Zeile des Guts ist geschlossen; auf sie wird nicht eingelagert."));
        }

        if (command.Kind == GoodsBookingKind.StoreIn
            && line is not null
            && await StorageAccess.IsDossierDeletedAsync(names, line.DossierId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(StorageErrors.DossierDeletedNoStoreIn());
        }

        try
        {
            var movement = good.Book(command.Kind, command.Quantity, clock.Today);
            if (movement.Movement is { } kind)
            {
                var text = StorageTexts.GoodsJournal(kind, good.Description, command.BookingText, forCustomer: false);
                await journal.AddAsync(
                    GoodsJournalEntry.Record(good, line?.OrderId, movement, text, command.ValueDate, clock.UtcNow, currentUser.Id?.Value),
                    cancellationToken).ConfigureAwait(false);
                var touched = new List<StorageLocationId>();
                StorageGoods.AddPlaces(touched, movement);
                await occupancy.ReplaceAsync(touched, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(CustomerStorageErrors.FromException(exception));
        }

        return Result.Ok();
    }

    private async Task<bool> IsVisibleAsync(CustomerGood good, RentAccountLine? line, WarehouseScope scope, CancellationToken cancellationToken)
    {
        if (scope.SeesAll)
        {
            return true;
        }

        if (line is not null)
        {
            return StorageAccess.CanSee(scope, line.DepartmentId);
        }

        if (good.LocationId is not { } location)
        {
            return true;
        }

        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        return scope.CanSee(view.Tree, location);
    }
}

public sealed class RemoveGoodsValidator : AbstractValidator<RemoveGoods>
{
    public RemoveGoodsValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty().WithMessage("Der Auftrag ist ein Pflichtfeld.");
        RuleFor(command => command.Goods)
            .NotEmpty().WithMessage("Es ist kein Gut markiert.")
            .Must(goods => goods is null || goods.Count <= StorageLimits.MaxGoodsPerCommand)
            .WithMessage($"Höchstens {StorageLimits.MaxGoodsPerCommand} Güter auf einmal.")
            .Must(goods => goods is null || goods.All(good => good is not null && good.GoodId != Guid.Empty))
            .WithMessage("Jede Zeile braucht ein Gut.");
    }
}

/// <summary>
/// «Teilauslagerung» (5.6, R-KL-29; berichtigt F-KL-11, F-KL-12): jedes markierte Gut des Kunden des Auftrags wird über
/// seine Id mit seinem Bestand ausgelagert, Valuta heute, Text «Auslagerung: ‹Beschreibung›» (ohne Bemerkungen),
/// Benutzer der angemeldete, Auftrag der Zeile des Guts; alles in einer Speicherung samt Belegung (R-KL-19). Recht
/// <c>.edit</c>, Versionsmarke je Gut; ein Gut, das nicht an Lager ist oder nicht an einer Zeile dieses Auftrags hängt
/// (<see cref="StorageRuleNames.GoodOfOtherOrder"/>), lehnt den ganzen Befehl ab.
/// </summary>
public sealed class RemoveGoodsHandler(
    ICustomerStorageOrderDirectory orders,
    IRentAccountLineRepository lines,
    ICustomerGoodRepository goods,
    IGoodsJournalRepository journal,
    IOccupancyWriter occupancy,
    IWarehouseNames names,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<RemoveGoods, int>
{
    public async Task<Result<int>> Handle(RemoveGoods command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageEdit);
        if (access.IsFailed)
        {
            return access;
        }

        var marked = command.Goods ?? [];
        if (marked.Select(good => good.GoodId).Distinct().Count() != marked.Count)
        {
            return Result.Fail(StorageErrors.GoodTwice());
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var order = await StorageAccess.LoadOrderAsync(orders, scope, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (order.IsFailed)
        {
            return order.ToResult();
        }

        if (order.Value.CustomerId is not { } customerId || customerId == Guid.Empty)
        {
            return Result.Fail(StorageErrors.OrderWithoutCustomer());
        }

        var loaded = await StorageGoods.LoadAsync(goods, marked, customerId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var byId = loaded.Value;
        var lineOrders = await StorageGoods.OrdersOfLinesAsync(lines, byId.Values, null, cancellationToken).ConfigureAwait(false);
        var foreign = StorageGoods.StoredForOtherOrder(marked.Select(mark => byId[mark.GoodId]), lineOrders, order.Value.Id);
        if (foreign is not null)
        {
            return Result.Fail(StorageErrors.GoodOfOtherOrder(foreign.Caption));
        }

        var today = clock.Today;
        var now = clock.UtcNow;
        var userId = currentUser.Id?.Value;
        var touched = new List<StorageLocationId>();
        try
        {
            foreach (var mark in marked)
            {
                var good = byId[mark.GoodId];
                var orderId = StorageGoods.OrderOf(good.RentAccountLineId, lineOrders, order.Value.Id);
                var movement = good.RemoveAll();
                var text = StorageTexts.GoodsJournal(GoodsMovement.Remove, good.Description, null, forCustomer: false);
                await journal.AddAsync(GoodsJournalEntry.Record(good, orderId, movement, text, today, now, userId), cancellationToken).ConfigureAwait(false);
                StorageGoods.AddPlaces(touched, movement);
            }

            await occupancy.ReplaceAsync(touched, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException exception)
        {
            return Result.Fail(CustomerStorageErrors.FromException(exception));
        }

        return Result.Ok(marked.Count);
    }
}

/// <summary>Laden und Prüfen der Güter eines Befehls.</summary>
internal static class StorageGoods
{
    /// <summary>
    /// Die Güter (verfolgt): alle vorhanden und nicht gelöscht, Versionsmarke je Gut (409), alle des Kunden des Auftrags
    /// (R-KL-26).
    /// </summary>
    public static async Task<Result<Dictionary<Guid, CustomerGood>>> LoadAsync(
        ICustomerGoodRepository goods,
        IReadOnlyList<GoodVersion> wanted,
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var found = (await goods.FindManyAsync(wanted.Select(good => CustomerGoodId.From(good.GoodId)).ToList(), cancellationToken).ConfigureAwait(false))
            .Where(good => !good.IsDeleted)
            .GroupBy(good => good.Id.Value)
            .ToDictionary(group => group.Key, group => group.First());
        foreach (var good in wanted)
        {
            if (!found.ContainsKey(good.GoodId))
            {
                return Result.Fail<Dictionary<Guid, CustomerGood>>(CustomerStorageErrors.GoodNotFound(good.GoodId));
            }
        }

        foreach (var good in wanted)
        {
            if (found[good.GoodId].Version != good.ExpectedVersion)
            {
                return Result.Fail<Dictionary<Guid, CustomerGood>>(CustomerStorageErrors.ConcurrentChange());
            }
        }

        var foreign = wanted.Select(good => found[good.GoodId]).FirstOrDefault(good => good.CustomerId != customerId);
        return foreign is not null
            ? Result.Fail<Dictionary<Guid, CustomerGood>>(CustomerStorageErrors.GoodOfOtherCustomer(foreign.Caption))
            : Result.Ok(found);
    }

    /// <summary>Auftrag je Lagermiete-Zeile der Güter (für die Journalzeile, <c>usp_CUST_SaveCustRentGoods.sql:232-233</c>).</summary>
    public static async Task<Dictionary<RentAccountLineId, Guid>> OrdersOfLinesAsync(
        IRentAccountLineRepository lines,
        IEnumerable<CustomerGood> goods,
        RentAccountLine? known,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<RentAccountLineId, Guid>();
        if (known is not null)
        {
            result[known.Id] = known.OrderId;
        }

        var missing = goods
            .Select(good => good.RentAccountLineId)
            .Where(id => id is { IsEmpty: false } && !result.ContainsKey(id.Value))
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        foreach (var lineId in missing)
        {
            var line = await lines.GetByIdAsync(lineId, cancellationToken).ConfigureAwait(false);
            if (line is not null)
            {
                result[lineId] = line.OrderId;
            }
        }

        return result;
    }

    /// <summary>
    /// Das erste Gut an Lager, das nicht an einer Lagermiete-Zeile dieses Auftrags hängt (oder an keiner). Die Maske zeigt
    /// nur die Güter der Zeilen des Auftrags; ein anderes käme aus einem fremden Auftrag, vielleicht eines anderen
    /// Bereichs, und darf über diesen Auftrag weder umgelagert noch ausgelagert werden.
    /// </summary>
    public static CustomerGood? StoredForOtherOrder(
        IEnumerable<CustomerGood> goods,
        IReadOnlyDictionary<RentAccountLineId, Guid> lineOrders,
        Guid orderId) =>
        goods.FirstOrDefault(good => good.IsStored
            && !(good.RentAccountLineId is { } lineId && lineOrders.TryGetValue(lineId, out var lineOrder) && lineOrder == orderId));

    /// <summary>Auftrag der Zeile; ohne bekannte Zeile der Auftrag der Maske.</summary>
    public static Guid OrderOf(RentAccountLineId? lineId, IReadOnlyDictionary<RentAccountLineId, Guid> lineOrders, Guid fallback) =>
        lineId is { } id && lineOrders.TryGetValue(id, out var orderId) ? orderId : fallback;

    /// <summary>«von» und «nach» einer Bewegung für die Belegung (alter und neuer Ort im selben Befehl).</summary>
    public static void AddPlaces(List<StorageLocationId> places, GoodsMovementResult movement)
    {
        if (movement.From is { } from)
        {
            places.Add(from);
        }

        if (movement.To is { } to)
        {
            places.Add(to);
        }
    }
}
