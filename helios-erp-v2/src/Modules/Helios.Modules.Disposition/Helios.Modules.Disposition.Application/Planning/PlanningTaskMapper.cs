using System.Globalization;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.Rules;

namespace Helios.Modules.Disposition.Application.Planning;

/// <summary>Namen fremder Module, je Antwort einmal gebündelt geholt (Vertrag K-2).</summary>
internal sealed class PlanningNames
{
    public Dictionary<Guid, DispoCustomer> Customers { get; } = [];

    public Dictionary<Guid, DispoAddress> Addresses { get; } = [];

    public Dictionary<Guid, DispoDossier> Dossiers { get; } = [];

    public Dictionary<Guid, DispoFunction> Functions { get; } = [];

    /// <summary>Namen der Ressourcen nach Art (Person oder Fahrzeug, eigene oder Agentur) und Id.</summary>
    public Dictionary<(int ResourceKind, Guid ResourceId), string> Resources { get; } = [];
}

/// <summary>
/// Bildet eine Etappe der Planung als <see cref="BoardTaskDto"/> (Entwurf 8.5: Die Planung liefert die
/// Etappen im Datensatz der Tafel). Zeilenkopf und Hinweis des Originals
/// (<c>usp_ORDE_Planning.sql:160-195</c>, <c>:801-903</c>) setzt die Oberfläche aus diesen Feldern zusammen.
/// </summary>
internal static class PlanningTaskMapper
{
    private const int OrderBlockSize = 100_000;

    public static BoardTaskDto ToBoardTask(PlanningTask item, PlanningNames names)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(names);

        var task = item.Task;
        var detail = item.Detail;
        var customer = task.CustomerId is { } customerId ? names.Customers.GetValueOrDefault(customerId) : null;
        var customerAddress = customer?.AddressId is { } customerAddressId ? names.Addresses.GetValueOrDefault(customerAddressId) : null;
        var recipient = detail?.OrderAddressId is { } orderAddressId ? names.Addresses.GetValueOrDefault(orderAddressId) : null;
        var dossier = task.DossierId is { } dossierId ? names.Dossiers.GetValueOrDefault(dossierId) : null;

        // Gedeckt ist der Bedarf durch Zuteilungen ohne Wunsch (R-07).
        var coverage = DemandCalculator.Coverage(
            item.Demand,
            task.Assignments.Where(assignment => !assignment.IsWish).Select(assignment => new DemandAssignment(assignment.ResourceKind, assignment.FunctionId)));
        var state = item.State;
        var completeness = DemandCalculator.Completeness(coverage, state);

        return new BoardTaskDto
        {
            TaskId = task.TaskId,
            Version = task.Version,
            OrderId = task.OrderId,
            OrderNumber = task.OrderNumber,
            TaskNumber = task.TaskNumber,
            Name = task.Name,
            OrderTitle = task.OrderTitle,
            CustomerId = task.CustomerId,
            CustomerName = customer?.Name ?? string.Empty,
            CustomerPriority = customer?.Priority ?? 0,
            CustomerCity = customerAddress?.City ?? string.Empty,
            RecipientName = recipient?.Name ?? string.Empty,
            DossierId = task.DossierId,
            DossierNumber = dossier?.Number,
            CustomerReference = detail?.CustomerReference ?? string.Empty,
            CopiedFromLabel = detail?.SourceOrderNumber is > 0 ? $"Kopie von {FormatOrderNumber(detail.SourceOrderNumber.Value)}" : string.Empty,
            DateFrom = task.DateFrom,
            DateTo = task.DateTo,
            DepotTimeFrom = task.DepotTimeFrom,
            DepotTimeTo = task.DepotTimeTo,
            CustomerTimeFrom = task.CustomerTimeFrom,
            CustomerTimeTo = task.CustomerTimeTo,
            Status = task.Status,
            OrderStatus = task.OrderStatus,
            State = state,
            IsLocked = task.IsLocked,
            IsTemporarilyScheduled = task.IsTemporarilyScheduled,
            IsOption = task.IsOption,
            IsOpportunitySlip = task.IsOpportunitySlip,
            TransferStatus = task.TransferStatus,
            DispoLocationId = task.DispoLocationId,
            Completeness = completeness,
            Color = BoardColors.ForTask(state, completeness),
            Demand = coverage
                .Select(line => new BoardDemandDto(
                    line.FunctionId,
                    line.FunctionId is { } functionId && names.Functions.TryGetValue(functionId, out var function) ? function.Name : string.Empty,
                    line.Kind,
                    line.LicenseTypeNumber,
                    line.Quantity,
                    line.Assigned,
                    line.Missing))
                .ToList(),
            Assignments = task.Assignments.Select(assignment => ToAssignment(assignment, names)).ToList(),
            Addresses = (detail?.Addresses ?? [])
                .OrderBy(address => address.SortOrder)
                .Select(address => new BoardAddressDto(
                    address.SortOrder,
                    address.Kind,
                    address.Company,
                    address.Name,
                    address.FirstName,
                    address.Zip,
                    address.City,
                    address.Street,
                    address.Floor))
                .ToList(),
            DispoRemarks = task.DispoRemarks,
            Volume = detail?.Volume ?? string.Empty,
            HeavyItems = detail?.HeavyItems ?? string.Empty,
            AuxiliaryMaterial = detail?.AuxiliaryMaterial ?? string.Empty,
            Assembly = detail?.Assembly ?? string.Empty,
            Packing = detail?.Packing ?? string.Empty,
            Instructions = detail?.Instructions ?? string.Empty,
            DateTimeText = detail?.DateTimeText ?? string.Empty,
            CanEdit = BoardTaskStates.CanEdit(state),
        };
    }

    /// <summary>Reihenfolge der Etappen (R-04): Kundenpriorität (0 zuletzt), Auftragsnummer, Etappennummer.</summary>
    public static IEnumerable<BoardTaskDto> Ordered(IEnumerable<BoardTaskDto> tasks) =>
        tasks
            .OrderBy(task => task.CustomerPriority <= 0 ? int.MaxValue : task.CustomerPriority)
            .ThenBy(task => task.OrderNumber)
            .ThenBy(task => task.TaskNumber);

    private static BoardAssignmentDto ToAssignment(DispoAssignment assignment, PlanningNames names)
    {
        var depot = assignment.DepotTimeFrom is not null || assignment.DepotTimeTo is not null;
        return new BoardAssignmentDto(
            assignment.Id,
            assignment.ResourceKind,
            assignment.ResourceId,
            names.Resources.GetValueOrDefault((assignment.ResourceKind, assignment.ResourceId)) ?? string.Empty,
            assignment.FunctionId,
            depot ? assignment.DepotTimeFrom : assignment.CustomerTimeFrom,
            depot ? assignment.DepotTimeTo : assignment.CustomerTimeTo,
            assignment.IsLeader,
            assignment.IsWish,
            assignment.IsScheduled,
            assignment.IsBroken,
            assignment.SmsStatus,
            assignment.SmsRemarks,
            assignment.Mobile,
            assignment.LocationId,
            assignment.AgencyOrderId,
            !assignment.IsDeletable);
    }

    /// <summary>Auftragsnummer wie in der Oberfläche: Bereichsnummer, Bindestrich, laufende Nummer fünfstellig.</summary>
    private static string FormatOrderNumber(int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{number / OrderBlockSize}-{number % OrderBlockSize:00000}");
}
