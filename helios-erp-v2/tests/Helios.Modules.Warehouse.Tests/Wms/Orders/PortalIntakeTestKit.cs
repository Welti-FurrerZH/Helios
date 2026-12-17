using System.Security.Cryptography;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>Portaldaten im Speicher (wie die Abfragen der Infrastruktur, nur Aufträge mit nicht gelöschtem WMS-Teil).</summary>
internal sealed class MemoryOrderPortalData(MemoryWmsOrders orders, MemoryWmsItems items) : IWmsOrderPortalDataStore
{
    public List<WmsOrderPortalData> Rows { get; } = [];

    public List<WmsOrderPortalData> Removed { get; } = [];

    /// <summary>SHA-256 je Dokument (Doppel-Prüfung der Anhänge).</summary>
    public Dictionary<Guid, string> Sha256ByDocument { get; } = [];

    /// <summary>Aufrufe von <see cref="FindManyAsync"/> (die Suche mit Status-Filter liest nur die Seite ganz).</summary>
    public List<IReadOnlyCollection<Guid>> FindManyCalls { get; } = [];

    public Task<WmsOrderPortalData?> GetByOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Rows.Find(row => row.OrderId == orderId));

    public void Add(WmsOrderPortalData data) => Rows.Add(data);

    public void Remove(WmsOrderPortalData data)
    {
        Rows.Remove(data);
        Removed.Add(data);
    }

    public Task<WmsOrderPortalEntry?> FindAsync(Guid clientId, Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Entries(clientId).FirstOrDefault(entry => entry.Data.OrderId == orderId));

    public Task<IReadOnlyList<WmsOrderPortalEntry>> FindManyAsync(Guid clientId, IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        FindManyCalls.Add(orderIds);
        return Task.FromResult<IReadOnlyList<WmsOrderPortalEntry>>(Entries(clientId).Where(entry => orderIds.Contains(entry.Data.OrderId)).ToList());
    }

    public async Task<IReadOnlyList<WmsPortalStatusCandidate>> ListStatusCandidatesAsync(
        Guid clientId,
        WmsPortalOrderFilter filter,
        WmsPortalOrderSort sort,
        bool descending,
        int limit,
        CancellationToken cancellationToken)
    {
        var page = await SearchAsync(clientId, filter, sort, descending, 0, limit, cancellationToken);
        return page.Items.Select(entry => new WmsPortalStatusCandidate(entry.Data.OrderId, entry.Data.TaskId, entry.Data.RequestedStatus)).ToList();
    }

    public Task<IReadOnlyList<WmsPortalAttachmentKey>> ListAttachmentKeysAsync(Guid orderId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsPortalAttachmentKey>>(orders.Documents
            .Where(document => document.OrderId == orderId && document.Kind == WmsTaskDocumentKind.PortalAttachment)
            .Select(document => new WmsPortalAttachmentKey(document.Id, document.FileName, Sha256ByDocument.GetValueOrDefault(document.Id) ?? string.Empty))
            .Take(limit)
            .ToList());

    public Task<WmsOrderPortalEntryPage> SearchAsync(
        Guid clientId,
        WmsPortalOrderFilter filter,
        WmsPortalOrderSort sort,
        bool descending,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var found = Entries(clientId)
            .Where(entry => Contains(entry.Data.Title, filter.Title) && Contains(entry.Data.CostCenter, filter.CostCenter))
            .Where(entry => filter.ExecutionDate is null || entry.Data.ExecutionDate == filter.ExecutionDate)
            .ToList();
        var sorted = sort switch
        {
            WmsPortalOrderSort.OrderNumber => found.OrderBy(entry => entry.Data.OrderNumber),
            WmsPortalOrderSort.ExecutionDate => found.OrderBy(entry => entry.Data.ExecutionDate),
            _ => found.OrderBy(entry => entry.Data.Title, StringComparer.Ordinal),
        };
        var list = (descending ? sorted.Reverse() : sorted).ToList();
        return Task.FromResult(new WmsOrderPortalEntryPage(list.Skip(skip).Take(take).ToList(), list.Count));
    }

    public Task<IReadOnlyList<WmsPortalLineRow>> ListLinesAsync(IReadOnlyCollection<Guid> taskIds, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsPortalLineRow>>(orders.Orders
            .SelectMany(order => order.Lines)
            .Where(line => taskIds.Contains(line.TaskId))
            .Select(line =>
            {
                var item = items.Items.Find(candidate => candidate.ItemId == line.ItemId.Value);
                return new WmsPortalLineRow(line.Id.Value, line.TaskId, line.Sequence, line.ItemId.Value, item?.Number ?? string.Empty, item?.Name ?? string.Empty,
                    line.Quantity, line.Duration, line.LineTypeNumber, line.Room, line.UnitPrice);
            })
            .Take(limit)
            .ToList());

    public Task<IReadOnlyList<WmsTaskDocumentInfo>> ListAttachmentsAsync(IReadOnlyCollection<Guid> orderIds, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTaskDocumentInfo>>(orders.Documents
            .Where(document => orderIds.Contains(document.OrderId) && document.Kind == WmsTaskDocumentKind.PortalAttachment)
            .Select(document => new WmsTaskDocumentInfo(document.Id, document.OrderId, document.TaskId, document.Kind, document.FileName, "application/pdf", 3, DateTimeOffset.UnixEpoch))
            .Take(limit)
            .ToList());

    public Task<IReadOnlyList<string>> ListCostCentersAsync(Guid clientId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(Entries(clientId)
            .Select(entry => entry.Data.CostCenter)
            .Where(costCenter => costCenter.Length > 0)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .Take(limit)
            .ToList());

    private static bool Contains(string value, string? part) =>
        string.IsNullOrWhiteSpace(part) || value.Contains(part.Trim(), StringComparison.OrdinalIgnoreCase);

    private IEnumerable<WmsOrderPortalEntry> Entries(Guid clientId) =>
        from row in Rows
        join order in orders.Orders on row.OrderId equals order.OrderId
        where row.ClientId.Value == clientId && order.ClientId.Value == clientId
        select new WmsOrderPortalEntry(row, (uint)order.Revision, order.PortalAccountId, order.LegacyOrderUserId);
}

/// <summary>Portalaufträge im Kern über den Ablauf der Lageraufträge (erfundene Werte).</summary>
internal sealed class PortalIntakeTestKit
{
    public static readonly DateOnly Today = new(2026, 12, 15);

    public static readonly Guid AccountId = Guid.Parse("7a1f0000-0000-4000-8000-0000000000a1");

    public static readonly Guid OtherAccountId = Guid.Parse("7a1f0000-0000-4000-8000-0000000000a2");

    public PortalIntakeTestKit()
    {
        Base.Clock.Today.Returns(Today);
        Base.DossierGateway.EnsureMonthDossierAsync(Arg.Any<WmsMonthDossierRequest>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(WmsOrderTestKit.DossierId));
        Base.DossierGateway.EnsureOrderLinkAsync(default, default, default, default).ReturnsForAnyArgs(Result.Ok(Guid.NewGuid()));
        Base.OrderGateway.UpdateOrderAsync(default, default!, default).ReturnsForAnyArgs(Result.Ok());
        Base.OrderGateway.DeleteOrderAsync(default, default).ReturnsForAnyArgs(Result.Ok());
        Base.OrderGateway.GetOrderHeadsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<WmsOrderHead>)call.Arg<IReadOnlyCollection<Guid>>()
                .Select(id => new WmsOrderHead(id, 2_612_345, WmsOrderTestKit.DossierId, 2_261_104_005, WmsOrderTestKit.DepartmentId, null,
                    WmsOrderTestKit.CustomerId, null, "Ausstellung", "REF-1", Today, WmsOrderTestKit.ResponsibleId, null, false))
                .ToList());
        Base.OrderCreatedIs();
        TaskIs(WmsPortalOrderStatuses.Entered);
        Prices.CalculateAsync(default, default!, default).ReturnsForAnyArgs(call =>
        {
            var request = call.ArgAt<WmsPriceRequest>(1);
            return Result.Ok<IReadOnlyList<WmsPriceLine>>(request.Positions
                .Select(position => new WmsPriceLine(position.Position, position.ItemId, 12.5m, 12.5m * position.Quantity))
                .ToList());
        });
        Documents.StoreAsync(default, default, default, default!, default!, default!, default).ReturnsForAnyArgs(_ => Result.Ok(Guid.NewGuid()));
        PortalData = new MemoryOrderPortalData(Base.Orders, Base.Items);
        Service = new WmsOrderService(Base.Orders, Base.Clients, Base.Items, Base.OrderGateway, Base.DossierGateway, WmsSettings.Default, Base.Names, PortalData);
        Intake = new WmsPortalOrderIntake(Service, Base.Orders, ItemRepository, Prices, Documents, PortalData, Base.OrderGateway, Base.Clock);
        Directory = new WmsPortalOrderDirectory(PortalData, Base.OrderGateway, Documents, Base.Clock);
    }

    public WmsOrderTestKit Base { get; } = new();

    public IWmsItemRepository ItemRepository { get; } = Substitute.For<IWmsItemRepository>();

    public IWmsPriceCalculator Prices { get; } = Substitute.For<IWmsPriceCalculator>();

    public IWmsTaskDocumentStore Documents { get; } = Substitute.For<IWmsTaskDocumentStore>();

    public MemoryOrderPortalData PortalData { get; }

    public WmsOrderService Service { get; }

    public WmsPortalOrderIntake Intake { get; }

    public WmsPortalOrderDirectory Directory { get; }

    /// <summary>
    /// Anhänge wie die Ersatz-Ablage: jeder gespeicherte Anhang erscheint als Dokument des Auftrags mit dem SHA-256 seines
    /// Inhalts (für die Doppel-Prüfung).
    /// </summary>
    public void StoreDocumentsLikeTheStore() =>
        Documents.StoreAsync(default, default, default, default!, default!, default!, default).ReturnsForAnyArgs(call =>
        {
            var document = WmsTaskDocument.Create(
                Guid.NewGuid(), call.ArgAt<Guid>(0), call.ArgAt<Guid>(1), call.ArgAt<WmsTaskDocumentKind>(2), WmsFileId.New(), call.ArgAt<string>(3));
            Base.Orders.AddDocument(document);
            PortalData.Sha256ByDocument[document.Id] = Convert.ToHexStringLower(SHA256.HashData(call.ArgAt<byte[]>(5)));
            return Result.Ok(document.Id);
        });

    /// <summary>Ein schon vorhandener Anhang aus dem Portal.</summary>
    public void AttachmentExists(string fileName, byte[] content)
    {
        var document = WmsTaskDocument.Create(Guid.NewGuid(), WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, WmsTaskDocumentKind.PortalAttachment, WmsFileId.New(), fileName);
        Base.Orders.AddDocument(document);
        PortalData.Sha256ByDocument[document.Id] = Convert.ToHexStringLower(SHA256.HashData(content));
    }

    /// <summary>Etappe 1 aus Sicht des Auftrags (Port).</summary>
    public void TaskIs(
        int status,
        bool showInScheduling = false,
        bool isDeleted = false,
        Guid? taskId = null,
        Guid? orderId = null,
        int orderNumber = 2_612_345,
        string title = "Leihgabe Kunsthaus") =>
        Base.TaskInfos[taskId ?? WmsOrderTestKit.TaskId] = new WmsTaskInfo(
            taskId ?? WmsOrderTestKit.TaskId, orderId ?? WmsOrderTestKit.OrderId, orderNumber, 1, string.Empty, new DateOnly(2026, 12, 21), showInScheduling, status,
            title, title, "Zeile 1\nZeile 2", WmsOrderTestKit.CustomerId, WmsOrderTestKit.DossierId, 2_261_104_005, "Kunsthaus Beispiel", isDeleted);

    /// <summary>Ein Vorgang des Portalkontos.</summary>
    public static WmsOrderOrigin Origin(Guid? operationId = null, Guid? accountId = null) =>
        new(accountId ?? AccountId, operationId ?? Guid.NewGuid());

    /// <summary>Eingabe des Portals mit zwei Adressen, einer Zeile und einem Anhang.</summary>
    public static WmsPortalOrderInput Input(
        int status = 15,
        string title = "Leihgabe Kunsthaus",
        IReadOnlyList<WmsPortalOrderLine>? lines = null,
        IReadOnlyList<WmsPortalOrderDocument>? documents = null,
        string costCenter = "KST 4711") =>
        new(
            title,
            null,
            status,
            "PO-77",
            costCenter,
            "Muster Max",
            "044 000 00 00",
            "079 000 00 00",
            "max@example.test",
            new DateOnly(2026, 12, 21),
            new TimeOnly(7, 30),
            "Zeile 1\nZeile 2",
            "Bitte klingeln\nHintereingang",
            [
                new WmsPortalOrderAddress(1, 1, null, 12, "Museum Muster", string.Empty, "Hauptstrasse 1", string.Empty, "3. OG", "B7", "8000", "Zürich", null, "044 111 11 11", string.Empty, "Rampe"),
                new WmsPortalOrderAddress(2, 1, null, null, "Kunsthaus Beispiel", "Bea", "Seeweg 2", "Postfach", string.Empty, string.Empty, "8001", "Zürich", null, string.Empty, "079 222 22 22", string.Empty),
            ],
            lines ?? [new WmsPortalOrderLine(WmsOrderTestKit.ItemId, null, 2m, 1.5m, WmsLineTypes.Issue, "Saal 1")],
            documents ?? [new WmsPortalOrderDocument("Plan", "plan.pdf", "application/pdf", [0x25, 0x50, 0x44])]);
}
