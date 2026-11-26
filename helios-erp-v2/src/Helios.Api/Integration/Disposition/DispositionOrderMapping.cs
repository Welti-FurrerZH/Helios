using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Board;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Übersetzt die Datensätze des Auftrags in die der Disposition und zurück (Entwurf Disposition
/// 8.2): Feld für Feld, ohne Fachregel. Gemeinsam für <see cref="DispositionOrderGatewayAdapter"/>
/// und <see cref="DispositionAgencyAssignmentsAdapter"/>.
/// </summary>
internal static class DispositionOrderMapping
{
    /// <summary>Grösste Anzahl Ids je Aufruf eines Angebots des Auftrags (Vertrag K-6).</summary>
    public const int MaxIds = 200;

    public static DispoAssignment ToDispo(this OrderTaskAssignmentDto assignment) => new()
    {
        Id = assignment.Id,
        TaskId = assignment.TaskId,
        ResourceKind = assignment.ResourceKind,
        ResourceId = assignment.ResourceId,
        FunctionId = assignment.FunctionId,
        DateFrom = assignment.DateFrom,
        DateTo = assignment.DateTo,
        DepotTimeFrom = assignment.DepotTimeFrom,
        DepotTimeTo = assignment.DepotTimeTo,
        CustomerTimeFrom = assignment.CustomerTimeFrom,
        CustomerTimeTo = assignment.CustomerTimeTo,
        IsWish = assignment.IsWish,
        IsLeader = assignment.IsLeader,
        IsScheduled = assignment.IsScheduled,
        ScheduleState = assignment.ScheduleState,
        IsDeletable = assignment.IsDeletable,
        SmsStatus = assignment.SmsStatus,
        AgencyOrderId = assignment.AgencyOrderId,
        Version = assignment.Version,
        SmsRemarks = assignment.SmsRemarks ?? string.Empty,
        Mobile = assignment.Mobile ?? string.Empty,
        LocationId = assignment.LocationId,
        IsBroken = assignment.IsBroken,
    };

    public static DispoTask ToDispo(this SchedulableTaskDto task) => new()
    {
        TaskId = task.TaskId,
        OrderId = task.OrderId,
        OrderNumber = task.OrderNumber,
        OrderTitle = task.OrderTitle,
        OrderStatus = task.OrderStatus,
        CustomerId = task.CustomerId,
        DossierId = task.DossierId,
        DepartmentId = task.DepartmentId,
        BranchId = task.BranchId,
        TaskNumber = task.TaskNumber,
        Name = task.Name,
        Status = task.Status,
        IsLocked = task.IsLocked,
        IsTemporarilyScheduled = task.IsTemporarilyScheduled,
        IsOption = task.IsOption,
        DateFrom = task.DateFrom,
        DateTo = task.DateTo,
        DepotTimeFrom = task.DepotTimeFrom,
        DepotTimeTo = task.DepotTimeTo,
        CustomerTimeFrom = task.CustomerTimeFrom,
        CustomerTimeTo = task.CustomerTimeTo,
        SchedulingDepartmentId = task.SchedulingDepartmentId,
        LocationId = task.LocationId,
        DispoLocationId = task.DispoLocationId,
        TransferStatus = task.TransferStatus,
        IsOpportunitySlip = task.IsOpportunitySlip,
        DispoRemarks = task.DispoRemarks,
        Requirements = task.Requirements
            .Select(requirement => new DispoRequirement(requirement.FunctionId, requirement.LicenseTypeNumber, requirement.Quantity))
            .ToList(),
        Assignments = task.Assignments.Select(ToDispo).ToList(),
        Version = task.Version,
    };

    public static DispoTaskDetail ToDispo(this SchedulingTaskDetailDto detail) => new()
    {
        TaskId = detail.TaskId,
        OrderId = detail.OrderId,
        OrderNumber = detail.OrderNumber,
        TaskNumber = detail.TaskNumber,
        TaskName = detail.TaskName,
        OrderAddressId = detail.OrderAddressId,
        CustomerReference = detail.CustomerReference,
        SourceOrderId = detail.SourceOrderId,
        SourceOrderNumber = detail.SourceOrderNumber,
        SourceDossierId = detail.SourceDossierId,
        DateTimeText = detail.DateTimeText,
        Volume = detail.Volume,
        HeavyItems = detail.HeavyItems,
        AuxiliaryMaterial = detail.AuxiliaryMaterial,
        Assembly = detail.Assembly,
        Packing = detail.Packing,
        Instructions = detail.Instructions,
        Addresses = detail.Addresses
            .Select(address => new DispoTaskAddress(
                address.SortOrder,
                address.Kind,
                address.Company,
                address.Name,
                address.FirstName,
                address.Street,
                address.Zip,
                address.City,
                address.CountryId,
                address.Floor))
            .ToList(),
        ServicePositions = detail.ServicePositions
            .Select(position => new DispoServicePosition(position.ItemId, position.Quantity))
            .ToList(),
    };

    public static DispoBusy ToDispo(this BusyResourceDto busy) =>
        new(
            busy.AssignmentId,
            busy.OrderTaskId,
            busy.ResourceKind,
            busy.ResourceId,
            busy.DateFrom,
            busy.DateTo,
            busy.TimeFrom,
            busy.TimeTo,
            busy.IsWish,
            busy.IsScheduled);

    public static DispoAgencyAssignment ToDispo(this AgencyAssignmentDto assignment) => new()
    {
        Assignment = assignment.Assignment.ToDispo(),
        OrderId = assignment.OrderId,
        OrderNumber = assignment.OrderNumber,
        OrderTitle = assignment.OrderTitle,
        CustomerId = assignment.CustomerId,
        TaskId = assignment.TaskId,
        TaskNumber = assignment.TaskNumber,
        TaskName = assignment.TaskName,
        TaskDateFrom = assignment.TaskDateFrom,
        TaskDateTo = assignment.TaskDateTo,
        SchedulingDepartmentId = assignment.SchedulingDepartmentId,
        Addresses = assignment.Addresses
            .Select(address => new DispoTaskAddress(
                address.SortOrder,
                address.Kind,
                address.Company,
                address.Name,
                address.FirstName,
                address.Street,
                address.Zip,
                address.City,
                address.CountryId,
                address.Floor))
            .ToList(),
        TaskStatus = assignment.TaskStatus,
        DossierId = assignment.DossierId,
    };

    public static TaskScheduling ToOrder(this DispoScheduling scheduling) => new()
    {
        Mode = scheduling.Mode switch
        {
            DispoSchedulingMode.Reset => TaskSchedulingMode.Reset,
            DispoSchedulingMode.Temporary => TaskSchedulingMode.Temporary,
            DispoSchedulingMode.Locked => TaskSchedulingMode.Locked,
            _ => (TaskSchedulingMode)(int)scheduling.Mode,
        },
        DateFrom = scheduling.DateFrom,
        DateTo = scheduling.DateTo,
        DepotTimeFrom = scheduling.DepotTimeFrom,
        DepotTimeTo = scheduling.DepotTimeTo,
        CustomerTimeFrom = scheduling.CustomerTimeFrom,
        CustomerTimeTo = scheduling.CustomerTimeTo,
        DispoLocationId = scheduling.DispoLocationId,
        TransferStatus = scheduling.TransferStatus,
        IsOpportunitySlip = scheduling.IsOpportunitySlip,
        Resources = scheduling.Resources?
            .Select(resource => new ScheduledResource
            {
                ResourceKind = resource.ResourceKind,
                ResourceId = resource.ResourceId,
                FunctionId = resource.FunctionId,
                TimeFrom = resource.TimeFrom,
                TimeTo = resource.TimeTo,
                IsLeader = resource.IsLeader,
                IsBroken = resource.IsBroken,
                SmsStatus = resource.SmsStatus,
                SmsRemarks = resource.SmsRemarks,
                Mobile = resource.Mobile,
                LocationId = resource.LocationId,
                AgencyOrderId = resource.AgencyOrderId,
            })
            .ToList(),
    };

    /// <summary>Jede nicht leere Id einmal, in Paketen zu höchstens <see cref="MaxIds"/>.</summary>
    public static IEnumerable<Guid[]> InChunks(IEnumerable<Guid> ids) =>
        ids.Where(id => id != Guid.Empty).Distinct().Chunk(MaxIds);
}
