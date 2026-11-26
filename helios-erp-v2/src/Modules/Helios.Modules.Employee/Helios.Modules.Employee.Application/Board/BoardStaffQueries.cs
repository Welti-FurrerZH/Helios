using FluentResults;
using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.Board;

// Zulieferungen des Moduls Mitarbeiter an die Tafel der Disposition (Entwurf Disposition 6.3, 8.2).
// Ohne Route, nur über ISender (Adapter der Disposition):
//
//   var staff  = await sender.Send(new ListBoardStaff(departmentIds), cancellationToken);
//   var leaves = await sender.Send(new ListBoardStaffLeaves(from, to, departmentIds), cancellationToken);
//   var down   = await sender.Send(new ListBoardVehicleLeaves(from, to, departmentIds), cancellationToken);
//
// Sie verlangen nur eine Anmeldung. Was heikel ist, hängt am Recht der Tafel: Die Art einer Absenz
// und die Mobilnummer erhält, wer «disposition.board.view» hat, und jeder Administrator
// (Entscheid des Auftraggebers zu C-053 vom 26.11.2026: Disponenten sehen die Art der Absenz wie im
// Original). Die Abfragen der Maske «Mitarbeiter» (ListStaffLeavesInRange) bleiben, wie sie sind.

/// <summary>Was die Tafel der Disposition vom Modul Mitarbeiter sehen darf.</summary>
public static class BoardAccess
{
    /// <summary>
    /// Leserecht der Maske «Disposition». Das Modul verweist nicht auf die Disposition; die
    /// Berechtigung ist dort als <c>DispositionPermissions.BoardView</c> mit demselben Text definiert.
    /// </summary>
    public const string BoardViewPermission = "disposition.board.view";

    /// <summary>Grösster Zeitraum einer Abfrage der Ausfälle in Tagen; ein längerer wird am Ende gekürzt.</summary>
    public const int LeaveQueryMaxDays = 400;

    /// <summary>
    /// Der Benutzer sieht die Art einer Absenz und die Mobilnummer: mit dem Leserecht der Tafel oder
    /// als Administrator.
    /// </summary>
    public static bool SeesBoardDetails(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.IsAuthenticated
            && (currentUser.HasPermission(BoardViewPermission) || currentUser.HasPermission(StaffMemberPermissions.Administrator));
    }

    /// <summary>Letzter Tag der Abfrage: höchstens <see cref="LeaveQueryMaxDays"/> Tage ab dem ersten.</summary>
    public static DateOnly LastDay(DateOnly from, DateOnly to) =>
        from.DayNumber + LeaveQueryMaxDays - 1 < to.DayNumber ? from.AddDays(LeaveQueryMaxDays - 1) : to;
}

/// <summary>Mitarbeiter in der Sicht der Tafel.</summary>
/// <param name="Id">Der Mitarbeiter.</param>
/// <param name="DisplayName">Name und Vorname.</param>
/// <param name="PersonnelNumber">Personalnummer; 0 ohne.</param>
/// <param name="DepartmentId">Bereich des Mitarbeiters; <c>null</c> ohne.</param>
/// <param name="EmployeeType">Art (Nummer des Typs 1012: 1 fix, 2 tmp, 3 Partner); <c>null</c> ohne.</param>
/// <param name="MainFunctionId">
/// Hauptfunktion: die Funktion der Art 1 mit der höchsten Punktzahl (Altsystem
/// <c>usp_ORDE_Scheduling</c>); bei gleichen Punkten die frühere in der Reihenfolge der Maske
/// «Funktion». <c>null</c>, wenn der Mitarbeiter keine Funktion der Art 1 hat.
/// </param>
/// <param name="MainFunctionPoints">Punkte der Hauptfunktion; 0 ohne.</param>
/// <param name="PointsTotal">Summe der Punkte aller Funktionen, Fähigkeiten und Beurteilungen.</param>
/// <param name="Mobile">Mobilnummer; leer ohne und für alle, die die Tafel nicht sehen dürfen.</param>
/// <param name="IsActive">Nicht aktive kommen mit, um bestehende Zuteilungen zu beschriften.</param>
public sealed record BoardStaffDto(
    Guid Id,
    string DisplayName,
    int PersonnelNumber,
    Guid? DepartmentId,
    int? EmployeeType,
    Guid? MainFunctionId,
    int MainFunctionPoints,
    int PointsTotal,
    string Mobile,
    bool IsActive);

/// <summary>
/// Mitarbeiter der genannten Bereiche für die Tafel, auch die nicht aktiven, nach Name. Ohne Bereich
/// die Mitarbeiter aller Bereiche.
/// </summary>
/// <param name="DepartmentIds">Die Bereiche (der gewählte und seine Partnerbereiche); leer = alle.</param>
public sealed record ListBoardStaff(IReadOnlyList<Guid> DepartmentIds) : IQuery<IReadOnlyList<BoardStaffDto>>;

public sealed class ListBoardStaffHandler(
    IStaffMemberRepository members,
    IResourceFunctionRepository functions,
    ICurrentUser currentUser)
    : IQueryHandler<ListBoardStaff, IReadOnlyList<BoardStaffDto>>
{
    public async Task<Result<IReadOnlyList<BoardStaffDto>>> Handle(ListBoardStaff query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<BoardStaffDto>>(new UnauthorizedError());
        }

        var departments = (query.DepartmentIds ?? []).ToHashSet();
        var includeMobile = BoardAccess.SeesBoardDetails(currentUser);

        // Nur Funktionen der Art 1 kommen als Hauptfunktion in Frage.
        var mainCandidates = (await functions.ListAsync(cancellationToken))
            .Where(function => function.Kind == ResourceFunctionKinds.Function)
            .ToDictionary(function => function.Id);

        IReadOnlyList<BoardStaffDto> result = (await members.ListAsync(cancellationToken))
            .Where(member => departments.Count == 0 || (member.DepartmentId is { } department && departments.Contains(department)))
            .InDisplayOrder()
            .Select(member => ToDto(member, mainCandidates, includeMobile))
            .ToList();

        return Result.Ok(result);
    }

    private static BoardStaffDto ToDto(
        StaffMember member,
        Dictionary<ResourceFunctionId, ResourceFunction> mainCandidates,
        bool includeMobile)
    {
        var main = member.Qualifications
            .Where(qualification => mainCandidates.ContainsKey(qualification.FunctionId))
            .OrderByDescending(qualification => qualification.Points)
            .ThenBy(qualification => mainCandidates[qualification.FunctionId].SortOrder)
            .ThenBy(qualification => mainCandidates[qualification.FunctionId].Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(qualification => qualification.FunctionId.Value)
            .FirstOrDefault();

        return new BoardStaffDto(
            member.Id.Value,
            member.DisplayName,
            member.PersonnelNumber,
            member.DepartmentId,
            member.EmployeeType,
            main?.FunctionId.Value,
            main?.Points ?? 0,
            member.Qualifications.Sum(qualification => qualification.Points),
            includeMobile ? member.Mobile : string.Empty,
            member.IsActive);
    }
}

/// <summary>Absenz eines Mitarbeiters an einem Tag, wie die Tafel sie zeigt.</summary>
/// <param name="StaffMemberId">Der Mitarbeiter.</param>
/// <param name="Date">Der Tag.</param>
/// <param name="TimeFrom">Beginn; <c>null</c>, wenn die Absenz den ganzen Tag gilt.</param>
/// <param name="TimeTo">Ende; <c>null</c>, wenn die Absenz den ganzen Tag gilt.</param>
/// <param name="LeaveReason">
/// Art der Absenz (Nummer des Typs 1024; Kürzel und Bezeichnung führt die Typenverwaltung). Gefüllt
/// für Benutzer mit <c>disposition.board.view</c> und für Administratoren; für alle anderen und ohne
/// Art <c>null</c>.
/// </param>
public sealed record BoardStaffLeaveDto(Guid StaffMemberId, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo, int? LeaveReason);

/// <summary>
/// Absenzen der Mitarbeiter der genannten Bereiche im Zeitraum (beide Tage eingeschlossen, höchstens
/// 400 Tage), nach Tag und Beginn. Die Art der Absenz erhält, wer die Tafel sehen darf (C-053).
/// </summary>
/// <param name="From">Erster Tag.</param>
/// <param name="To">Letzter Tag.</param>
/// <param name="DepartmentIds">Nur Mitarbeiter dieser Bereiche; leer = alle.</param>
public sealed record ListBoardStaffLeaves(DateOnly From, DateOnly To, IReadOnlyList<Guid> DepartmentIds) : IQuery<IReadOnlyList<BoardStaffLeaveDto>>;

public sealed class ListBoardStaffLeavesHandler(
    IStaffMemberRepository members,
    IStaffLeaveRepository leaves,
    ICurrentUser currentUser)
    : IQueryHandler<ListBoardStaffLeaves, IReadOnlyList<BoardStaffLeaveDto>>
{
    public async Task<Result<IReadOnlyList<BoardStaffLeaveDto>>> Handle(ListBoardStaffLeaves query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<BoardStaffLeaveDto>>(new UnauthorizedError());
        }

        // Ein Zeitraum, der vor seinem Beginn endet, enthält keinen Tag.
        if (query.To < query.From)
        {
            return Result.Ok<IReadOnlyList<BoardStaffLeaveDto>>([]);
        }

        var found = await leaves.ListInRangeAsync(query.From, BoardAccess.LastDay(query.From, query.To), cancellationToken);

        var departments = (query.DepartmentIds ?? []).ToHashSet();
        if (departments.Count > 0)
        {
            var wanted = (await members.ListAsync(cancellationToken))
                .Where(member => member.DepartmentId is { } department && departments.Contains(department))
                .Select(member => member.Id)
                .ToHashSet();
            found = found.Where(leave => wanted.Contains(leave.StaffMemberId)).ToList();
        }

        var includeReason = BoardAccess.SeesBoardDetails(currentUser);

        IReadOnlyList<BoardStaffLeaveDto> result = found
            .InDisplayOrder()
            .Select(leave => new BoardStaffLeaveDto(
                leave.StaffMemberId.Value,
                leave.Date,
                leave.TimeFrom,
                leave.TimeTo,
                includeReason ? leave.LeaveReason : null))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ausfall eines Fahrzeugs an einem Tag, wie die Tafel ihn zeigt.</summary>
/// <param name="VehicleId">Das Fahrzeug.</param>
/// <param name="Date">Der Tag.</param>
/// <param name="TimeFrom">Beginn; <c>null</c>, wenn der Ausfall den ganzen Tag gilt.</param>
/// <param name="TimeTo">Ende; <c>null</c>, wenn der Ausfall den ganzen Tag gilt.</param>
/// <param name="LeaveType">Grund (Nummer des Typs 1155: Service, Unfall, Garage, Fahrzeugprüfung); nicht heikel, für alle gefüllt.</param>
public sealed record BoardVehicleLeaveDto(Guid VehicleId, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo, int LeaveType);

/// <summary>
/// Ausfälle der Fahrzeuge der genannten Bereiche im Zeitraum (beide Tage eingeschlossen, höchstens
/// 400 Tage), nach Tag und Beginn.
/// </summary>
/// <param name="From">Erster Tag.</param>
/// <param name="To">Letzter Tag.</param>
/// <param name="DepartmentIds">Nur Fahrzeuge dieser Bereiche; leer = alle.</param>
public sealed record ListBoardVehicleLeaves(DateOnly From, DateOnly To, IReadOnlyList<Guid> DepartmentIds) : IQuery<IReadOnlyList<BoardVehicleLeaveDto>>;

public sealed class ListBoardVehicleLeavesHandler(
    IVehicleRepository vehicles,
    IVehicleLeaveRepository leaves,
    ICurrentUser currentUser)
    : IQueryHandler<ListBoardVehicleLeaves, IReadOnlyList<BoardVehicleLeaveDto>>
{
    public async Task<Result<IReadOnlyList<BoardVehicleLeaveDto>>> Handle(ListBoardVehicleLeaves query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<BoardVehicleLeaveDto>>(new UnauthorizedError());
        }

        if (query.To < query.From)
        {
            return Result.Ok<IReadOnlyList<BoardVehicleLeaveDto>>([]);
        }

        var found = await leaves.ListInRangeAsync(query.From, BoardAccess.LastDay(query.From, query.To), cancellationToken);

        var departments = (query.DepartmentIds ?? []).ToHashSet();
        if (departments.Count > 0)
        {
            var wanted = (await vehicles.ListAsync(cancellationToken))
                .Where(vehicle => vehicle.DepartmentId is { } department && departments.Contains(department))
                .Select(vehicle => vehicle.Id)
                .ToHashSet();
            found = found.Where(leave => wanted.Contains(leave.VehicleId)).ToList();
        }

        IReadOnlyList<BoardVehicleLeaveDto> result = found
            .OrderBy(leave => leave.Date)
            .ThenBy(leave => leave.TimeFrom ?? TimeOnly.MinValue)
            .ThenBy(leave => leave.Id.Value)
            .Select(leave => new BoardVehicleLeaveDto(leave.VehicleId.Value, leave.Date, leave.TimeFrom, leave.TimeTo, leave.LeaveType))
            .ToList();

        return Result.Ok(result);
    }
}
