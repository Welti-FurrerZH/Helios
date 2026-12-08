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

public sealed class OpenStorageAccountValidator : AbstractValidator<OpenStorageAccount>
{
    public OpenStorageAccountValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty().WithMessage("Der Auftrag ist ein Pflichtfeld.");
    }
}

/// <summary>
/// Konto eröffnen (5.1, R-KL-11, R-KL-12; berichtigt F-KL-01 bis F-KL-03): Auftrag über P-W1 (vorhanden, nicht
/// gelöscht, im Sichtbereich, mit Kunde, Dossier nicht gelöscht), Lagermiete-Positionen über P-W1; je Position ohne
/// Eintrag in <c>customer_storage_positions</c> eine Zeile im Lagermiete-Konto (Art 2) des Kunden – das Konto entsteht
/// nur, wenn eine Zeile entsteht, mit dem Bereich des Auftrags – und der Eintrag Position → Zeile, alles in einer
/// Speicherung. Hat das Konto schon eine Zeile dieser Position ohne Eintrag (übernommene Altdaten), wird sie verknüpft
/// statt verdoppelt. Wiederholbar: ein zweiter Aufruf legt nichts an. Recht <c>.edit</c>.
/// </summary>
/// <remarks>
/// Gleichzeitiges Eröffnen (KE 5.1): Der Befehl speichert selbst über <see cref="IStorageAccountSave"/>, sobald er etwas
/// angelegt oder verknüpft hat (eine Speicherung, alles oder nichts; die Klammer des Befehls findet danach nichts mehr).
/// Verletzt sie einen eindeutigen Index, weil ein gleichzeitiger Aufruf dieselben Positionen oder dasselbe Konto schon
/// gespeichert hat, liest der Befehl neu und meldet Erfolg mit dem bestehenden Konto; erst ein zweiter Konflikt kommt
/// als 409 zurück.
/// </remarks>
public sealed class OpenStorageAccountHandler(
    ICustomerStorageOrderDirectory orders,
    IRentAccountRepository accounts,
    IRentAccountLineRepository lines,
    ICustomerStoragePositionRepository links,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IStorageAccountSave save,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<OpenStorageAccount, StorageAccountOpened>
{
    /// <summary>Versuche: der erste und einer nach einem gleichzeitigen Eröffnen.</summary>
    internal const int Attempts = 2;

    public async Task<Result<StorageAccountOpened>> Handle(OpenStorageAccount command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageEdit);
        if (access.IsFailed)
        {
            return access;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await StorageAccess.LoadOrderAsync(orders, scope, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var order = loaded.Value;
        if (order.CustomerId is not { } customerId || customerId == Guid.Empty)
        {
            return Result.Fail(StorageErrors.OrderWithoutCustomer());
        }

        var dossiers = await StorageNames.DossiersAsync(names, [order.DossierId], cancellationToken).ConfigureAwait(false);
        var dossier = order.DossierId is { } dossierId ? dossiers.GetValueOrDefault(dossierId) : null;
        if (dossier is { IsDeleted: true })
        {
            return Result.Fail(StorageErrors.DossierDeleted());
        }

        var positions = (await orders.ListRentPositionsAsync([order.Id], cancellationToken).ConfigureAwait(false))
            .Where(position => position.OrderId == order.Id && StorageAccess.IsOpenStorageRentPosition(position))
            .OrderBy(position => position.TaskNumber)
            .ThenBy(position => position.PositionId)
            .ToList();
        if (positions.Count == 0)
        {
            return Result.Fail(CustomerStorageErrors.NoWarehouseRentPositions());
        }

        for (var attempt = 1; ; attempt++)
        {
            var opened = await OpenAsync(order, customerId, dossier, positions, cancellationToken).ConfigureAwait(false);
            if (opened.IsFailed)
            {
                return opened.ToResult();
            }

            if (!opened.Value.Changed)
            {
                return Result.Ok(opened.Value.Opened);
            }

            try
            {
                await save.SaveAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok(opened.Value.Opened);
            }
            catch (ConcurrencyConflictException) when (attempt < Attempts)
            {
                // Ein gleichzeitiger Aufruf hat gespeichert; der Kontext hat die eigenen Änderungen verworfen: neu lesen.
            }
        }
    }

    /// <summary>Ein Versuch: fehlende Zeilen und Einträge anlegen bzw. Altzeilen verknüpfen, ohne zu speichern.</summary>
    private async Task<Result<OpenAttempt>> OpenAsync(
        StorageRentOrder order,
        Guid customerId,
        WarehouseDossier? dossier,
        IReadOnlyList<StorageRentPosition> positions,
        CancellationToken cancellationToken)
    {
        var existingLinks = await links.ListByOrdersAsync([order.Id], cancellationToken).ConfigureAwait(false);
        var linkedPositions = existingLinks.Select(link => link.PositionId).ToHashSet();
        var linkedLines = existingLinks.Select(link => link.LineId).ToHashSet();
        var missing = positions.Where(position => !linkedPositions.Contains(position.PositionId)).ToList();
        var account = await accounts.FindAsync(customerId, RentAccountKind.CustomerStorage, cancellationToken).ConfigureAwait(false);
        if (missing.Count == 0)
        {
            return Result.Ok(new OpenAttempt(new StorageAccountOpened(account?.Id.Value ?? Guid.Empty, 0), Changed: false));
        }

        // Zeilen des Kontos zu diesem Auftrag ohne Eintrag (Altdaten): verknüpfen statt verdoppeln.
        List<RentAccountLine> unlinked = account is null
            ? []
            : (await lines.ListByOrdersAsync([order.Id], openOnly: false, cancellationToken).ConfigureAwait(false))
                .Where(line => line.AccountId == account.Id && !linkedLines.Contains(line.Id) && line.PositionId is not null)
                .ToList();
        var itemFacts = await StorageNames.ItemsAsync(items, missing.Select(position => position.ItemId), cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var created = 0;
        var linked = 0;
        try
        {
            foreach (var position in missing)
            {
                var existing = unlinked.FirstOrDefault(line => line.PositionId == position.PositionId);
                if (existing is not null)
                {
                    unlinked.Remove(existing);
                    await links.AddAsync(CustomerStoragePosition.Link(position.PositionId, order.Id, existing.Id), cancellationToken).ConfigureAwait(false);
                    linked++;
                    continue;
                }

                if (account is null)
                {
                    account = RentAccount.Create(customerId, RentAccountKind.CustomerStorage, order.DepartmentId);
                    await accounts.AddAsync(account, cancellationToken).ConfigureAwait(false);
                }

                var reference = new RentLineReference(
                    order.Id,
                    position.TaskId,
                    position.PositionId,
                    order.Number,
                    order.OrderDate,
                    position.TaskNumber,
                    order.DossierId,
                    dossier?.Number,
                    order.DepartmentId,
                    order.BranchId,
                    position.SchedulingDepartmentId,
                    IsOrderDeleted: false);
                var item = new RentItemSnapshot(
                    position.ItemId,
                    position.GroupTypeNumber,
                    position.IsWarehouseRent,
                    itemFacts.GetValueOrDefault(position.ItemId)?.HasSerialNumbers ?? false);
                var line = RentAccountLine.Create(account.Id, reference, item, now);
                await lines.AddAsync(line, cancellationToken).ConfigureAwait(false);
                await links.AddAsync(CustomerStoragePosition.Link(position.PositionId, order.Id, line.Id), cancellationToken).ConfigureAwait(false);
                created++;
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(CustomerStorageErrors.FromException(exception));
        }

        return Result.Ok(new OpenAttempt(new StorageAccountOpened(account?.Id.Value ?? Guid.Empty, created), Changed: created + linked > 0));
    }

    /// <summary>Ergebnis eines Versuchs; <c>Changed</c>: etwas angelegt oder verknüpft.</summary>
    private sealed record OpenAttempt(StorageAccountOpened Opened, bool Changed);
}

public sealed class BookRentLineValidator : AbstractValidator<BookRentLine>
{
    public BookRentLineValidator()
    {
        RuleFor(command => command.LineId).NotEmpty().WithMessage("Die Lagermiete-Zeile ist ein Pflichtfeld.");
        RuleFor(command => command.MoveType).IsInEnum().WithMessage("Der Typ ist ein Pflichtfeld (Einlagerung oder Auslagerung).");
        RuleFor(command => command.Quantity)
            .Must(quantity => quantity > 0m && decimal.Round(quantity, RentalValues.QuantityScale) == quantity && quantity <= RentalValues.QuantityMax)
            .WithMessage("Die Menge muss grösser als 0 sein und darf höchstens zwei Nachkommastellen haben.");
        RuleFor(command => command.ValueDate).NotEqual(default(DateOnly)).WithMessage("Die Valuta ist ein Pflichtfeld.");
        RuleFor(command => command.BookingText).MaximumLength(RentalValues.TextMaxLength)
            .WithMessage($"Der Buchungstext darf höchstens {RentalValues.TextMaxLength} Zeichen lang sein.");
    }
}

/// <summary>
/// «Buchung» Artikel (5.2, R-KL-13 bis R-KL-17): nur auf eine offene Zeile (F-KL-06); «Einlagerung» erhöht die Menge
/// (die erste Buchung setzt den Beginn auf die Valuta, VK-1), «Auslagerung» die Rücknahme höchstens bis zum Saldo
/// (F-KL-05). Text «Einlagerung für Kunde: ‹Kunde› ‹Buchungstext›» bzw. «Auslagerung für Kunde: …», Quelle «von Hand».
/// Ist die Zeile danach ganz zurückgebucht, werden ihre Güter an Lager ganz ausgelagert (R-KL-16) samt Belegung
/// (R-KL-19), alles in einer Speicherung. Recht <c>.edit</c>, Versionsmarke der Zeile. Auf einer Zeile eines gelöschten
/// Dossiers keine «Einlagerung» (R-KL-10; die «Auslagerung» bleibt möglich).
/// </summary>
public sealed class BookRentLineHandler(
    IRentAccountLineRepository lines,
    IRentAccountRepository accounts,
    ICustomerGoodRepository goods,
    IGoodsJournalRepository journal,
    IOccupancyWriter occupancy,
    IWarehouseNames names,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<BookRentLine>
{
    public async Task<Result> Handle(BookRentLine command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageEdit);
        if (access.IsFailed)
        {
            return access;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await StorageAccess.LoadLineAsync(lines, accounts, scope, command.LineId, command.ExpectedVersion, withEntries: true, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var (line, account) = loaded.Value;
        if (line.IsClosed)
        {
            return Result.Fail(StorageErrors.LineClosed("Die Lagermiete-Zeile ist geschlossen; gebucht wird nur auf eine offene Zeile."));
        }

        if (command.MoveType == RentMoveType.Delivery
            && await StorageAccess.IsDossierDeletedAsync(names, line.DossierId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(StorageErrors.DossierDeletedNoStoreIn());
        }

        var customers = await StorageNames.CustomersAsync(names, [account.CustomerId], cancellationToken).ConfigureAwait(false);
        var customerName = customers.GetValueOrDefault(account.CustomerId)?.Name ?? string.Empty;
        var now = clock.UtcNow;
        try
        {
            var text = StorageTexts.RentJournal(command.MoveType, customerName, command.BookingText);
            if (command.MoveType == RentMoveType.Delivery)
            {
                line.Deliver(RentJournalEntryId.New(), command.Quantity, command.ValueDate, text, RentEntrySource.Manual, positionId: null, movementId: null, now);
                return Result.Ok();
            }

            line.Return(RentJournalEntryId.New(), command.Quantity, command.ValueDate, text, RentEntrySource.Manual, movementId: null, now);
            if (line.ReturnedQuantity >= line.Quantity)
            {
                await RemoveGoodsOfLineAsync(line, command, now, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(CustomerStorageErrors.FromException(exception));
        }

        return Result.Ok();
    }

    /// <summary>
    /// R-KL-16: alle Güter an Lager der Zeile ganz auslagern – je Gut eine Journalzeile Typ 2 mit dem Bestand, Valuta der
    /// Buchung, Auftrag der Zeile, Text «Auslagerung für Kunde: ‹Beschreibung› ‹Buchungstext›» – und die Belegung der
    /// alten Orte ersetzen (R-KL-19).
    /// </summary>
    private async Task RemoveGoodsOfLineAsync(RentAccountLine line, BookRentLine command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var stored = await goods.ListStoredByLinesAsync([line.Id], cancellationToken).ConfigureAwait(false);
        var released = new List<StorageLocationId>();
        foreach (var good in stored.Where(good => good.IsStored && good.RentAccountLineId == line.Id).DistinctBy(good => good.Id))
        {
            var movement = good.RemoveAll();
            var text = StorageTexts.GoodsJournal(GoodsMovement.Remove, good.Description, command.BookingText, forCustomer: true);
            await journal.AddAsync(
                GoodsJournalEntry.Record(good, line.OrderId, movement, text, command.ValueDate, now, currentUser.Id?.Value),
                cancellationToken).ConfigureAwait(false);
            if (movement.From is { } from)
            {
                released.Add(from);
            }
        }

        if (released.Count > 0)
        {
            await occupancy.ReplaceAsync(released, cancellationToken).ConfigureAwait(false);
        }
    }
}

public sealed class SetRentLineClosedValidator : AbstractValidator<SetRentLineClosed>
{
    public SetRentLineClosedValidator()
    {
        RuleFor(command => command.LineId).NotEmpty().WithMessage("Die Lagermiete-Zeile ist ein Pflichtfeld.");
    }
}

/// <summary>
/// «Konto schliessen» / «Konto öffnen» (5.3, R-KL-18): schliessen nur eine offene, öffnen nur eine geschlossene Zeile;
/// der Saldo spielt keine Rolle (Gesamtplan G-W07); Rechnungen bleiben unverändert (F-KL-20). Recht <c>.edit</c>,
/// Versionsmarke der Zeile.
/// </summary>
public sealed class SetRentLineClosedHandler(
    IRentAccountLineRepository lines,
    IRentAccountRepository accounts,
    IWarehouseNames names,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<SetRentLineClosed>
{
    public async Task<Result> Handle(SetRentLineClosed command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.StorageEdit);
        if (access.IsFailed)
        {
            return access;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await StorageAccess.LoadLineAsync(lines, accounts, scope, command.LineId, command.ExpectedVersion, withEntries: false, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var line = loaded.Value.Line;
        if (command.IsClosed && line.IsClosed)
        {
            return Result.Fail(StorageErrors.LineClosed("Die Lagermiete-Zeile ist schon geschlossen."));
        }

        if (!command.IsClosed && !line.IsClosed)
        {
            return Result.Fail(StorageErrors.LineNotClosed());
        }

        try
        {
            if (command.IsClosed)
            {
                line.Close(RentCloseReason.Manual, clock.UtcNow);
            }
            else
            {
                line.Reopen();
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(CustomerStorageErrors.FromException(exception));
        }

        return Result.Ok();
    }
}
