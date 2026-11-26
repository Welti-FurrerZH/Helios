using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;

namespace Helios.Modules.Project.Tests.DossierClosing;

/// <summary>Fakten im Arbeitsspeicher; zählt die Aufrufe.</summary>
internal sealed class FakeDossierClosingFacts : IDossierClosingFacts
{
    public bool IsAvailable { get; init; } = true;

    public DossierClosingFacts Facts { get; set; } = DossierClosingFacts.Unknown;

    public int Calls { get; private set; }

    public Task<DossierClosingFacts> GetAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Facts);
    }

    /// <summary>Auftrag, Rechnung und Mietkonto haben geantwortet.</summary>
    public static DossierClosingFacts Complete(
        DateOnly? latestTask = null,
        DateOnly? latestInvoice = null,
        bool openRentItems = false,
        int orderCount = 1) =>
        new(latestTask, latestInvoice, openRentItems, orderCount, OrdersKnown: true, InvoicesKnown: true, RentAccountKnown: true);
}

/// <summary>Verknüpfungen «Auftrag im Dossier» im Arbeitsspeicher (nur die lesenden Methoden).</summary>
internal sealed class InMemoryDossierOrderRepository : IDossierOrderRepository
{
    private readonly List<DossierOrder> _items = [];

    public List<IReadOnlyCollection<Guid>> RequestedOrders { get; } = [];

    public DossierOrder Link(DossierId dossierId, Guid orderId, Guid? checklistId)
    {
        var link = DossierOrder.Create(DossierOrderId.New(), dossierId, orderId, checklistId);
        _items.Add(link);
        return link;
    }

    public Task<DossierOrder?> GetByIdAsync(DossierOrderId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(link => link.Id == id && !link.IsDeleted));

    public Task<bool> ExistsAsync(DossierOrderId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(link => link.Id == id && !link.IsDeleted));

    public Task AddAsync(DossierOrder entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(DossierOrder entity)
    {
    }

    public void Remove(DossierOrder entity) => entity.MarkDeleted(DateTimeOffset.UnixEpoch, "anna");

    public Task<IReadOnlyList<DossierOrder>> ListByDossierAsync(DossierId dossierId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DossierOrder>>(_items.Where(link => link.DossierId == dossierId && !link.IsDeleted).ToList());

    public Task<DossierOrder?> FindByOrderAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(link => link.OrderId == orderId && !link.IsDeleted));

    public Task<IReadOnlyList<DossierOrder>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
    {
        RequestedOrders.Add(orderIds);
        return Task.FromResult<IReadOnlyList<DossierOrder>>(_items
            .Where(link => link.OrderId is { } orderId && orderIds.Contains(orderId) && !link.IsDeleted)
            .ToList());
    }
}
