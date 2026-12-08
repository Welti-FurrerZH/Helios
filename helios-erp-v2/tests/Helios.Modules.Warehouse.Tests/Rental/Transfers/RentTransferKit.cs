using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Transfers;

/// <summary>
/// Erfundene Dossiers, Aufträge und Mietpositionen für die Tests des Transfers (Paket MT). Die Ports sind
/// Attrappen; <c>TransferOrderAsync</c> verhält sich wie <c>TransferRentalOrder</c>: wiederholbar über
/// <c>NewOrderId</c>, je Quelletappe eine neue Etappe, der neue Auftrag steht danach im Ziel-Dossier, die
/// Quellpositionen sind gelöscht; ein gelöschter neuer Auftrag meldet <c>TransferOrderDeleted</c>.
/// </summary>
internal sealed class RentTransferKit
{
    public static readonly Guid Department = Guid.Parse("7a000000-0000-4000-8000-000000000001");
    public static readonly Guid OtherDepartment = Guid.Parse("7a000000-0000-4000-8000-000000000002");
    public static readonly Guid Branch = Guid.Parse("7a000000-0000-4000-8000-000000000003");
    public static readonly Guid SchedulingDepartment = Guid.Parse("7a000000-0000-4000-8000-000000000004");
    public static readonly Guid CustomerId = Guid.Parse("7a000000-0000-4000-8000-000000000010");
    public static readonly Guid OtherCustomerId = Guid.Parse("7a000000-0000-4000-8000-000000000011");
    public static readonly Guid SourceId = Guid.Parse("7a000000-0000-4000-8000-000000000020");
    public static readonly Guid TargetId = Guid.Parse("7a000000-0000-4000-8000-000000000021");
    public static readonly Guid ResponsibleId = Guid.Parse("7a000000-0000-4000-8000-000000000030");
    public static readonly Guid OrderA = Guid.Parse("7a000000-0000-4000-8000-0000000000a1");
    public static readonly Guid OrderB = Guid.Parse("7a000000-0000-4000-8000-0000000000b1");
    public static readonly Guid TaskA = Guid.Parse("7a000000-0000-4000-8000-0000000000a2");
    public static readonly Guid TaskB = Guid.Parse("7a000000-0000-4000-8000-0000000000b2");
    public static readonly DateTimeOffset Now = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Day = new(2026, 11, 2);

    public const long SourceNumber = 2_026_010_001;
    public const long TargetNumber = 2_026_010_002;

    private readonly Dictionary<Guid, RentOrderTransfer> _created = [];

    public RentTransferKit()
    {
        Dossiers[SourceId] = Dossier(SourceId, SourceNumber, "Umzug Altbau");
        Dossiers[TargetId] = Dossier(TargetId, TargetNumber, "Umzug Neubau");
        Customers[CustomerId] = new WarehouseCustomer(CustomerId, 4711, "Muster AG", null, true, false);
        OrdersOfDossier[SourceId] = [OrderA, OrderB];
        RentAccount = Account(CustomerId, RentAccountKind.Rent);

        Names.IsAvailable.Returns(true);
        Names.GetDossiersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseDossier>>([.. call.Arg<IReadOnlyCollection<Guid>>().Distinct().Where(Dossiers.ContainsKey).Select(id => Dossiers[id])]));
        Names.GetCustomersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseCustomer>>([.. call.Arg<IReadOnlyCollection<Guid>>().Distinct().Where(Customers.ContainsKey).Select(id => Customers[id])]));
        Names.GetAddressesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseAddress>>([.. call.Arg<IReadOnlyCollection<Guid>>().Distinct().Where(Addresses.ContainsKey).Select(id => Addresses[id])]));
        Names.GetUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseUserName>>(
                [.. call.Arg<IReadOnlyCollection<Guid>>().Where(id => id == ResponsibleId).Select(id => new WarehouseUserName(id, "Hans Meier", "HM", Department, null))]));

        Orders.IsAvailable.Returns(true);
        Orders.ListOrderIdsOfDossierAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Guid>>(OrdersOfDossier.TryGetValue(call.Arg<Guid>(), out var ids) ? ids : []));
        Orders.GetPositionsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<RentPositionReference>>([.. call.Arg<IReadOnlyCollection<Guid>>().Where(Positions.ContainsKey).Select(id => Positions[id])]));
        Orders.GetTaskReferencesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<RentTaskReference>>([.. call.Arg<IReadOnlyCollection<Guid>>().Where(Tasks.ContainsKey).Select(id => Tasks[id])]));
        Orders.TransferOrderAsync(Arg.Any<RentOrderTransferRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Transfer(call.Arg<RentOrderTransferRequest>())));

        DossierDirectory.IsAvailable.Returns(true);
        DossierDirectory.GetOrderChecklistsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<RentOrderChecklist>>([.. Checklists.Where(row => call.Arg<IReadOnlyCollection<Guid>>().Contains(row.OrderId))]));
        DossierDirectory.EnsureOrderLinkAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(LinkFailure is null ? Result.Ok() : Result.Fail(LinkFailure)));

        Store.ListUnfinishedTransferIdsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Guid>>(
                [.. TransferList.Where(t => t.SourceDossierId == call.Arg<Guid>() && !t.IsDeleted && t.State != RentTransferState.Completed).Select(t => t.Id.Value)]));

        Transfers.GetWithStepsAsync(Arg.Any<RentTransferId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(TransferList.FirstOrDefault(t => t.Id == call.Arg<RentTransferId>())));
        Transfers.When(repository => repository.AddAsync(Arg.Any<RentTransfer>(), Arg.Any<CancellationToken>()))
            .Do(call =>
            {
                var transfer = call.Arg<RentTransfer>();
                transfer.SetCreated(Clock.UtcNow, "test");
                TransferList.Add(transfer);
            });
        Transfers.When(repository => repository.Remove(Arg.Any<RentTransfer>()))
            .Do(call => call.Arg<RentTransfer>().MarkDeleted(Now, "test"));

        Accounts.ListAsync(Arg.Any<IReadOnlyCollection<RentAccountId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<RentAccount>>([.. AccountList.Where(account => call.Arg<IReadOnlyCollection<RentAccountId>>().Contains(account.Id))]));
        Lines.ListByOrdersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<RentAccountLine>>(
                [.. LineList.Where(line => call.Arg<IReadOnlyCollection<Guid>>().Contains(line.OrderId) && (!call.Arg<bool>() || !line.IsClosed))]));

        Clock.UtcNow = Now;
    }

    public Dictionary<Guid, WarehouseDossier> Dossiers { get; } = [];

    public Dictionary<Guid, WarehouseCustomer> Customers { get; } = [];

    public Dictionary<Guid, WarehouseAddress> Addresses { get; } = [];

    public Dictionary<Guid, List<Guid>> OrdersOfDossier { get; } = [];

    public Dictionary<Guid, RentPositionReference> Positions { get; } = [];

    public Dictionary<Guid, RentTaskReference> Tasks { get; } = [];

    public List<RentOrderChecklist> Checklists { get; } = [];

    public List<RentAccount> AccountList { get; } = [];

    public List<RentAccountLine> LineList { get; } = [];

    public List<RentTransfer> TransferList { get; } = [];

    public List<RentOrderTransferRequest> TransferRequests { get; } = [];

    /// <summary>Neue Aufträge, die inzwischen gelöscht sind (<see cref="DeleteOrder"/>).</summary>
    public HashSet<Guid> DeletedOrders { get; } = [];

    public RentAccount RentAccount { get; }

    /// <summary>Gesetzt: <c>TransferOrderAsync</c> scheitert mit diesem Fehler.</summary>
    public IError? TransferFailure { get; set; }

    /// <summary>Gesetzt: <c>EnsureOrderLinkAsync</c> scheitert mit diesem Fehler.</summary>
    public IError? LinkFailure { get; set; }

    public IWarehouseNames Names { get; } = Substitute.For<IWarehouseNames>();

    public IRentOrderDirectory Orders { get; } = Substitute.For<IRentOrderDirectory>();

    public IRentDossierDirectory DossierDirectory { get; } = Substitute.For<IRentDossierDirectory>();

    public IRentTransferReadStore Store { get; } = Substitute.For<IRentTransferReadStore>();

    public IRentTransferProtocol Protocol { get; } = Substitute.For<IRentTransferProtocol>();

    public IRentTransferRepository Transfers { get; } = Substitute.For<IRentTransferRepository>();

    public IRentAccountRepository Accounts { get; } = Substitute.For<IRentAccountRepository>();

    public IRentAccountLineRepository Lines { get; } = Substitute.For<IRentAccountLineRepository>();

    public RentTestClock Clock { get; } = new();

    public ICurrentUser User { get; set; } = RentTestUsers.SignedIn(
        RentalPermissions.TransferView,
        RentalPermissions.TransferEdit,
        RentalPermissions.OrderEdit,
        RentalPermissions.DossierEdit);

    public TransferRentItemsHandler PlanHandler() =>
        new(Transfers, Accounts, Lines, Store, Orders, DossierDirectory, Names, User, Clock);

    public ResumeRentTransferHandler ResumeHandler() =>
        new(Transfers, Lines, Orders, DossierDirectory, Names, Protocol, User, Clock);

    public static WarehouseDossier Dossier(
        Guid id,
        long number,
        string name,
        Guid? department = null,
        bool isOpen = true,
        bool isActive = true,
        bool isLocked = false,
        bool isDeleted = false) =>
        new(id, number, name, department ?? Department, Branch, CustomerId, ResponsibleId, isActive, isOpen, isLocked, isDeleted);

    public RentAccount Account(Guid customerId, RentAccountKind kind)
    {
        var account = RentAccount.Create(customerId, kind, Department);
        AccountList.Add(account);
        return account;
    }

    /// <summary>Mietposition mit Lieferung, optional Rücknahme; die Auftragsposition wird angelegt.</summary>
    public RentAccountLine Line(
        Guid orderId,
        Guid taskId,
        Guid? positionId,
        decimal delivered = 5m,
        decimal returned = 0m,
        RentAccount? account = null,
        bool warehouseRent = false,
        int orderNumber = 4711,
        bool positionDeleted = false)
    {
        var reference = new RentLineReference(
            orderId, taskId, positionId, orderNumber, new DateOnly(2026, 3, 1), 1, SourceId, SourceNumber, Department, Branch, SchedulingDepartment, false);
        var line = RentAccountLine.Create((account ?? RentAccount).Id, reference, new RentItemSnapshot(Guid.NewGuid(), RentLineRules.RentGroupType, warehouseRent, false), Now);
        line.Deliver(RentJournalEntryId.New(), delivered, Day, "Lieferung", RentEntrySource.Manual, null, null, Now);
        if (returned > 0m)
        {
            line.Return(RentJournalEntryId.New(), returned, Day, "Rücknahme", RentEntrySource.Manual, null, Now);
        }

        if (positionId is { } position)
        {
            Positions[position] = new RentPositionReference(position, orderId, taskId, line.ItemId, 12.5m, 20, positionDeleted);
        }

        LineList.Add(line);
        return line;
    }

    /// <summary>Der neue Auftrag wird gelöscht: Er fehlt in den Aufträgen des Ziel-Dossiers, eine Wiederholung scheitert.</summary>
    public void DeleteOrder(Guid newOrderId)
    {
        DeletedOrders.Add(newOrderId);
        foreach (var orders in OrdersOfDossier.Values)
        {
            orders.Remove(newOrderId);
        }
    }

    /// <summary>
    /// Wie <c>TransferRentalOrder</c>: wiederholbar über <c>NewOrderId</c>, je Quelletappe eine Etappe; der neue
    /// Auftrag steht danach im Ziel-Dossier, die Quellpositionen (ohne Rechnung) sind gelöscht.
    /// </summary>
    private Result<RentOrderTransfer> Transfer(RentOrderTransferRequest request)
    {
        TransferRequests.Add(request);
        if (TransferFailure is not null)
        {
            return Result.Fail<RentOrderTransfer>(TransferFailure);
        }

        if (DeletedOrders.Contains(request.NewOrderId))
        {
            return Result.Fail<RentOrderTransfer>(new BusinessRuleError("Der neue Auftrag dieses Transfers wurde inzwischen gelöscht."));
        }

        if (_created.TryGetValue(request.NewOrderId, out var done))
        {
            return Result.Ok(done);
        }

        var number = 9_001 + _created.Count;
        var newTasks = new Dictionary<Guid, Guid>();
        var moves = new List<RentPositionMove>();
        foreach (var positionId in request.PositionIds)
        {
            var sourceTask = Positions[positionId].TaskId;
            if (!newTasks.TryGetValue(sourceTask, out var newTask))
            {
                newTask = Guid.NewGuid();
                newTasks[sourceTask] = newTask;
                Tasks[newTask] = new RentTaskReference(
                    newTask, request.NewOrderId, number, "Umzug", new DateOnly(2026, 11, 20), TargetId, CustomerId, Department, Branch, SchedulingDepartment,
                    newTasks.Count, new DateOnly(2026, 11, 21), ResponsibleId, false, false);
            }

            moves.Add(new RentPositionMove(positionId, Guid.NewGuid(), newTask, Tasks[newTask].TaskNumber));
        }

        foreach (var positionId in request.PositionIds)
        {
            Positions[positionId] = Positions[positionId] with { IsDeleted = true };
        }

        if (!OrdersOfDossier.TryGetValue(request.TargetDossierId, out var ofTarget))
        {
            ofTarget = [];
            OrdersOfDossier[request.TargetDossierId] = ofTarget;
        }

        ofTarget.Add(request.NewOrderId);
        var created = new RentOrderTransfer(request.NewOrderId, number, moves);
        _created[request.NewOrderId] = created;
        return Result.Ok(created);
    }

    public static string RuleOf(IResultBase result) =>
        result.Errors.Count > 0 && result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule?.ToString() ?? string.Empty : string.Empty;
}
