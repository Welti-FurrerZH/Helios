using FluentResults;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.Vehicles;

/// <summary>
/// Alle Fahrzeuge des Mandanten, auch die nicht aktiven, nach Fahrzeugnummer (Altsystem:
/// <c>usp_VEHI_InitVehicle</c>).
/// </summary>
/// <remarks>
/// Das Altsystem zeigte nur die Fahrzeuge des Bereichs, in dem der Benutzer gerade arbeitet. Hier
/// erscheinen alle; die Maske filtert nach Bereich.
/// </remarks>
public sealed record ListVehicles : IQuery<IReadOnlyList<VehicleDto>>;

public sealed class ListVehiclesHandler(
    IVehicleRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListVehicles, IReadOnlyList<VehicleDto>>
{
    public async Task<Result<IReadOnlyList<VehicleDto>>> Handle(ListVehicles query, CancellationToken cancellationToken)
    {
        var permission = VehicleSupport.EnsurePermission(currentUser, VehiclePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicles = await repository.ListAsync(cancellationToken);

        IReadOnlyList<VehicleDto> result = vehicles
            .InDisplayOrder()
            .Select(vehicle => vehicle.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Fahrzeug.</summary>
public sealed record GetVehicle(Guid Id) : IQuery<VehicleDto>;

public sealed class GetVehicleHandler(
    IVehicleRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetVehicle, VehicleDto>
{
    public async Task<Result<VehicleDto>> Handle(GetVehicle query, CancellationToken cancellationToken)
    {
        var permission = VehicleSupport.EnsurePermission(currentUser, VehiclePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicle = await repository.GetByIdAsync(VehicleId.From(query.Id), cancellationToken);
        return vehicle is null
            ? Result.Fail<VehicleDto>(VehicleSupport.VehicleNotFound(query.Id))
            : Result.Ok(vehicle.ToDto());
    }
}

/// <summary>
/// Auswahlliste der Fahrzeuge für andere Masken (Einsatzplanung, Auftrag, Nachkalkulation).
/// Verlangt nur eine Anmeldung, kein Recht auf die Maske «Fahrzeug».
/// </summary>
/// <param name="IncludeInactive">
/// Auch nicht aktive Fahrzeuge liefern, um eine bestehende Zuordnung zu beschriften. Für neue
/// Zuordnungen werden nur aktive angeboten (Altsystem: <c>IsActive = 1</c> in
/// <c>usp_VEHI_GetVehicleAvailable</c>).
/// </param>
/// <param name="DepartmentId">Nur Fahrzeuge dieses Bereichs. Ohne Angabe alle Bereiche.</param>
/// <param name="FunctionId">Nur Fahrzeuge dieses Fahrzeugtyps. Ohne Angabe alle Typen.</param>
public sealed record ListVehicleOptions(
    bool IncludeInactive = false,
    Guid? DepartmentId = null,
    Guid? FunctionId = null) : IQuery<IReadOnlyList<VehicleOptionDto>>;

public sealed class ListVehicleOptionsHandler(
    IVehicleRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListVehicleOptions, IReadOnlyList<VehicleOptionDto>>
{
    public async Task<Result<IReadOnlyList<VehicleOptionDto>>> Handle(ListVehicleOptions query, CancellationToken cancellationToken)
    {
        var signedIn = VehicleSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var vehicles = await repository.ListAsync(cancellationToken);

        IReadOnlyList<VehicleOptionDto> result = vehicles
            .Where(vehicle => query.IncludeInactive || vehicle.IsActive)
            .Where(vehicle => query.DepartmentId is null || vehicle.DepartmentId == query.DepartmentId)
            .Where(vehicle => query.FunctionId is null || vehicle.FunctionId?.Value == query.FunctionId)
            .InDisplayOrder()
            .Select(vehicle => vehicle.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Ausfälle eines Fahrzeugs im Zeitraum, beide Tage eingeschlossen (Altsystem:
/// <c>usp_VEHI_GetVehicleLeaveDetail</c>, erste Ergebnismenge).
/// </summary>
public sealed record ListVehicleLeaves(Guid VehicleId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<VehicleLeaveDto>>;

public sealed class ListVehicleLeavesHandler(
    IVehicleRepository vehicles,
    IVehicleLeaveRepository leaves,
    ICurrentUser currentUser)
    : IQueryHandler<ListVehicleLeaves, IReadOnlyList<VehicleLeaveDto>>
{
    public async Task<Result<IReadOnlyList<VehicleLeaveDto>>> Handle(ListVehicleLeaves query, CancellationToken cancellationToken)
    {
        var permission = VehicleSupport.EnsurePermission(currentUser, VehiclePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicleId = VehicleId.From(query.VehicleId);
        if (!await vehicles.ExistsAsync(vehicleId, cancellationToken))
        {
            return Result.Fail<IReadOnlyList<VehicleLeaveDto>>(VehicleSupport.VehicleNotFound(query.VehicleId));
        }

        // Ein Zeitraum, der vor seinem Beginn endet, enthält keinen Tag.
        IReadOnlyList<VehicleLeave> found = [];
        if (query.To >= query.From)
        {
            found = await leaves.ListForVehicleAsync(vehicleId, query.From, query.To, cancellationToken);
        }

        IReadOnlyList<VehicleLeaveDto> result = found
            .InDisplayOrder()
            .Select(leave => leave.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Ausfälle aller Fahrzeuge im Zeitraum, beide Tage eingeschlossen, für Einsatzplanung und
/// Dashboard. Verlangt nur eine Anmeldung. Der Zeitraum umfasst höchstens 400 Tage; ein längerer
/// wird am Ende gekürzt.
/// </summary>
public sealed record ListVehicleLeavesInRange(DateOnly From, DateOnly To) : IQuery<IReadOnlyList<VehicleLeaveDto>>;

public sealed class ListVehicleLeavesInRangeHandler(
    IVehicleLeaveRepository leaves,
    ICurrentUser currentUser)
    : IQueryHandler<ListVehicleLeavesInRange, IReadOnlyList<VehicleLeaveDto>>
{
    public async Task<Result<IReadOnlyList<VehicleLeaveDto>>> Handle(ListVehicleLeavesInRange query, CancellationToken cancellationToken)
    {
        var signedIn = VehicleSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        if (query.To < query.From)
        {
            return Result.Ok<IReadOnlyList<VehicleLeaveDto>>([]);
        }

        var last = query.From.DayNumber + VehicleSupport.LeaveQueryMaxDays - 1 < query.To.DayNumber
            ? query.From.AddDays(VehicleSupport.LeaveQueryMaxDays - 1)
            : query.To;

        var found = await leaves.ListInRangeAsync(query.From, last, cancellationToken);

        IReadOnlyList<VehicleLeaveDto> result = found
            .InDisplayOrder()
            .Select(leave => leave.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}
