using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Scheduling;

/// <summary>
/// «Serie» der Etappenliste: Dialog «Bestellung kopieren» (<c>X:1474-1538</c>; Entwurf 5.7, R-43 bis
/// R-47; Original <c>xsOrderManager.btnTaskSerialOK_Click</c>, <c>M:774-910</c>). Je Termin entsteht
/// eine Abschrift der Etappe mit Positionen, Adressen, Bedarf und Zuteilungen; Datum von = bis =
/// Termin, Status 15, nächste Nummer (R-46).
/// </summary>
/// <remarks>
/// <para>
/// Die Termine bildet <see cref="SeriesDates.Build"/>; die Funktion hat keine Obergrenze. Der Befehl
/// begrenzt deshalb vorher die Dauer (<see cref="OrderSchedulingRules.MaxSeriesDays"/>, Validator)
/// und danach die Zahl der Termine (<see cref="OrderSchedulingRules.MaxSeriesTasks"/>). Ergibt die
/// Serie keinen Termin, meldet der Server das (das Original tat still nichts, R-43).
/// </para>
/// <para>
/// «sofort disponieren» (R-47, N-10): Jede Abschrift durchläuft «Disponieren» mit denselben
/// Prüfungen (<see cref="TaskDispatch"/>); weil alle Abschriften die Angaben der Vorlage tragen, prüft
/// der Server sie einmal an der Vorlage, bevor er etwas anlegt. Recht wie «Disponieren» (Reg. C-049).
/// </para>
/// <para>
/// Sperren: Recht <see cref="OrderPermissions.Edit"/>, Auftrag änderbar (R-33, R-34: keine Serie im
/// gesperrten Dossier), kein Termin nach dem Abschlussdatum des Dossiers (Vertrag 2.9). Die Vorlage
/// selbst darf disponiert sein (wie «Kopieren»).
/// </para>
/// </remarks>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="TaskId">Die Etappe, die kopiert wird.</param>
/// <param name="From">Beginn der Seriendauer.</param>
/// <param name="To">Ende der Seriendauer (eingeschlossen).</param>
/// <param name="Weekdays">Die gewählten Wochentage.</param>
/// <param name="Interval">Wöchentlich: alle n Wochen; monatlich: der n-te Wochentag im Monat.</param>
/// <param name="Mode">Wöchentlich oder monatlich.</param>
/// <param name="ScheduleImmediately">«sofort disponieren (kann nicht rückgängig gemacht werden)».</param>
public sealed record CreateTaskSeries(
    Guid OrderId,
    Guid TaskId,
    DateOnly From,
    DateOnly To,
    IReadOnlyCollection<DayOfWeek> Weekdays,
    int Interval,
    SeriesMode Mode,
    bool ScheduleImmediately) : ICommand<TaskSeriesCreated>;

/// <summary>Ergebnis der Serie: die neuen Etappen und ihre Termine, in derselben Reihenfolge.</summary>
/// <param name="TaskIds">Ids der neuen Etappen.</param>
/// <param name="Dates">Ihre Termine, aufsteigend.</param>
/// <param name="Scheduled">Die neuen Etappen wurden sofort disponiert.</param>
public sealed record TaskSeriesCreated(IReadOnlyList<Guid> TaskIds, IReadOnlyList<DateOnly> Dates, bool Scheduled);

public sealed class CreateTaskSeriesValidator : AbstractValidator<CreateTaskSeries>
{
    public CreateTaskSeriesValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.From).NotEqual(default(DateOnly)).WithMessage(OrderTaskRules.DateRequiredMessage);
        RuleFor(command => command.To)
            .Must((command, to) => to > command.From)
            .WithMessage(OrderSchedulingRules.SeriesRangeMessage)
            .Must((command, to) => to.DayNumber - command.From.DayNumber <= OrderSchedulingRules.MaxSeriesDays)
            .WithMessage(OrderSchedulingRules.SeriesDurationMessage);
        RuleFor(command => command.Weekdays)
            .NotNull()
            .Must(weekdays => weekdays is { Count: > 0 })
            .WithMessage(OrderSchedulingRules.SeriesWeekdaysMessage)
            .Must(weekdays => weekdays is null || weekdays.All(day => Enum.IsDefined(day)))
            .WithMessage(OrderSchedulingRules.SeriesWeekdaysMessage);
        RuleFor(command => command.Mode).IsInEnum();
        RuleFor(command => command.Interval)
            .InclusiveBetween(1, OrderSchedulingRules.MaxWeeklyInterval)
            .When(command => command.Mode == SeriesMode.Weekly)
            .WithMessage(OrderSchedulingRules.SeriesWeeklyIntervalMessage);
        RuleFor(command => command.Interval)
            .InclusiveBetween(1, SeriesDates.MaxOrdinal)
            .When(command => command.Mode == SeriesMode.Monthly)
            .WithMessage(OrderSchedulingRules.SeriesMonthlyIntervalMessage);
    }
}

public sealed class CreateTaskSeriesHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    IOrderAccessGuard guard,
    IDossierDirectory dossiers,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<CreateTaskSeries, TaskSeriesCreated>
{
    public async Task<Result<TaskSeriesCreated>> Handle(CreateTaskSeries command, CancellationToken cancellationToken)
    {
        var permission = Result.Merge(
            OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.Edit),
            command.ScheduleImmediately ? OrderSchedulingPermission.Ensure(currentUser) : Result.Ok());
        if (permission.IsFailed)
        {
            return Result.Fail<TaskSeriesCreated>(permission.Errors.DistinctBy(error => error.Message).ToList());
        }

        var loaded = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<TaskSeriesCreated>(loaded.Errors);
        }

        var order = loaded.Value;
        var found = await OrderTaskSupport.LoadTaskAsync(tasks, order, command.TaskId, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<TaskSeriesCreated>(found.Errors);
        }

        var source = found.Value;
        var dates = SeriesDates.Build(command.From, command.To, command.Weekdays.ToHashSet(), command.Interval, command.Mode);
        if (dates.Count == 0)
        {
            return Result.Fail<TaskSeriesCreated>(OrderTaskSupport.Rule(
                OrderSchedulingRules.SeriesWithoutDates,
                "Im gewählten Zeitraum fällt kein Termin auf die gewählten Wochentage; es wurde nichts angelegt."));
        }

        if (dates.Count > OrderSchedulingRules.MaxSeriesTasks)
        {
            return Result.Fail<TaskSeriesCreated>(OrderTaskSupport.Rule(
                OrderSchedulingRules.SeriesTooLarge,
                $"Die Serie ergäbe {dates.Count} Bestellungen; höchstens {OrderSchedulingRules.MaxSeriesTasks} sind möglich. Bitte den Zeitraum kürzen."));
        }

        var closing = await OrderTaskSupport.EnsureBeforeClosingAsync(dossiers, order, dates[^1], null, cancellationToken);
        if (closing.IsFailed)
        {
            return Result.Fail<TaskSeriesCreated>(closing.Errors);
        }

        var sourcePositions = (await positions.ListByTaskAsync(source.Id, cancellationToken)).Where(entry => !entry.IsDeleted).ToList();
        var sourceAddresses = (await addresses.ListByTaskAsync(source.Id, cancellationToken)).Where(entry => !entry.IsDeleted).ToList();
        var sourceRequirements = (await requirements.ListByTaskAsync(source.Id, cancellationToken)).Where(entry => !entry.IsDeleted).ToList();
        var sourceAssignments = (await assignments.ListByTaskAsync(source.Id, cancellationToken)).Where(entry => !entry.IsDeleted).ToList();

        if (command.ScheduleImmediately)
        {
            var ready = TaskDispatch.Check(
                source.ShowInScheduling,
                source.SchedulingDepartmentId,
                source.DepotTimeFrom,
                sourceRequirements.Count,
                sourceAssignments.Count);
            if (ready.IsFailed)
            {
                return Result.Fail<TaskSeriesCreated>(ready.Errors);
            }
        }

        try
        {
            // Die nächste Nummer liest die Datenbank; die neuen Etappen sind dort noch nicht gespeichert.
            var nextNumber = await tasks.NextNumberAsync(order.Id, cancellationToken);
            var addedTasks = new List<OrderTask>(dates.Count);
            var addedPositions = new List<OrderPosition>();
            foreach (var date in dates)
            {
                var copy = OrderTask.Create(OrderTaskId.New(), order.Id, nextNumber + addedTasks.Count, source.ToData() with { DateFrom = date, DateTo = date });
                await tasks.AddAsync(copy, cancellationToken);
                addedTasks.Add(copy);

                foreach (var position in sourcePositions)
                {
                    var duplicate = OrderPosition.Create(OrderPositionId.New(), order.Id, copy.Id, position.Sequence, position.ToItem(), position.ToData());
                    await positions.AddAsync(duplicate, cancellationToken);
                    addedPositions.Add(duplicate);
                }

                foreach (var address in sourceAddresses)
                {
                    await addresses.AddAsync(OrderTaskAddress.Create(OrderTaskAddressId.New(), copy.Id, address.SortOrder, address.ToData()), cancellationToken);
                }

                foreach (var requirement in sourceRequirements)
                {
                    await requirements.AddAsync(OrderTaskRequirement.Create(OrderTaskRequirementId.New(), copy.Id, requirement.ToData()), cancellationToken);
                }

                var copiedAssignments = new List<OrderTaskAssignment>(sourceAssignments.Count);
                foreach (var assignment in sourceAssignments)
                {
                    var data = OrderTaskCommandSupport.CopyOf(assignment) with { DateFrom = date, DateTo = date };
                    var duplicate = OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), copy.Id, data);
                    await assignments.AddAsync(duplicate, cancellationToken);
                    copiedAssignments.Add(duplicate);
                }

                if (command.ScheduleImmediately)
                {
                    TaskDispatch.Dispatch(copy, copiedAssignments, assignments);
                }
            }

            if (addedPositions.Count > 0)
            {
                await recalculator.RecalculateAsync(order, new OrderRecalculationChanges(addedTasks, addedPositions), cancellationToken);
            }

            foreach (var task in addedTasks)
            {
                await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            }

            return Result.Ok(new TaskSeriesCreated(addedTasks.Select(task => task.Id.Value).ToList(), dates, command.ScheduleImmediately));
        }
        catch (DomainException exception)
        {
            return Result.Fail<TaskSeriesCreated>(BusinessRuleError.FromException(exception));
        }
    }
}
