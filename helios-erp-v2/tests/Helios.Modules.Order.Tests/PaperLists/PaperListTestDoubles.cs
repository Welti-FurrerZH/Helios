using System.Text;
using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.PaperLists;
using Helios.Modules.Order.Domain.Papers;
using Helios.Modules.Order.Infrastructure.Persistence.PaperLists;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Order.Tests.PaperLists;

/// <summary>
/// Lesesicht im Speicher: Sie führt dieselben Ausdrücke aus wie <see cref="OrderPaperListReader"/>
/// (<see cref="OrderPaperListQueries"/>), nur gegen die Listen der Repositories im Speicher. «Nicht
/// gelöscht» besorgt hier <c>Visible</c>, in der Datenbank der Filter des Modells.
/// </summary>
internal sealed class InMemoryPaperListReader(
    InMemoryOrderEntryRepository orders,
    InMemoryOrderTaskRepository tasks,
    InMemoryOrderPositionRepository positions,
    InMemoryOrderTaskAssignmentRepository assignments) : IOrderPaperListReader
{
    public MaterialSlipTaskCriteria? LastMaterialSlipCriteria { get; private set; }

    public DeliveryNoteTaskCriteria? LastDeliveryNoteCriteria { get; private set; }

    public OrderSlipTaskCriteria? LastOrderSlipCriteria { get; private set; }

    public int LastSkip { get; private set; }

    public int LastTake { get; private set; }

    private IQueryable<OrderEntry> Orders => orders.Visible.AsQueryable();

    private IQueryable<OrderTask> Tasks => tasks.Visible.AsQueryable();

    private IQueryable<OrderPosition> Positions => positions.Visible.AsQueryable();

    private IQueryable<OrderTaskAssignment> Assignments => assignments.Visible.AsQueryable();

    public Task<PaperTaskPage> ListMaterialSlipTasksAsync(MaterialSlipTaskCriteria criteria, int skip, int take, CancellationToken cancellationToken = default)
    {
        LastMaterialSlipCriteria = criteria;
        LastSkip = skip;
        LastTake = take;
        if (!OrderPaperListQueries.HasScope(criteria))
        {
            return Task.FromResult(new PaperTaskPage([], 0));
        }

        var matches = OrderPaperListQueries.MaterialSlipMatches(Tasks, Orders, Positions, criteria);
        var rows = OrderPaperListQueries.MaterialSlipPage(matches, skip, take).ToList();
        return Task.FromResult(new PaperTaskPage(OrderPaperListQueries.ToRecords(rows), matches.Count()));
    }

    public Task<IReadOnlyList<PaperTaskRecord>> ListDeliveryNoteTasksAsync(DeliveryNoteTaskCriteria criteria, int take, CancellationToken cancellationToken = default)
    {
        LastDeliveryNoteCriteria = criteria;
        LastTake = take;
        var rows = OrderPaperListQueries.DeliveryNoteRows(Tasks, Orders, Positions, criteria, take).ToList();
        return Task.FromResult<IReadOnlyList<PaperTaskRecord>>(OrderPaperListQueries.ToRecords(rows));
    }

    public Task<IReadOnlyList<PaperTaskRecord>> ListOrderSlipTasksAsync(OrderSlipTaskCriteria criteria, int take, CancellationToken cancellationToken = default)
    {
        LastOrderSlipCriteria = criteria;
        LastTake = take;
        var rows = OrderPaperListQueries.OrderSlipRows(Tasks, Orders, Assignments, criteria, take).ToList();
        return Task.FromResult<IReadOnlyList<PaperTaskRecord>>(OrderPaperListQueries.ToRecords(rows));
    }
}

/// <summary>Sammelzugriff im Speicher: die sichtbaren Etappen mit diesen Ids, dieselben Objekte wie im Repository.</summary>
internal sealed class InMemoryPaperTaskStore(InMemoryOrderTaskRepository tasks) : IOrderPaperTaskStore
{
    public int Calls { get; private set; }

    public Task<IReadOnlyList<OrderTask>> ListForUpdateAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<OrderTask>>(tasks.Visible.Where(task => taskIds.Contains(task.Id)).ToList());
    }
}

/// <summary>Attrappe des Ports zur Systemverwaltung (L-12): Bereich je Benutzer.</summary>
internal sealed class FakePaperListUsers : IPaperListUsers
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, Guid?> Departments { get; } = [];

    public int Calls { get; private set; }

    public Task<Guid?> GetDepartmentIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(IsAvailable && Departments.TryGetValue(userId, out var departmentId) ? departmentId : null);
    }
}

/// <summary>Attrappe des Katalogs des leeren Materialscheins.</summary>
internal sealed class FakeEmptySlipItemCatalog : IEmptySlipItemCatalog
{
    public bool IsAvailable { get; set; } = true;

    public List<EmptySlipItem> Items { get; } = [];

    public IError? Failure { get; set; }

    public string? LastLanguage { get; private set; }

    public Task<Result<IReadOnlyList<EmptySlipItem>>> ListAsync(string language, CancellationToken cancellationToken)
    {
        LastLanguage = language;
        return Task.FromResult(Failure is { } failure
            ? Result.Fail<IReadOnlyList<EmptySlipItem>>(failure)
            : Result.Ok<IReadOnlyList<EmptySlipItem>>(Items.ToList()));
    }
}

/// <summary>
/// Attrappe von <see cref="IPdfMerger"/>: merkt sich jeden Aufruf und liefert die Inhalte aneinandergehängt,
/// je Datei eine Seite.
/// </summary>
internal sealed class FakePdfMerger : IPdfMerger
{
    public List<(IReadOnlyList<byte[]> Pdfs, string Title)> Calls { get; } = [];

    public string? FailWith { get; set; }

    public Task<RenderedPdf> MergeAsync(IReadOnlyList<byte[]> pdfs, string title, CancellationToken cancellationToken = default)
    {
        Calls.Add((pdfs.ToList(), title));
        if (FailWith is { } message)
        {
            throw new PrintDocumentException(message);
        }

        return Task.FromResult(new RenderedPdf(pdfs.SelectMany(pdf => pdf).ToArray(), pdfs.Count));
    }
}

/// <summary>Uhr eines Tests: Sie steht, bis der Test sie vorstellt.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public void Advance(TimeSpan by) => _ticks += by.Ticks;
}

/// <summary>
/// Attrappe von <see cref="IOrderPaperBuilder"/>: Das «PDF» einer Etappe ist der Text
/// «[Kennung]»; die Quelle trägt die Positionen der Etappe, damit der Vermerk (V-01, V-02) wie im
/// echten Ablauf wirkt.
/// </summary>
internal sealed class FakePaperBuilder(InMemoryOrderPositionRepository positions) : IOrderPaperBuilder
{
    public List<(OrderTaskId TaskId, OrderPaperKind Kind)> Built { get; } = [];

    /// <summary>Etappen, deren Papier scheitert.</summary>
    public HashSet<OrderTaskId> Failing { get; } = [];

    /// <summary>Hinweise, die jedes Papier trägt.</summary>
    public List<string> CommonWarnings { get; } = [];

    /// <summary>Hinweise einzelner Etappen.</summary>
    public Dictionary<OrderTaskId, List<string>> TaskWarnings { get; } = [];

    /// <summary>Nicht ersetzte Platzhalter einzelner Etappen.</summary>
    public Dictionary<OrderTaskId, List<string>> Unresolved { get; } = [];

    /// <summary>Läuft vor jedem Papier, z. B. um die Uhr eines Tests vorzustellen.</summary>
    public Action? BeforeBuild { get; set; }

    public Guid? BlankDepartmentId { get; private set; }

    public IReadOnlyList<MaterialSlipCatalogItem>? BlankItems { get; private set; }

    public int BlankCalls { get; private set; }

    /// <summary>
    /// Die Kennung der Etappe, wie die Liste der Maske sie zeigt: «305-00012-A1» beim Auftragsschein,
    /// sonst die Nummer des Materialscheins «305-00012-M1». Eigens gebildet, nicht über den geprüften Code.
    /// </summary>
    public static string Label(OrderEntry order, OrderTask task, OrderPaperKind kind) =>
        kind == OrderPaperKind.OrderSlip
            ? $"{OrderNumbering.Format(order.Number)}-A{task.Number}"
            : MaterialSlipRules.SlipNumber(OrderNumbering.Format(order.Number), task.Number);

    public static string Text(byte[] content) => Encoding.UTF8.GetString(content);

    public Task<Result<(OrderPaperPdf Pdf, OrderPaperSource Source)>> BuildAsync(OrderEntry order, OrderTask? task, OrderPaperKind kind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);
        BeforeBuild?.Invoke();
        Built.Add((task.Id, kind));
        if (Failing.Contains(task.Id))
        {
            var error = new BusinessRuleError("Das PDF lässt sich nicht erstellen: Bild ungültig.");
            error.WithMetadata(BusinessRuleError.RuleMetadataKey, OrderPaperBuilder.NotPrintableRule);
            return Task.FromResult(Result.Fail<(OrderPaperPdf, OrderPaperSource)>(error));
        }

        var label = Label(order, task, kind);
        var source = new OrderPaperSource
        {
            Kind = kind,
            Order = order,
            Tasks = [new OrderPaperTaskSource(task, positions.Visible.Where(position => position.TaskId == task.Id).ToList(), [], [])],
            PrintedOn = new DateOnly(2026, 11, 25),
        };
        var warnings = CommonWarnings.Concat(TaskWarnings.TryGetValue(task.Id, out var own) ? own : []).ToList();
        var pdf = new OrderPaperPdf(
            Encoding.UTF8.GetBytes($"[{label}]"),
            $"{OrderPaperKinds.Title(kind)}-{label}.pdf",
            1,
            warnings,
            Unresolved.TryGetValue(task.Id, out var unresolved) ? unresolved : []);
        return Task.FromResult(Result.Ok((pdf, source)));
    }

    public Task<Result<OrderPaperPdf>> BuildBlankMaterialSlipAsync(Guid? departmentId, IReadOnlyList<MaterialSlipCatalogItem> items, CancellationToken cancellationToken)
    {
        BlankCalls++;
        BlankDepartmentId = departmentId;
        BlankItems = items;
        IReadOnlyList<string> warnings = items.Count == 0 ? ["Keine Artikel; die Materialliste des Scheins bleibt leer."] : [];
        return Task.FromResult(Result.Ok(new OrderPaperPdf(Encoding.UTF8.GetBytes("[leer]"), MaterialSlipFactory.BlankFileName, 1, warnings, [])));
    }
}
