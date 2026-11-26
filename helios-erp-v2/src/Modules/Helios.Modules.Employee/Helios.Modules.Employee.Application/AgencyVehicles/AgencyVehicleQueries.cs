using FluentResults;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.AgencyVehicles;

/// <summary>
/// Die Agenturfahrzeuge des Mandanten, auch die nicht aktiven, sortiert nach Name
/// (Altsystem: <c>usp_EMPL_InitTempResource</c> mit <c>@intResourceType = 2</c>).
/// </summary>
/// <param name="DepartmentId">
/// Nur Fahrzeuge dieses Bereichs. Das Altsystem zeigte immer nur die des Bereichs des Benutzers;
/// ohne Angabe kommen hier die Fahrzeuge aller Bereiche, auch solche ohne Bereich.
/// </param>
public sealed record ListAgencyVehicles(Guid? DepartmentId = null) : IQuery<IReadOnlyList<AgencyVehicleDto>>;

public sealed class ListAgencyVehiclesHandler(
    IAgencyVehicleRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyVehicles, IReadOnlyList<AgencyVehicleDto>>
{
    public async Task<Result<IReadOnlyList<AgencyVehicleDto>>> Handle(ListAgencyVehicles query, CancellationToken cancellationToken)
    {
        var permission = AgencyVehicleSupport.EnsurePermission(currentUser, AgencyVehiclePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicles = await repository.ListAsync(cancellationToken);

        IReadOnlyList<AgencyVehicleDto> result = vehicles
            .Where(vehicle => query.DepartmentId is null || vehicle.DepartmentId == query.DepartmentId)
            .InDisplayOrder()
            .Select(vehicle => vehicle.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Agenturfahrzeug.</summary>
public sealed record GetAgencyVehicle(Guid Id) : IQuery<AgencyVehicleDto>;

public sealed class GetAgencyVehicleHandler(
    IAgencyVehicleRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetAgencyVehicle, AgencyVehicleDto>
{
    public async Task<Result<AgencyVehicleDto>> Handle(GetAgencyVehicle query, CancellationToken cancellationToken)
    {
        var permission = AgencyVehicleSupport.EnsurePermission(currentUser, AgencyVehiclePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicle = await repository.GetByIdAsync(AgencyVehicleId.From(query.Id), cancellationToken);
        return vehicle is null
            ? Result.Fail<AgencyVehicleDto>(AgencyVehicleSupport.VehicleNotFound(query.Id))
            : Result.Ok(vehicle.ToDto());
    }
}

/// <summary>Die Zeiträume eines Agenturfahrzeugs, der jüngste Beginn zuerst (Altsystem: <c>usp_EMPL_GetTempResourceDetail</c>).</summary>
public sealed record ListAgencyVehiclePeriods(Guid AgencyVehicleId) : IQuery<IReadOnlyList<AgencyVehiclePeriodDto>>;

public sealed class ListAgencyVehiclePeriodsHandler(
    IAgencyVehicleRepository vehicles,
    IAgencyVehiclePeriodRepository periods,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyVehiclePeriods, IReadOnlyList<AgencyVehiclePeriodDto>>
{
    public async Task<Result<IReadOnlyList<AgencyVehiclePeriodDto>>> Handle(ListAgencyVehiclePeriods query, CancellationToken cancellationToken)
    {
        var permission = AgencyVehicleSupport.EnsurePermission(currentUser, AgencyVehiclePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicleId = AgencyVehicleId.From(query.AgencyVehicleId);
        if (!await vehicles.ExistsAsync(vehicleId, cancellationToken))
        {
            return Result.Fail<IReadOnlyList<AgencyVehiclePeriodDto>>(AgencyVehicleSupport.VehicleNotFound(query.AgencyVehicleId));
        }

        var found = await periods.ListForVehicleAsync(vehicleId, cancellationToken);

        IReadOnlyList<AgencyVehiclePeriodDto> result = found
            .InDisplayOrder()
            .Select(period => period.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

// Lesezugriff für andere Masken (Einsatzplanung, Auftrag, Agentur Bestellung):
//
//   // Alle aktiven Agenturfahrzeuge eines Bereichs (Ressourcenliste):
//   var all = await sender.Send(new ListAgencyVehicleOptions(DepartmentId: departmentId), cancellationToken);
//
//   // Die an einem Tag verfügbaren (aktiv und mit einem Zeitraum, der den Tag deckt), wie
//   // usp_ORDE_Scheduling sie anbietet:
//   var available = await sender.Send(
//       new ListAgencyVehicleOptions(DepartmentId: departmentId, AvailableOn: day), cancellationToken);
//
//   // Die Fahrzeuge einer Agentur, auch nicht aktive (Agentur Bestellung beschriftet damit Einsätze):
//   var ofAgency = await sender.Send(
//       new ListAgencyVehicleOptions(AgencyId: agencyId, IncludeInactive: true), cancellationToken);
//
//   // Zeiträume aller Agenturfahrzeuge in einer Woche (Planungsübersicht):
//   var periods = await sender.Send(new ListAgencyVehiclePeriodsInRange(monday, sunday), cancellationToken);
//
// Im Altsystem liest die Einsatzplanung tblTempResource ohne eigenes Recht auf die Maske
// «Agenturfahrzeug». Die Abfragen hier verlangen deshalb nur eine Anmeldung.

/// <summary>Auswahlliste der Agenturfahrzeuge für andere Masken, sortiert nach Name.</summary>
/// <param name="DepartmentId">Nur Fahrzeuge dieses Bereichs. Ohne Angabe die aller Bereiche.</param>
/// <param name="AgencyId">Nur Fahrzeuge dieser Agentur.</param>
/// <param name="FunctionId">Nur Fahrzeuge dieses Fahrzeugtyps.</param>
/// <param name="IncludeInactive">
/// Auch nicht aktive Fahrzeuge liefern, um einen bestehenden Einsatz zu beschriften. Für neue
/// Einsätze werden nur aktive angeboten.
/// </param>
/// <param name="AvailableOn">Nur Fahrzeuge, für die ein Zeitraum diesen Tag deckt.</param>
public sealed record ListAgencyVehicleOptions(
    Guid? DepartmentId = null,
    Guid? AgencyId = null,
    Guid? FunctionId = null,
    bool IncludeInactive = false,
    DateOnly? AvailableOn = null)
    : IQuery<IReadOnlyList<AgencyVehicleOptionDto>>;

public sealed class ListAgencyVehicleOptionsHandler(
    IAgencyVehicleRepository repository,
    IAgencyVehiclePeriodRepository periods,
    IAgencyRepository agencies,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyVehicleOptions, IReadOnlyList<AgencyVehicleOptionDto>>
{
    public async Task<Result<IReadOnlyList<AgencyVehicleOptionDto>>> Handle(ListAgencyVehicleOptions query, CancellationToken cancellationToken)
    {
        var signedIn = AgencyVehicleSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var vehicles = await repository.ListAsync(cancellationToken);

        HashSet<AgencyVehicleId>? available = null;
        if (query.AvailableOn is { } day)
        {
            available = (await periods.ListOverlappingAsync(day, day, cancellationToken))
                .Select(period => period.AgencyVehicleId)
                .ToHashSet();
        }

        var agencyNames = (await agencies.ListAsync(cancellationToken))
            .ToDictionary(agency => agency.Id, agency => agency.Name);

        IReadOnlyList<AgencyVehicleOptionDto> result = vehicles
            .Where(vehicle => query.IncludeInactive || vehicle.IsActive)
            .Where(vehicle => query.DepartmentId is null || vehicle.DepartmentId == query.DepartmentId)
            .Where(vehicle => query.AgencyId is null || vehicle.AgencyId?.Value == query.AgencyId)
            .Where(vehicle => query.FunctionId is null || vehicle.FunctionId?.Value == query.FunctionId)
            .Where(vehicle => available is null || available.Contains(vehicle.Id))
            .InDisplayOrder()
            .Select(vehicle => vehicle.ToOption(agencyNames))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Zeiträume aller Agenturfahrzeuge, die mindestens einen Tag mit dem angegebenen Zeitraum
/// gemeinsam haben (beide Tage eingeschlossen), für die Einsatzplanung. Verlangt nur eine
/// Anmeldung. Der Zeitraum umfasst höchstens 400 Tage; ein längerer wird am Ende gekürzt.
/// Zeiträume gelöschter Fahrzeuge kommen nicht.
/// </summary>
public sealed record ListAgencyVehiclePeriodsInRange(DateOnly From, DateOnly To) : IQuery<IReadOnlyList<AgencyVehiclePeriodDto>>;

public sealed class ListAgencyVehiclePeriodsInRangeHandler(
    IAgencyVehicleRepository vehicles,
    IAgencyVehiclePeriodRepository periods,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyVehiclePeriodsInRange, IReadOnlyList<AgencyVehiclePeriodDto>>
{
    public async Task<Result<IReadOnlyList<AgencyVehiclePeriodDto>>> Handle(ListAgencyVehiclePeriodsInRange query, CancellationToken cancellationToken)
    {
        var signedIn = AgencyVehicleSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Ein Zeitraum, der vor seinem Beginn endet, enthält keinen Tag.
        if (query.To < query.From)
        {
            return Result.Ok<IReadOnlyList<AgencyVehiclePeriodDto>>([]);
        }

        var last = query.From.DayNumber + AgencyVehicleSupport.PeriodQueryMaxDays - 1 < query.To.DayNumber
            ? query.From.AddDays(AgencyVehicleSupport.PeriodQueryMaxDays - 1)
            : query.To;

        var found = await periods.ListOverlappingAsync(query.From, last, cancellationToken);
        var existing = (await vehicles.ListAsync(cancellationToken)).Select(vehicle => vehicle.Id).ToHashSet();

        IReadOnlyList<AgencyVehiclePeriodDto> result = found
            .Where(period => existing.Contains(period.AgencyVehicleId))
            .OrderBy(period => period.DateFrom)
            .ThenBy(period => period.DateTo)
            .ThenBy(period => period.Id.Value)
            .Select(period => period.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}
