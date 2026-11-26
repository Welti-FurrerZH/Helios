using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Inbound;

public sealed class BookReturnMessageValidator : AbstractValidator<BookReturnMessage>
{
    public BookReturnMessageValidator() =>
        RuleFor(command => command.MessageId).NotEmpty().WithMessage("Die Rückdatei fehlt.");
}

public sealed class RetryReturnMessageValidator : AbstractValidator<RetryReturnMessage>
{
    public RetryReturnMessageValidator() =>
        RuleFor(command => command.MessageId).NotEmpty().WithMessage("Die Rückdatei fehlt.");
}

/// <summary>
/// 5.5 Schritte 5 bis 7 für den Dienst <c>tablet-inbound</c> (der Dienst hält die Sperre). Ereignisse
/// gehen in den Lauf «Einlesen» des Tages. Siehe <see cref="TabletReturnBooker"/>.
/// </summary>
public sealed class BookReturnMessageHandler(
    TabletOptions options,
    ITabletInboundRepository inbound,
    TabletReturnBooker booker,
    TabletInboundRunLog runs,
    ICurrentUser currentUser)
    : ICommandHandler<BookReturnMessage, ReturnBookingDto>
{
    public async Task<Result<ReturnBookingDto>> Handle(BookReturnMessage command, CancellationToken cancellationToken)
    {
        var access = TabletInboundAccess.Ensure(currentUser, TabletPermissions.Run, TabletPermissions.Send);
        if (access.IsFailed)
        {
            return access;
        }

        var active = TabletInboundGate.EnsureBooking(options);
        if (active.IsFailed)
        {
            return active;
        }

        var message = await inbound.FindAsync(command.MessageId, cancellationToken);
        if (message is null)
        {
            return Result.Fail<ReturnBookingDto>(NotFoundError.For<TabletInboundMessage>(command.MessageId));
        }

        var run = await runs.GetDailyAsync(cancellationToken);
        return await booker.BookAsync(message, run, cancellationToken);
    }
}

/// <summary>
/// «Erneut verbuchen» (5.5, XF-08): bucht eine Rückdatei im Zustand 1 oder 4 erneut, auch nach dem
/// Fehlerordner. Recht <c>tablet.transfer.send</c>. Nimmt die Sperre des Dienstes; läuft gerade ein
/// Schritt, scheitert der Aufruf mit <see cref="TabletInboundRules.ReturnBusy"/>. Ist danach nicht
/// verbucht, scheitert der Aufruf mit dem Grund (festgehalten ist er schon).
/// </summary>
public sealed class RetryReturnMessageHandler(
    TabletOptions options,
    ITabletInboundRepository inbound,
    TabletReturnBooker booker,
    TabletInboundRunLog runs,
    ITabletStepLock stepLock,
    ITabletUnitOfWork unitOfWork,
    ICurrentUser currentUser)
    : ICommandHandler<RetryReturnMessage, ReturnBookingDto>
{
    public async Task<Result<ReturnBookingDto>> Handle(RetryReturnMessage command, CancellationToken cancellationToken)
    {
        var access = TabletInboundAccess.Ensure(currentUser, TabletPermissions.Send);
        if (access.IsFailed)
        {
            return access;
        }

        var active = TabletInboundGate.EnsureBooking(options);
        if (active.IsFailed)
        {
            return active;
        }

        if (booker.MissingPort is { } port)
        {
            return Result.Fail<ReturnBookingDto>(Helios.Shared.Application.Business.IntegrationErrors.Unavailable(port));
        }

        // Erst die Sperre, dann lesen: Der Dienst kann die Rückdatei eben verbucht haben.
        var lease = await stepLock.TryAcquireAsync(TabletInboundRules.StepLockName, cancellationToken);
        if (lease is null)
        {
            return Result.Fail<ReturnBookingDto>(TabletErrors.Rule(TabletInboundRules.ReturnBusy, "Das Einlesen läuft gerade; bitte in einer Minute erneut versuchen."));
        }

        await using (lease)
        {
            var message = await inbound.FindAsync(command.MessageId, cancellationToken);
            if (message is null)
            {
                return Result.Fail<ReturnBookingDto>(NotFoundError.For<TabletInboundMessage>(command.MessageId));
            }

            if (!message.CanRetry)
            {
                return Result.Fail<ReturnBookingDto>(TabletErrors.Rule(TabletInboundRules.ReturnNotRetryable, "Die Rückdatei ist bereits verbucht oder ersetzt."));
            }

            var run = await runs.StartAsync(TabletRunKinds.Inbound, currentUser.Id?.Value, cancellationToken);
            var result = await booker.BookAsync(message, run, cancellationToken);
            var booked = result.IsSuccess && result.Value.Booked;
            runs.Finish(
                run,
                string.Create(CultureInfo.InvariantCulture, $"Erneut verbuchen {message.ExternalOrderId}: {(booked ? "verbucht" : "nicht verbucht")}."),
                withErrors: !booked);

            // Die Rückdatei ist schon gespeichert; der Lauf noch nicht. Gespeichert wird nur im Modul Tablet
            // und unter der Sperre (ein gescheiterter Befehl des Auftrags speichert sonst nichts).
            await unitOfWork.SaveChangesAsync(cancellationToken);

            if (result.IsFailed)
            {
                return result;
            }

            return result.Value.Booked
                ? result
                : Result.Fail<ReturnBookingDto>(TabletErrors.Rule(result.Value.Rule ?? TabletInboundRules.ReturnNotRetryable, result.Value.Message));
        }
    }
}

/// <summary>Schalter der Verbuchung.</summary>
internal static class TabletInboundGate
{
    /// <summary>Verbucht wird nur mit Hauptschalter, eingeschalteter Richtung und ohne Probelauf (3.3).</summary>
    public static Result EnsureBooking(TabletOptions options)
    {
        if (!options.IsInboundActive)
        {
            return Result.Fail(TabletErrors.Rule(TabletRules.TransferDisabled, "Das Einlesen der Rückdateien ist ausgeschaltet."));
        }

        return options.DryRun
            ? Result.Fail(TabletErrors.Rule(TabletRules.TransferDisabled, "Probelauf: Rückdateien werden nicht verbucht."))
            : Result.Ok();
    }
}
