using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Employee.Application.Agencies;
using Helios.Modules.Employee.Application.AgencyEmployees;
using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Modules.Employee.Application.Board;
using Helios.Modules.Employee.Application.Functions;
using Helios.Modules.Employee.Application.Vehicles;
using MediatR;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IDispositionResourceDirectory"/> (Disposition → Mitarbeiter; Entwurf
/// Disposition 8.2, Geschäftskern-Vertrag M-4): liest Mitarbeiter, Fahrzeuge, Agentur-Ressourcen,
/// Ausfälle, Funktionen und Agenturen über MediatR und übersetzt sie Feld für Feld. Eine Fachregel
/// enthält er nicht: Auswahl, Gruppierung und Reihenfolge bestimmt die Disposition.
/// </summary>
/// <remarks>
/// Der Port hat keinen Fehlerkanal. Scheitert eine Abfrage (z. B. ohne Anmeldung), bleibt die Liste
/// leer bzw. der Wert <c>null</c>, und der Adapter protokolliert eine Warnung.
/// </remarks>
internal sealed class DispositionResourceDirectoryAdapter(ISender sender, ILogger<DispositionResourceDirectoryAdapter> logger)
    : IDispositionResourceDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoStaff>> ListStaffAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);

        var staff = await ReadAsync(new ListBoardStaff(departmentIds.Distinct().ToList()), cancellationToken);
        return staff
            .Select(member => new DispoStaff(
                member.Id,
                member.DisplayName,
                member.PersonnelNumber,
                member.DepartmentId,
                member.EmployeeType,
                member.MainFunctionId,
                member.MainFunctionPoints,
                member.PointsTotal,
                member.Mobile,
                member.IsActive))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoVehicle>> ListVehiclesAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);

        // Ein Aufruf für alle Bereiche; die Auswahlliste filtert nur nach einem Bereich.
        var wanted = departmentIds.ToHashSet();
        var vehicles = await ReadAsync(new ListVehicleOptions(IncludeInactive: true), cancellationToken);
        return vehicles
            .Where(vehicle => wanted.Count == 0 || (vehicle.DepartmentId is { } department && wanted.Contains(department)))
            .Select(vehicle => new DispoVehicle(
                vehicle.Id,
                vehicle.VehicleNumber,
                vehicle.DisplayName,
                vehicle.DepartmentId,
                vehicle.FunctionId,
                vehicle.DriverEmployeeId,
                vehicle.IsActive))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoAgencyResource>> ListAgencyResourcesAsync(Guid departmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var employees = await ReadAsync(new ListAgencyEmployeeOptions(DepartmentId: departmentId, IncludeInactive: true), cancellationToken);
        var vehicles = await ReadAsync(new ListAgencyVehicleOptions(DepartmentId: departmentId, IncludeInactive: true), cancellationToken);

        var employeePeriods = employees.Count == 0
            ? []
            : await ReadAsync(new ListAgencyEmployeePeriodsInRange(from, to), cancellationToken);
        var vehiclePeriods = vehicles.Count == 0
            ? []
            : await ReadAsync(new ListAgencyVehiclePeriodsInRange(from, to), cancellationToken);

        var periodsByEmployee = employeePeriods.ToLookup(period => period.AgencyEmployeeId, period => new DispoPeriod(period.DateFrom, period.DateTo));
        var periodsByVehicle = vehiclePeriods.ToLookup(period => period.AgencyVehicleId, period => new DispoPeriod(period.DateFrom, period.DateTo));

        var resources = new List<DispoAgencyResource>(employees.Count + vehicles.Count);
        resources.AddRange(employees.Select(employee => new DispoAgencyResource(
            DispoResourceKinds.AgencyEmployee,
            employee.Id,
            employee.EmployeeNumber,
            employee.Name,
            employee.AgencyId,
            employee.AgencyName,
            employee.FunctionId,
            employee.IsInternal,
            employee.IsActive,
            employee.DepartmentId,
            Ordered(periodsByEmployee[employee.Id]))));
        resources.AddRange(vehicles.Select(vehicle => new DispoAgencyResource(
            DispoResourceKinds.AgencyVehicle,
            vehicle.Id,
            vehicle.Number,
            vehicle.DisplayName,
            vehicle.AgencyId,
            vehicle.AgencyName,
            vehicle.FunctionId,
            vehicle.IsInternal,
            vehicle.IsActive,
            vehicle.DepartmentId,
            Ordered(periodsByVehicle[vehicle.Id]))));
        return resources;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoAbsence>> ListAbsencesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        // Die Art der Absenz liefert das Modul Mitarbeiter nur, wem die Tafel offen steht (C-053).
        var staff = await ReadAsync(new ListBoardStaffLeaves(from, to, []), cancellationToken);
        var vehicles = await ReadAsync(new ListBoardVehicleLeaves(from, to, []), cancellationToken);

        var absences = new List<DispoAbsence>(staff.Count + vehicles.Count);
        absences.AddRange(staff.Select(leave => new DispoAbsence(
            DispoResourceKinds.Employee, leave.StaffMemberId, leave.Date, leave.TimeFrom, leave.TimeTo, leave.LeaveReason)));
        absences.AddRange(vehicles.Select(leave => new DispoAbsence(
            DispoResourceKinds.Vehicle, leave.VehicleId, leave.Date, leave.TimeFrom, leave.TimeTo, leave.LeaveType)));
        return absences;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoFunction>> ListFunctionsAsync(CancellationToken cancellationToken)
    {
        var functions = await ReadAsync(new ListResourceFunctionOptions(IncludeInactive: true), cancellationToken);
        return functions
            .Select(function => new DispoFunction(
                function.Id,
                function.Name,
                function.Kind,
                function.Specification,
                function.SortOrder,
                function.IsForVehicles,
                function.IsActive))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoAgency>> ListAgenciesAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        var agencies = await ReadAsync(new ListAgencyOptions(departmentId, IncludeInactive: true), cancellationToken);
        return agencies
            .Select(agency => new DispoAgency(
                agency.Id,
                agency.Name,
                agency.DepartmentId,
                agency.IsActive,
                agency.SendTime,
                agency.CanReceiveOrders))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<DispoAgencyContact?> GetAgencyContactAsync(Guid agencyId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetAgencyContact(agencyId), cancellationToken);
        if (result.IsFailed)
        {
            Warn(nameof(GetAgencyContact), result.Errors);
            return null;
        }

        var contact = result.Value;
        return new DispoAgencyContact(
            contact.Id,
            contact.Name,
            contact.ContactName,
            contact.AddressLines,
            contact.CountryId,
            contact.Phone,
            contact.Fax,
            contact.Recipients,
            contact.MailText,
            contact.SendTime,
            contact.IsActive,
            contact.DepartmentId);
    }

    private static IReadOnlyList<DispoPeriod> Ordered(IEnumerable<DispoPeriod> periods) =>
        periods.OrderBy(period => period.DateFrom).ThenBy(period => period.DateTo).ToList();

    // Der Port kennt keinen Fehler: Eine gescheiterte Abfrage ergibt eine leere Liste und eine Warnung.
    private async Task<IReadOnlyList<T>> ReadAsync<T>(IRequest<Result<IReadOnlyList<T>>> request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(request, cancellationToken);
        if (result.IsFailed)
        {
            Warn(request.GetType().Name, result.Errors);
            return [];
        }

        return result.Value;
    }

    private void Warn(string request, IReadOnlyList<IError> errors) =>
        logger.LogWarning(
            "Disposition: Die Abfrage {Request} des Moduls Mitarbeiter ist gescheitert: {Errors}",
            request,
            string.Join("; ", errors.Select(error => error.Message)));
}
