using FluentAssertions;
using FluentResults;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Modules.Project.Tests.Dossiers;
using Helios.Modules.Project.Tests.DossierSteps;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Project.Tests.DossierOrders;

/// <summary>Verknüpfungen im Arbeitsspeicher; gelöschte bleiben wie in der Datenbank als Zeile erhalten.</summary>
internal sealed class InMemoryDossierOrderRepository : IDossierOrderRepository
{
    private readonly List<DossierOrder> _items = [];

    /// <summary>Alle Verknüpfungen, auch die gelöschten.</summary>
    public IReadOnlyList<DossierOrder> All => _items;

    /// <summary>Die nicht gelöschten Verknüpfungen.</summary>
    public IReadOnlyList<DossierOrder> Live => _items.Where(link => !link.IsDeleted).ToList();

    public int Updates { get; private set; }

    public void Seed(params DossierOrder[] links) => _items.AddRange(links);

    public Task<DossierOrder?> GetByIdAsync(DossierOrderId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Live.FirstOrDefault(link => link.Id == id));

    public Task<bool> ExistsAsync(DossierOrderId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Live.Any(link => link.Id == id));

    public Task AddAsync(DossierOrder entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(DossierOrder entity) => Updates++;

    public void Remove(DossierOrder entity) => entity.MarkDeleted(DossierClock.Now, "anna");

    public Task<IReadOnlyList<DossierOrder>> ListByDossierAsync(DossierId dossierId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DossierOrder>>(Live.Where(link => link.DossierId == dossierId).ToList());

    public Task<DossierOrder?> FindByOrderAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Live.FirstOrDefault(link => link.OrderId == orderId));

    public Task<IReadOnlyList<DossierOrder>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DossierOrder>>(Live.Where(link => link.OrderId is { } id && orderIds.Contains(id)).ToList());
}

/// <summary>Ein Auftrag des Moduls Aufträge, wie ihn die Attrappe führt.</summary>
internal sealed class FakeOrder
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public int Number { get; init; }

    public string Title { get; init; } = "Umzug";

    public int Status { get; init; } = 15;

    public Guid? CustomerId { get; init; }

    public Guid? ParentId { get; set; }

    public Guid? QuotationId { get; init; }

    public uint Version { get; set; } = 7;

    public bool IsDeleted { get; set; }

    /// <summary>Die Wahrheit: das Dossier des Auftrags (<c>OrderEntry.DossierId</c>).</summary>
    public Guid DossierId { get; set; }

    public DossierOrderSummary ToSummary() =>
        new(Id, Number, Title, Status, CustomerId, ParentId, QuotationId, Version, IsDeleted);
}

/// <summary>Das Modul Aufträge im Arbeitsspeicher, mit Aufzeichnung der Aufrufe.</summary>
internal sealed class FakeDossierOrderGateway : IDossierOrderGateway
{
    private int _nextNumber = 5000;

    public bool IsAvailable { get; init; } = true;

    public List<FakeOrder> Orders { get; } = [];

    public List<(Guid DossierId, Guid? QuotationId)> Created { get; } = [];

    public List<(Guid Source, Guid Department, Guid? Branch, bool AsSubOrder)> Copied { get; } = [];

    public List<(Guid OrderId, uint Version)> Deleted { get; } = [];

    public List<(IReadOnlyCollection<Guid> OrderIds, Guid Target)> Moved { get; } = [];

    /// <summary>Lässt den nächsten schreibenden Aufruf mit diesem Fehler scheitern.</summary>
    public IError? FailWith { get; set; }

    /// <summary>Lässt die Liste mit diesem Fehler scheitern.</summary>
    public IError? ListFailsWith { get; set; }

    public FakeOrder Add(Dossier dossier, int number, Guid? parent = null, Guid? customer = null, string title = "Umzug")
    {
        var order = new FakeOrder
        {
            Number = number,
            ParentId = parent,
            CustomerId = customer ?? dossier.CustomerId,
            Title = title,
            DossierId = dossier.Id.Value,
        };
        Orders.Add(order);
        return order;
    }

    public FakeOrder Order(Guid id) => Orders.Single(order => order.Id == id);

    public Task<Result<IReadOnlyList<DossierOrderSummary>>> ListAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        if (ListFailsWith is { } error)
        {
            return Task.FromResult(Result.Fail<IReadOnlyList<DossierOrderSummary>>(error));
        }

        // Wie ListOrdersOfDossier: alle Aufträge mit dieser Dossier-Id; gelöschte liefert die Attrappe
        // mit, damit der Filter des Dossiers geprüft wird (K-4).
        IReadOnlyList<DossierOrderSummary> found = Orders.Where(order => order.DossierId == dossierId).Select(order => order.ToSummary()).ToList();
        return Task.FromResult(Result.Ok(found));
    }

    public Task<Result<Guid>> CreateAsync(Guid dossierId, Guid? quotationId, CancellationToken cancellationToken)
    {
        if (TakeFailure() is { } error)
        {
            return Task.FromResult(Result.Fail<Guid>(error));
        }

        Created.Add((dossierId, quotationId));
        var order = new FakeOrder { Number = ++_nextNumber, DossierId = dossierId, QuotationId = quotationId };
        Orders.Add(order);
        return Task.FromResult(Result.Ok(order.Id));
    }

    public Task<Result<Guid>> CopyAsync(Guid sourceOrderId, Guid departmentId, Guid? branchId, bool asSubOrder, CancellationToken cancellationToken)
    {
        if (TakeFailure() is { } error)
        {
            return Task.FromResult(Result.Fail<Guid>(error));
        }

        Copied.Add((sourceOrderId, departmentId, branchId, asSubOrder));
        var source = Order(sourceOrderId);
        var copy = new FakeOrder
        {
            Number = ++_nextNumber,
            DossierId = source.DossierId,
            CustomerId = source.CustomerId,
            ParentId = asSubOrder ? source.Id : null,
        };
        Orders.Add(copy);
        return Task.FromResult(Result.Ok(copy.Id));
    }

    public Task<Result> DeleteAsync(Guid orderId, uint expectedVersion, CancellationToken cancellationToken)
    {
        if (TakeFailure() is { } error)
        {
            return Task.FromResult(Result.Fail(error));
        }

        var order = Order(orderId);
        if (order.Version != expectedVersion)
        {
            return Task.FromResult(Result.Fail(new ConflictError("Der Auftrag wurde inzwischen geändert.")));
        }

        Deleted.Add((orderId, expectedVersion));
        order.IsDeleted = true;
        return Task.FromResult(Result.Ok());
    }

    public Task<Result<IReadOnlyList<Guid>>> MoveAsync(IReadOnlyCollection<Guid> orderIds, Guid targetDossierId, CancellationToken cancellationToken)
    {
        if (TakeFailure() is { } error)
        {
            return Task.FromResult(Result.Fail<IReadOnlyList<Guid>>(error));
        }

        Moved.Add((orderIds, targetDossierId));
        var moved = new List<Guid>();
        foreach (var id in orderIds)
        {
            MoveWithChildren(Order(id), targetDossierId, moved);
        }

        return Task.FromResult(Result.Ok<IReadOnlyList<Guid>>(moved.Distinct().ToList()));
    }

    private void MoveWithChildren(FakeOrder order, Guid target, List<Guid> moved)
    {
        if (moved.Contains(order.Id))
        {
            return;
        }

        order.DossierId = target;
        moved.Add(order.Id);
        foreach (var child in Orders.Where(candidate => candidate.ParentId == order.Id && !candidate.IsDeleted).ToList())
        {
            MoveWithChildren(child, target, moved);
        }
    }

    private IError? TakeFailure()
    {
        var error = FailWith;
        FailWith = null;
        return error;
    }
}

/// <summary>Bezeichnungen der Checklisten aus den Checklisten der Testwelt, mit Zählung der Abfragen.</summary>
internal sealed class FakeDossierOrderChecklistReader(StepTestChecklists checklists) : IDossierOrderChecklistReader
{
    public int Calls { get; private set; }

    public async Task<IReadOnlyList<DossierOrderChecklistInfo>> FindAsync(
        IReadOnlyCollection<Guid> checklistIds,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        var all = await checklists.ListAsync(includeDeleted: true, cancellationToken);
        return all
            .Where(checklist => checklistIds.Contains(checklist.Id.Value))
            .Select(checklist => new DossierOrderChecklistInfo(checklist.Id.Value, checklist.Name, checklist.IsDeleted))
            .ToList();
    }
}

/// <summary>Alles, was die Handler der Aufträge im Dossier brauchen, im Arbeitsspeicher.</summary>
internal sealed class DossierOrderTestWorld
{
    public static readonly ProjectChecklistStepId PointA = ProjectChecklistStepId.New();
    public static readonly ProjectChecklistStepId PointB = ProjectChecklistStepId.New();
    public static readonly ProjectChecklistStepId PointX = ProjectChecklistStepId.New();

    public DossierOrderTestWorld()
    {
        ChecklistNames = new FakeDossierOrderChecklistReader(Checklists);
        StepService = new DossierStepService(Steps, Checklists);
        Users.Users[DossierSample.Anna] = Users.Users[DossierSample.Anna] with { CanTransferOrders = true };
    }

    public InMemoryDossierRepository Dossiers { get; } = new();

    public InMemoryDossierOrderRepository Links { get; } = new();

    public InMemoryDossierStepRepository Steps { get; } = new();

    public StepTestChecklists Checklists { get; } = new();

    public FakeDossierOrderChecklistReader ChecklistNames { get; }

    public FakeDossierOrderGateway Gateway { get; set; } = new();

    public FakeDossierCustomerReader Customers { get; set; } = DossierSample.Customers();

    public FakeDossierUserReader Users { get; } = DossierSample.Users();

    public DossierClock Clock { get; } = new();

    public IDossierStepService StepService { get; }

    /// <summary>Anna mit Lese-, Änderungs- und Löschrecht; das Kennzeichen «Auftragstransfer» trägt sie.</summary>
    public static ICurrentUser Editor() =>
        new DossierCurrentUser(DossierSample.Anna, DossierPermissions.View, DossierPermissions.Edit, DossierPermissions.Delete);

    /// <summary>Beat darf bearbeiten, trägt aber kein Kennzeichen «Auftragstransfer».</summary>
    public static ICurrentUser EditorWithoutTransfer() =>
        new DossierCurrentUser(DossierSample.Beat, DossierPermissions.View, DossierPermissions.Edit);

    public static ICurrentUser Reader() => new DossierCurrentUser(DossierSample.Anna, DossierPermissions.View);

    public Dossier AddDossier(int serial = 1, Guid? customer = null)
    {
        var dossier = DossierSample.Open(serial, customer: customer);
        Dossiers.AddAsync(dossier).GetAwaiter().GetResult();
        return dossier;
    }

    /// <summary>Eine Auftrags-Checkliste der Sparte des Dossiers mit den Punkten A und B.</summary>
    public ProjectChecklist OrderChecklist(string name = "Umzug Auftrag", bool isProject = false, Guid? branchId = null)
    {
        var checklist = StepSample.Checklist(
            name,
            isProject,
            branchId ?? DossierSample.Branch,
            StepSample.Point(PointA, 10, "Auftrag bestätigen"),
            StepSample.Point(PointB, 20, "Material bereitstellen"));
        Checklists.Seed(checklist);
        return checklist;
    }

    /// <summary>Eine zweite Auftrags-Checkliste mit dem Punkt X.</summary>
    public ProjectChecklist OtherChecklist()
    {
        var checklist = StepSample.Checklist("Lager Auftrag", isProject: false, DossierSample.Branch, StepSample.Point(PointX, 10, "Einlagern"));
        Checklists.Seed(checklist);
        return checklist;
    }

    /// <summary>Ein Auftrag im Dossier mit Verknüpfung und den Schritten der Checkliste.</summary>
    public async Task<(FakeOrder Order, DossierOrder Link)> AddLinkedOrderAsync(Dossier dossier, ProjectChecklist checklist, int number, Guid? parent = null)
    {
        var order = Gateway.Add(dossier, number, parent);
        var link = DossierOrder.Create(DossierOrderId.New(), dossier.Id, order.Id, checklist.Id.Value);
        Links.Seed(link);
        (await StepService.ResetAsync(dossier.Id, link.Id, checklist.Id.Value, default)).IsSuccess.Should().BeTrue();
        return (order, link);
    }

    /// <summary>Die nicht gelöschten Schritte einer Verknüpfung, gleich in welchem Dossier.</summary>
    public IReadOnlyList<DossierStep> StepsOf(DossierOrderId link) =>
        Steps.Live.Where(step => step.DossierOrderId == link).ToList();

    public AddOrderToDossierHandler Add(ICurrentUser? user = null) =>
        new(Dossiers, Links, Gateway, Customers, Checklists, StepService, user ?? Editor(), Clock, NullLogger<AddOrderToDossierHandler>.Instance);

    public CopyOrderInDossierHandler Copy(ICurrentUser? user = null) =>
        new(Dossiers, Links, Gateway, Customers, Checklists, StepService, user ?? Editor(), Clock, NullLogger<CopyOrderInDossierHandler>.Instance);

    public RemoveOrderFromDossierHandler Remove(ICurrentUser? user = null) =>
        new(Dossiers, Links, Gateway, Customers, StepService, user ?? Editor(), Clock);

    public TransferDossierOrdersHandler Transfer(ICurrentUser? user = null) =>
        new(Dossiers, Links, Gateway, Customers, Users, StepService, user ?? Editor(), Clock);

    public EnsureDossierOrderLinkHandler Ensure(ICurrentUser? user = null) =>
        new(Dossiers, Links, Gateway, Checklists, StepService, user ?? Editor(), Clock);

    public RemoveDossierOrderLinkHandler RemoveLink(ICurrentUser? user = null) =>
        new(Links, StepService, user ?? Editor());

    public MoveDossierOrderLinksHandler MoveLinks(ICurrentUser? user = null) =>
        new(Dossiers, Links, StepService, user ?? Editor());

    public ListDossierOrdersHandler List(ICurrentUser? user = null) =>
        new(Dossiers, Links, Gateway, Customers, ChecklistNames, user ?? Editor());
}
