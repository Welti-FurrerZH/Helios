using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Rental.Accounts;

public sealed class BookRentMovementValidator : AbstractValidator<BookRentMovement>
{
    public BookRentMovementValidator()
    {
        RuleFor(command => command.LineId).NotEmpty().WithMessage("Die Position ist ein Pflichtfeld.");
        RuleFor(command => command.MoveType).IsInEnum().WithMessage("Der Typ ist ein Pflichtfeld (Lieferung oder Rücknahme).");
        RuleFor(command => command.Quantity)
            .Must(quantity => quantity > 0m && decimal.Round(quantity, RentalValues.QuantityScale) == quantity && quantity <= RentalValues.QuantityMax)
            .WithMessage("Die Menge muss grösser als 0 sein und darf höchstens zwei Nachkommastellen haben.");
        RuleFor(command => command.ValueDate).NotEqual(default(DateOnly)).WithMessage("Die Valuta ist ein Pflichtfeld.");
        RuleFor(command => command.Text)
            .Must((command, text) => !Enum.IsDefined(command.MoveType) || RentLineRules.BookingText(command.MoveType, text).Length <= RentalValues.TextMaxLength)
            .WithMessage($"Der Text der Journalzeile darf höchstens {RentalValues.TextMaxLength} Zeichen lang sein.");
    }
}

/// <summary>
/// «Buchung» (R-07 bis R-10): nur auf eine offene Position (sonst Meldung, F-03); Lieferung erhöht die Menge,
/// Rücknahme die Rücknahme, höchstens bis zum Saldo (sonst Ablehnung, F-04); Text nach R-09, Quelle «von Hand».
/// Recht <c>manage</c>, Versionsmarke der Position.
/// </summary>
public sealed class BookRentMovementHandler(IRentAccountLineRepository lines, IDateTimeProvider clock, ICurrentUser currentUser)
    : ICommandHandler<BookRentMovement>
{
    public async Task<Result> Handle(BookRentMovement command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.Manage);
        if (access.IsFailed)
        {
            return access;
        }

        var loaded = await RentLineCommands.LoadAsync(lines, command.LineId, command.ExpectedVersion, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var line = loaded.Value;
        if (!RentLineRules.CanBook(line))
        {
            return Result.Fail(RentLineCommands.LineClosed("Die Position ist geschlossen; gebucht wird nur auf eine offene Position."));
        }

        try
        {
            var text = RentLineRules.BookingText(command.MoveType, command.Text);
            var now = clock.UtcNow;
            if (command.MoveType == RentMoveType.Delivery)
            {
                line.Deliver(RentJournalEntryId.New(), command.Quantity, command.ValueDate, text, RentEntrySource.Manual, positionId: null, movementId: null, now);
            }
            else
            {
                line.Return(RentJournalEntryId.New(), command.Quantity, command.ValueDate, text, RentEntrySource.Manual, movementId: null, now);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(RentalErrors.FromException(exception));
        }

        return Result.Ok();
    }
}

/// <summary>
/// «Konto schliessen» (R-11, R-13): nur offene Position mit Saldo &gt; 0 – die Bedingung prüft dieser Befehl,
/// <see cref="RentAccountLine.Close"/> selbst nicht (Kundenlager). Grund «von Hand»; Rechnungen bleiben
/// unverändert (F-05). Recht <c>manage</c>, Versionsmarke.
/// </summary>
public sealed class CloseRentLineHandler(IRentAccountLineRepository lines, IDateTimeProvider clock, ICurrentUser currentUser)
    : ICommandHandler<CloseRentLine>
{
    public async Task<Result> Handle(CloseRentLine command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.Manage);
        if (access.IsFailed)
        {
            return access;
        }

        var loaded = await RentLineCommands.LoadAsync(lines, command.LineId, command.ExpectedVersion, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var line = loaded.Value;
        if (line.IsClosed)
        {
            return Result.Fail(RentLineCommands.LineClosed("Die Position ist schon geschlossen."));
        }

        if (!RentLineRules.CanClose(line))
        {
            return Result.Fail(RentalErrors.Rule(RentalErrors.BalanceZeroRule, "Geschlossen wird nur eine Position mit Saldo grösser als 0."));
        }

        try
        {
            line.Close(RentCloseReason.Manual, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Result.Fail(RentalErrors.FromException(exception));
        }

        return Result.Ok();
    }
}

/// <summary>«Konto öffnen» (R-12, R-13): nur geschlossene Position; Rechnungen bleiben unverändert (F-05). Recht <c>manage</c>, Versionsmarke.</summary>
public sealed class ReopenRentLineHandler(IRentAccountLineRepository lines, ICurrentUser currentUser)
    : ICommandHandler<ReopenRentLine>
{
    public async Task<Result> Handle(ReopenRentLine command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.Manage);
        if (access.IsFailed)
        {
            return access;
        }

        var loaded = await RentLineCommands.LoadAsync(lines, command.LineId, command.ExpectedVersion, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        try
        {
            loaded.Value.Reopen();
        }
        catch (DomainException exception)
        {
            return Result.Fail(RentalErrors.FromException(exception));
        }

        return Result.Ok();
    }
}

/// <summary>
/// «Offener Saldo Verkauf» (R-14 bis R-19): nur offene Position mit Saldo &gt; 0 (sonst Meldung, F-03, F-06);
/// genau ein Verkaufsartikel (R-15); zuerst die Verkaufsposition im Auftrag (fremdes Schreiben vor dem eigenen,
/// wiederholbar mit derselben abgeleiteten Id, R-19), dann Journal «Verkauf» und Schliessen mit Grund «Verkauf»
/// (R-17, R-18), dann die Seriennummern. Recht <c>edit</c>, Versionsmarke. Liefert die Id der Verkaufsposition.
/// </summary>
public sealed class SellRentBalanceHandler(
    IRentAccountLineRepository lines,
    IRentOrderDirectory orders,
    IRentItemPricing pricing,
    IRentSerialNumbers serialNumbers,
    RentalSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<SellRentBalance, Guid>
{
    public async Task<Result<Guid>> Handle(SellRentBalance command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.Edit);
        if (access.IsFailed)
        {
            return Result.Fail<Guid>(access.Errors);
        }

        var loaded = await RentLineCommands.LoadAsync(lines, command.LineId, command.ExpectedVersion, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var line = loaded.Value;
        if (line.IsClosed)
        {
            return Result.Fail<Guid>(RentLineCommands.LineClosed("Die Position ist geschlossen; verkauft wird nur der Saldo einer offenen Position."));
        }

        if (!RentLineRules.CanSell(line))
        {
            return Result.Fail<Guid>(RentalErrors.Rule(RentalErrors.BalanceZeroRule, "Verkauft wird nur ein Saldo grösser als 0."));
        }

        if (!orders.IsAvailable)
        {
            return Result.Fail<Guid>(IntegrationErrors.Unavailable(UnavailableRentOrderDirectory.PortName));
        }

        if (!pricing.IsAvailable)
        {
            return Result.Fail<Guid>(IntegrationErrors.Unavailable(UnavailableRentItemPricing.PortName));
        }

        var saleItem = await FindSaleItemAsync(line.ItemId, cancellationToken).ConfigureAwait(false);
        if (saleItem.IsFailed)
        {
            return Result.Fail<Guid>(saleItem.Errors);
        }

        var positionId = RentDeterministicIds.SalePosition(line.Id, line.SaleCount);
        var today = clock.Today;
        var position = await orders.AddSalePositionAsync(
                new RentSalePositionRequest(positionId, line.OrderId, line.TaskId, saleItem.Value, line.Balance, today, settings.SaleFallbackPriceListLegacyId),
                cancellationToken)
            .ConfigureAwait(false);
        if (position.IsFailed)
        {
            return Result.Fail<Guid>(position.Errors);
        }

        try
        {
            line.SellBalance(saleItem.Value, positionId, today, clock.UtcNow);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(RentalErrors.FromException(exception));
        }

        var serials = await serialNumbers.MarkSoldAsync(line.Id.Value, positionId, cancellationToken).ConfigureAwait(false);
        return serials.IsFailed ? Result.Fail<Guid>(serials.Errors) : Result.Ok(positionId);
    }

    /// <summary>R-15: genau ein Verkaufsartikel zum Mietartikel.</summary>
    private async Task<Result<Guid>> FindSaleItemAsync(Guid rentItemId, CancellationToken cancellationToken)
    {
        var found = await pricing.FindSaleItemsAsync([rentItemId], cancellationToken).ConfigureAwait(false);
        var candidates = found
            .Where(entry => entry.RentItemId == rentItemId)
            .SelectMany(entry => entry.SaleItemIds)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        return candidates.Count switch
        {
            0 => Result.Fail<Guid>(RentalErrors.NoSaleItem()),
            1 => Result.Ok(candidates[0]),
            _ => Result.Fail<Guid>(RentalErrors.SaleItemAmbiguous()),
        };
    }
}

/// <summary>Gemeinsames der Befehle der Maske.</summary>
public static class RentLineCommands
{
    /// <summary>Lädt die Position mit Journal und prüft die Versionsmarke (R-10, R-13; 409 bei Konflikt).</summary>
    public static async Task<Result<RentAccountLine>> LoadAsync(IRentAccountLineRepository lines, Guid lineId, uint expectedVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var line = lineId == Guid.Empty ? null : await lines.GetWithEntriesAsync(RentAccountLineId.From(lineId), cancellationToken).ConfigureAwait(false);
        if (line is null)
        {
            return Result.Fail<RentAccountLine>(RentalErrors.LineNotFound(lineId));
        }

        return line.Version == expectedVersion ? Result.Ok(line) : Result.Fail<RentAccountLine>(RentalErrors.VersionConflict());
    }

    /// <summary>Die Position ist geschlossen (R-07, R-14; Original ohne Meldung, F-03).</summary>
    public static BusinessRuleError LineClosed(string message) => RentalErrors.Rule(RentalErrors.LineClosedRule, message);
}
