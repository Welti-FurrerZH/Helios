using FluentResults;
using Helios.Modules.Employee.Application.Integration.Tablet;
using Helios.Modules.Tablet.Application.Common.Ports;
using MediatR;
using PortLookup = Helios.Modules.Tablet.Application.Common.Ports.TabletResourceLookup;
using QueryLookup = Helios.Modules.Employee.Application.Integration.Tablet.TabletResourceLookup;

namespace Helios.Api.Integration.Tablet.Resources;

/// <summary>
/// Adapter des Ports <see cref="ITabletResourceSource"/> (Tablet → Mitarbeiter; Entwurf XOR 6.1): Listen
/// über <see cref="ListTabletEmployees"/> und <see cref="ListTabletVehicles"/>, Suche über
/// <see cref="FindTabletResources"/> (je Liste höchstens 200 Schlüssel je Aufruf); Nummer des Bereichs
/// und Text der Art des Mitarbeiters (Typ 1012) über die Systemverwaltung. Keine Fachregel.
/// Personalnummern und Namen werden nie protokolliert.
/// </summary>
internal sealed class TabletResourceSourceAdapter(ISender sender) : ITabletResourceSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TabletEmployeeSource>>> ListEmployeesAsync(CancellationToken cancellationToken)
    {
        var employees = await sender.Send(new ListTabletEmployees(), cancellationToken);
        if (employees.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TabletEmployeeSource>>(employees.Errors);
        }

        var departments = await TabletIntegrationSupport.DepartmentNumbersAsync(sender, cancellationToken);
        if (departments.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TabletEmployeeSource>>(departments.Errors);
        }

        var types = await TabletIntegrationSupport.TypeTextsAsync(sender, TabletIntegrationSupport.EmployeeTypeGroup, cancellationToken);
        if (types.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TabletEmployeeSource>>(types.Errors);
        }

        IReadOnlyList<TabletEmployeeSource> result = employees.Value
            .Select(employee => new TabletEmployeeSource(
                employee.Id,
                employee.Kind,
                employee.Number,
                employee.FirstName,
                employee.LastName,
                TabletIntegrationSupport.NumberOf(departments.Value, employee.DepartmentId),
                employee.Kind == TabletResourceAccess.Employee ? TabletIntegrationSupport.TextOf(types.Value, employee.EmployeeType) : string.Empty,
                employee.Contract == TabletResourceAccess.ContractAgencyInternal,
                employee.IsActive))
            .ToList();
        return Result.Ok(result);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TabletVehicleSource>>> ListVehiclesAsync(CancellationToken cancellationToken)
    {
        var vehicles = await sender.Send(new ListTabletVehicles(), cancellationToken);
        if (vehicles.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TabletVehicleSource>>(vehicles.Errors);
        }

        var departments = await TabletIntegrationSupport.DepartmentNumbersAsync(sender, cancellationToken);
        if (departments.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TabletVehicleSource>>(departments.Errors);
        }

        IReadOnlyList<TabletVehicleSource> result = vehicles.Value
            .Select(vehicle => new TabletVehicleSource(
                vehicle.Id,
                vehicle.Kind,
                vehicle.LegacyId,
                vehicle.Number,
                vehicle.Description,
                vehicle.LicensePlate,
                TabletIntegrationSupport.NumberOf(departments.Value, vehicle.DepartmentId),
                vehicle.FunctionName,
                vehicle.Contract == TabletResourceAccess.ContractAgencyInternal,
                vehicle.IsActive))
            .ToList();
        return Result.Ok(result);
    }

    /// <inheritdoc />
    public async Task<Result<TabletResourceMatches>> FindAsync(PortLookup lookup, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        var personnel = TabletIntegrationSupport.Chunks(lookup.PersonnelNumbers);
        var agencyNumbers = TabletIntegrationSupport.Chunks(lookup.AgencyEmployeeNumbers);
        var vehicles = TabletIntegrationSupport.Chunks(lookup.VehicleLegacyIds);
        var agencyVehicles = TabletIntegrationSupport.Chunks(lookup.AgencyVehicleLegacyIds);
        var rounds = new[] { personnel.Count, agencyNumbers.Count, vehicles.Count, agencyVehicles.Count }.Max();

        var matches = new List<TabletResourceMatch>();
        for (var round = 0; round < rounds; round++)
        {
            var found = await sender.Send(
                new FindTabletResources(new QueryLookup(
                    ChunkAt(personnel, round),
                    ChunkAt(agencyNumbers, round),
                    ChunkAt(vehicles, round),
                    ChunkAt(agencyVehicles, round))),
                cancellationToken);
            if (found.IsFailed)
            {
                return Result.Fail<TabletResourceMatches>(found.Errors);
            }

            matches.AddRange(found.Value.Select(match => new TabletResourceMatch(match.Kind, match.Key, match.Id)));
        }

        return Result.Ok(matches.Count == 0 ? TabletResourceMatches.None : new TabletResourceMatches(matches));
    }

    private static IReadOnlyList<int> ChunkAt(List<int[]> chunks, int index) => index < chunks.Count ? chunks[index] : [];
}
