using FluentResults;
using Helios.Modules.Employee.Application.AgencyEmployees;
using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Application.Vehicles;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Domain.Orders;
using MediatR;

namespace Helios.Api.Integration.Order.Assignments;

/// <summary>
/// Adapter des Ports <see cref="IOrderResourceDirectory"/> (Auftrag → Mitarbeiter; Geschäftskern-Vertrag
/// M-4): sucht die Ressource in der Auswahlliste ihrer Art, auch nicht aktive. Eine Fachregel enthält
/// er nicht; Fehler der Abfragen reicht er unverändert durch.
/// </summary>
/// <remarks>
/// Die Auswahllisten verlangen nur eine Anmeldung. Je Aufruf eine Abfrage; das Modul Mitarbeiter hat
/// keine Abfrage für eine einzelne Option.
/// </remarks>
internal sealed class OrderResourceDirectoryAdapter(ISender sender) : IOrderResourceDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<OrderResourceReference?>> FindAsync(int resourceKind, Guid resourceId, CancellationToken cancellationToken) =>
        resourceKind switch
        {
            OrderResourceKinds.Employee => Pick(
                await sender.Send(new ListStaffMemberOptions(IncludeInactive: true), cancellationToken),
                resourceId,
                option => option.Id,
                option => new OrderResourceReference(resourceKind, option.Id, option.IsActive, option.DepartmentId, null)),
            OrderResourceKinds.Vehicle => Pick(
                await sender.Send(new ListVehicleOptions(IncludeInactive: true), cancellationToken),
                resourceId,
                option => option.Id,
                option => new OrderResourceReference(resourceKind, option.Id, option.IsActive, option.DepartmentId, option.FunctionId)),
            OrderResourceKinds.AgencyEmployee => Pick(
                await sender.Send(new ListAgencyEmployeeOptions(IncludeInactive: true), cancellationToken),
                resourceId,
                option => option.Id,
                option => new OrderResourceReference(resourceKind, option.Id, option.IsActive, option.DepartmentId, option.FunctionId)),
            OrderResourceKinds.AgencyVehicle => Pick(
                await sender.Send(new ListAgencyVehicleOptions(IncludeInactive: true), cancellationToken),
                resourceId,
                option => option.Id,
                option => new OrderResourceReference(resourceKind, option.Id, option.IsActive, option.DepartmentId, option.FunctionId)),
            _ => Result.Ok<OrderResourceReference?>(null),
        };

    private static Result<OrderResourceReference?> Pick<TOption>(
        Result<IReadOnlyList<TOption>> options,
        Guid resourceId,
        Func<TOption, Guid> idOf,
        Func<TOption, OrderResourceReference> map)
    {
        if (options.IsFailed)
        {
            return Result.Fail<OrderResourceReference?>(options.Errors);
        }

        foreach (var option in options.Value)
        {
            if (idOf(option) == resourceId)
            {
                return Result.Ok<OrderResourceReference?>(map(option));
            }
        }

        return Result.Ok<OrderResourceReference?>(null);
    }
}
