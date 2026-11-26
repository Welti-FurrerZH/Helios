using FluentResults;
using FluentValidation;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.Planning;

/// <summary>
/// Maske «Planung» (Entwurf Disposition 5.8, 8.5; Original <c>usp_ORDE_Planning</c>): die Etappen eines
/// Bereichs über mehrere Tage, je Funktion die verfügbare Menge und die Restmenge je Tag und Schritt,
/// die Abzüge und die Ressourcen-Übersicht. Reine Leseabfrage; verlangt
/// <c>disposition.planning.view</c>. Den Bereich wählen alle frei (R-09).
/// </summary>
/// <param name="From">Erster Tag.</param>
/// <param name="To">Letzter Tag (eingeschlossen), höchstens 92 Tage nach dem ersten.</param>
/// <param name="DepartmentId">Der Bereich: Dispositionsbereich der Etappen und Bereich der Ressourcen.</param>
/// <param name="OrderStatus">Status des Auftragskopfs (Liste 1092); ohne Angabe oder 0 gilt 15 bis 50.</param>
public sealed record GetPlanning(DateOnly From, DateOnly To, Guid DepartmentId, int? OrderStatus = null) : IQuery<PlanningDto>;

/// <summary>
/// Angebot an das Dashboard (Kachel «Dispoauslastung», Entwurf 6.4): je Tag und Tagesabschnitt der
/// Bedarf an Personen, Fahrzeugen und je Funktion (R-33), für Aufträge mit Kopfstatus 15 bis 50.
/// Verlangt nur eine Anmeldung.
/// </summary>
/// <param name="From">Erster Tag.</param>
/// <param name="To">Letzter Tag (eingeschlossen), höchstens 92 Tage nach dem ersten.</param>
/// <param name="DepartmentId">Der Dispositionsbereich.</param>
public sealed record GetPlanningDayParts(DateOnly From, DateOnly To, Guid DepartmentId) : IQuery<IReadOnlyList<PlanningDayPartsDto>>;

public sealed class GetPlanningValidator : AbstractValidator<GetPlanning>
{
    public GetPlanningValidator()
    {
        RuleFor(query => query.From).NotEqual(default(DateOnly)).WithMessage(PlanningRules.DateRequiredMessage);
        RuleFor(query => query.To)
            .Must((query, to) => to >= query.From)
            .WithMessage(PlanningRules.RangeOrderMessage)
            .Must((query, to) => to < query.From || PlanningGrid.IsValidRange(query.From, to))
            .WithMessage(PlanningRules.RangeTooLongMessage);
        RuleFor(query => query.DepartmentId).NotEmpty().WithMessage(PlanningRules.DepartmentRequiredMessage);
        RuleFor(query => query.OrderStatus).Must(status => status is null or >= 0).WithMessage(PlanningRules.OrderStatusMessage);
    }
}

public sealed class GetPlanningDayPartsValidator : AbstractValidator<GetPlanningDayParts>
{
    public GetPlanningDayPartsValidator()
    {
        RuleFor(query => query.From).NotEqual(default(DateOnly)).WithMessage(PlanningRules.DateRequiredMessage);
        RuleFor(query => query.To)
            .Must((query, to) => to >= query.From)
            .WithMessage(PlanningRules.RangeOrderMessage)
            .Must((query, to) => to < query.From || PlanningGrid.IsValidRange(query.From, to))
            .WithMessage(PlanningRules.RangeTooLongMessage);
        RuleFor(query => query.DepartmentId).NotEmpty().WithMessage(PlanningRules.DepartmentRequiredMessage);
    }
}

public sealed class GetPlanningHandler(
    IDispositionOrderGateway orders,
    IDispositionResourceDirectory resources,
    IDispositionItemFunctions itemFunctions,
    IDispositionNames names,
    ICurrentUser currentUser)
    : IQueryHandler<GetPlanning, PlanningDto>
{
    public async Task<Result<PlanningDto>> Handle(GetPlanning query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var permission = DispositionPermissions.EnsurePermission(currentUser, DispositionPermissions.PlanningView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await PlanningSource.LoadAsync(query.From, query.To, query.DepartmentId, query.OrderStatus, orders, resources, itemFunctions, names, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var source = loaded.Value;

        // Ressourcen: verfügbar zählt nur der gewählte Bereich; die Namen der Zuteilungen brauchen alle Bereiche.
        var staff = await resources.ListStaffAsync([], cancellationToken);
        var vehicles = await resources.ListVehiclesAsync([], cancellationToken);
        var agencyResources = await resources.ListAgencyResourcesAsync(query.DepartmentId, query.From, query.To, cancellationToken);
        var absences = await resources.ListAbsencesAsync(query.From, query.To, cancellationToken);

        var available = PlanningCalculation.Available(staff, vehicles, query.DepartmentId);
        var deductions = PlanningCalculation.Deductions(
            query.From,
            query.To,
            query.DepartmentId,
            source.Rows,
            staff,
            vehicles,
            absences,
            agencyResources,
            source.LockedTasks);
        var rows = PlanningCalculation.Rows(query.From, query.To, source.Rows, available, source.Tasks, deductions);
        var dayParts = PlanningCalculation.DayParts(query.From, query.To, source.Rows, source.Tasks);

        var planningNames = await LoadNamesAsync(source, staff, vehicles, agencyResources, cancellationToken);
        var timed = new List<BoardTaskDto>();
        var untimed = new List<BoardTaskDto>();
        foreach (var task in source.Tasks)
        {
            if (task.Window is not null)
            {
                timed.Add(PlanningTaskMapper.ToBoardTask(task, planningNames));
            }
            else if (task.Task.Status < BoardTaskStates.ScheduledStatus)
            {
                // «Überlappender Auftrag»: ohne Zeit und noch nicht disponiert (usp_ORDE_Planning.sql:967-968).
                untimed.Add(PlanningTaskMapper.ToBoardTask(task, planningNames));
            }
        }

        return Result.Ok(new PlanningDto(
            PlanningTaskMapper.Ordered(timed).ToList(),
            PlanningTaskMapper.Ordered(untimed).ToList(),
            rows,
            deductions,
            dayParts,
            PlanningGrid.StartUnit(PlanningGrid.Days(query.From, query.To))));
    }

    private async Task<PlanningNames> LoadNamesAsync(
        PlanningSourceData source,
        IReadOnlyList<DispoStaff> staff,
        IReadOnlyList<DispoVehicle> vehicles,
        IReadOnlyList<DispoAgencyResource> agencyResources,
        CancellationToken cancellationToken)
    {
        var result = new PlanningNames();
        foreach (var dossier in source.Dossiers.Values)
        {
            result.Dossiers.TryAdd(dossier.Id, dossier);
        }

        foreach (var function in source.Functions)
        {
            result.Functions.TryAdd(function.Id, function);
        }

        foreach (var entry in staff)
        {
            result.Resources.TryAdd((DispoResourceKinds.Employee, entry.Id), entry.DisplayName);
        }

        foreach (var entry in vehicles)
        {
            result.Resources.TryAdd((DispoResourceKinds.Vehicle, entry.Id), entry.DisplayName);
        }

        foreach (var entry in agencyResources)
        {
            result.Resources.TryAdd((entry.ResourceKind, entry.Id), entry.Name);
        }

        var customerIds = source.Tasks.Select(task => task.Task.CustomerId).OfType<Guid>().Distinct().ToList();
        if (customerIds.Count > 0)
        {
            foreach (var customer in await names.GetCustomersAsync(customerIds, cancellationToken))
            {
                result.Customers.TryAdd(customer.Id, customer);
            }
        }

        var addressIds = result.Customers.Values.Select(customer => customer.AddressId)
            .Concat(source.Tasks.Select(task => task.Detail?.OrderAddressId))
            .OfType<Guid>()
            .Distinct()
            .ToList();
        if (addressIds.Count > 0)
        {
            foreach (var address in await names.GetAddressesAsync(addressIds, cancellationToken))
            {
                result.Addresses.TryAdd(address.Id, address);
            }
        }

        return result;
    }
}

public sealed class GetPlanningDayPartsHandler(
    IDispositionOrderGateway orders,
    IDispositionResourceDirectory resources,
    IDispositionItemFunctions itemFunctions,
    IDispositionNames names,
    ICurrentUser currentUser)
    : IQueryHandler<GetPlanningDayParts, IReadOnlyList<PlanningDayPartsDto>>
{
    public async Task<Result<IReadOnlyList<PlanningDayPartsDto>>> Handle(GetPlanningDayParts query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var signedIn = DispositionPermissions.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var loaded = await PlanningSource.LoadAsync(query.From, query.To, query.DepartmentId, null, orders, resources, itemFunctions, names, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var source = loaded.Value;
        return Result.Ok(PlanningCalculation.DayParts(query.From, query.To, source.Rows, source.Tasks));
    }
}
