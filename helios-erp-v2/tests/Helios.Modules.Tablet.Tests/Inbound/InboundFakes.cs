using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Tablet.Tests.Inbound;

// Speicher und Ports im Arbeitsspeicher für die Tests des Eingangs (Paket X4). «Gespeichert» ist, was
// aufgenommen wurde; die Tests prüfen das ausdrückliche Speichern über FakeUnitOfWork.Saves.

internal sealed class FakeClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 26, 16, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);

    public TimeZoneInfo SwissTimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public DateTimeOffset NowInSwitzerland => TimeZoneInfo.ConvertTime(UtcNow, SwissTimeZone);
}

internal sealed class FakeCurrentUser(params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id { get; } = new UserId(Guid.Parse("00000000-0000-0000-0000-00000000aaaa"));

    public string? UserName => "test";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; set; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);
}

internal sealed class FakeUnitOfWork : ITabletUnitOfWork
{
    public int Saves { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        return Task.FromResult(0);
    }
}

internal sealed class FakeStepLock : ITabletStepLock
{
    public bool HeldElsewhere { get; set; }

    public int Acquired { get; private set; }

    public int Released { get; private set; }

    public Task<IAsyncDisposable?> TryAcquireAsync(string name, CancellationToken cancellationToken)
    {
        if (HeldElsewhere)
        {
            return Task.FromResult<IAsyncDisposable?>(null);
        }

        Acquired++;
        return Task.FromResult<IAsyncDisposable?>(new Lease(this));
    }

    private sealed class Lease(FakeStepLock owner) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            owner.Released++;
            return ValueTask.CompletedTask;
        }
    }
}

internal sealed class FakeRunRepository : ITabletRunRepository
{
    private int _next = 200_000;

    public List<TabletRun> Runs { get; } = [];

    public Task<int> NextRunNumberAsync(CancellationToken cancellationToken) => Task.FromResult(++_next);

    public Task AddAsync(TabletRun run, CancellationToken cancellationToken)
    {
        Runs.Add(run);
        return Task.CompletedTask;
    }

    public void Update(TabletRun run)
    {
    }

    public Task<TabletRun?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Runs.Find(run => run.Id == id));

    public Task<TabletRun?> FindScheduledAsync(int kind, DateOnly businessDate, CancellationToken cancellationToken) =>
        Task.FromResult(Runs.Find(run => run.Trigger == TabletRunTriggers.Schedule && run.Kind == kind && run.BusinessDate == businessDate));

    public Task<IReadOnlyList<TabletRun>> ListByStateAsync(int state, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletRun>>(Runs.Where(run => run.State == state).ToList());

    public Task<IReadOnlyDictionary<Guid, int>> GetRunNumbersAsync(IReadOnlyList<Guid> runIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(Runs.Where(run => runIds.Contains(run.Id)).ToDictionary(run => run.Id, run => run.RunNumber));

    public Task<TabletPage<TabletRun>> ListAsync(TabletRunFilter filter, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult(new TabletPage<TabletRun>(Runs.Skip(skip).Take(take).ToList(), Runs.Count));
}

internal sealed class FakeInboundRepository : ITabletInboundRepository
{
    public List<TabletInboundMessage> Messages { get; } = [];

    public Task AddAsync(TabletInboundMessage message, CancellationToken cancellationToken)
    {
        Messages.Add(message);
        return Task.CompletedTask;
    }

    public void Update(TabletInboundMessage message)
    {
    }

    public Task<TabletInboundMessage?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Messages.Find(message => message.Id == id));

    public Task<TabletInboundMessageSummary?> FindByHashAsync(string contentHash, CancellationToken cancellationToken) =>
        Task.FromResult(Messages.Where(message => message.ContentHash == contentHash).Select(Summary).FirstOrDefault());

    public Task<IReadOnlyList<TabletInboundMessage>> ListByStateAsync(IReadOnlyList<int> states, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletInboundMessage>>(Messages.Where(message => states.Contains(message.State)).OrderBy(message => message.ReceivedAt).Take(take).ToList());

    public Task<IReadOnlyList<TabletInboundMessageSummary>> ListByTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletInboundMessageSummary>>(Messages.Where(message => message.TaskId == taskId).OrderByDescending(message => message.ReceivedAt).Select(Summary).ToList());

    public Task<IReadOnlyList<TabletInboundMessageSummary>> ListByExternalOrderIdAsync(string externalOrderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletInboundMessageSummary>>(Messages.Where(message => message.ExternalOrderId == externalOrderId).OrderByDescending(message => message.ReceivedAt).Select(Summary).ToList());

    public Task<IReadOnlyList<TabletInboundMessage>> ListBookedByTaskAsync(Guid taskId, Guid exceptId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletInboundMessage>>(Messages.Where(message => message.TaskId == taskId && message.Id != exceptId
            && message.State is TabletInboundStates.Booked or TabletInboundStates.BookedWithWarnings).ToList());

    public Task<TabletPage<TabletInboundMessageSummary>> ListSummariesAsync(IReadOnlyList<int>? states, int skip, int take, CancellationToken cancellationToken)
    {
        var query = Messages.Where(message => states is not { Count: > 0 } || states.Contains(message.State)).ToList();
        return Task.FromResult(new TabletPage<TabletInboundMessageSummary>(query.Skip(skip).Take(take).Select(Summary).ToList(), query.Count));
    }

    private static TabletInboundMessageSummary Summary(TabletInboundMessage message) => new(
        message.Id,
        message.RunId,
        message.FileName,
        message.ExternalOrderId,
        message.TaskId,
        message.State,
        message.Attempts,
        message.ReceivedAt,
        message.BookedAt,
        message.Warnings,
        message.LastError);
}

internal sealed class FakeAttachmentRepository : ITabletAttachmentRepository
{
    public List<TabletAttachment> Attachments { get; } = [];

    public Task AddAsync(TabletAttachment attachment, CancellationToken cancellationToken)
    {
        Attachments.Add(attachment);
        return Task.CompletedTask;
    }

    public void Update(TabletAttachment attachment)
    {
    }

    public Task<TabletAttachment?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Attachments.Find(attachment => attachment.Id == id));

    public Task<bool> ExistsAsync(Guid taskId, int kind, string sha256, CancellationToken cancellationToken) =>
        Task.FromResult(Attachments.Exists(attachment => attachment.TaskId == taskId && attachment.Kind == kind && attachment.Sha256 == sha256));

    public Task<IReadOnlyList<TabletAttachmentSummary>> ListByMessageAsync(Guid messageId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletAttachmentSummary>>(Attachments.Where(attachment => attachment.MessageId == messageId).Select(Summary).ToList());

    public Task<IReadOnlyList<TabletAttachmentSummary>> ListByTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletAttachmentSummary>>(Attachments.Where(attachment => attachment.TaskId == taskId).OrderBy(attachment => attachment.Kind).Select(Summary).ToList());

    private static TabletAttachmentSummary Summary(TabletAttachment attachment) => new(
        attachment.Id,
        attachment.MessageId,
        attachment.TaskId,
        attachment.Kind,
        attachment.FileName,
        attachment.MediaType,
        attachment.Sha256,
        attachment.SizeBytes,
        attachment.DocumentId);
}

/// <summary>Setzt den Namen wie der Änderungsverfolger der Infrastruktur (ohne Datenbank) und merkt sich die Aufrufe.</summary>
internal sealed class FakeAttachmentNames : ITabletAttachmentNames
{
    private static readonly System.Reflection.PropertyInfo FileName =
        typeof(TabletAttachment).GetProperty(nameof(TabletAttachment.FileName)) ?? throw new InvalidOperationException("FileName fehlt.");

    public List<(Guid AttachmentId, string FileName)> Calls { get; } = [];

    public void Rename(TabletAttachment attachment, string fileName)
    {
        Calls.Add((attachment.Id, fileName));
        FileName.SetValue(attachment, fileName);
    }
}

internal sealed class FakeEventRepository : ITabletEventRepository
{
    public List<TabletTransferEvent> Events { get; } = [];

    public Task AddAsync(TabletTransferEvent transferEvent, CancellationToken cancellationToken)
    {
        Events.Add(transferEvent);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TabletTransferEvent>> ListByTaskAsync(Guid taskId, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletTransferEvent>>(Events.Where(entry => entry.TaskId == taskId).OrderByDescending(entry => entry.OccurredAt).Take(take).ToList());

    public Task<TabletPage<TabletTransferEvent>> ListByRunAsync(Guid runId, int skip, int take, CancellationToken cancellationToken)
    {
        var list = Events.Where(entry => entry.RunId == runId).ToList();
        return Task.FromResult(new TabletPage<TabletTransferEvent>(list.Skip(skip).Take(take).ToList(), list.Count));
    }
}

internal sealed class FakeTransferRepository : ITabletTaskTransferRepository
{
    public List<TabletTaskTransfer> Transfers { get; } = [];

    public Task AddAsync(TabletTaskTransfer transfer, CancellationToken cancellationToken)
    {
        Transfers.Add(transfer);
        return Task.CompletedTask;
    }

    public void Update(TabletTaskTransfer transfer)
    {
    }

    public Task<TabletTaskTransfer?> FindByTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Transfers.Find(transfer => transfer.TaskId == taskId));

    public Task<TabletTaskTransfer?> FindByExternalOrderIdAsync(string externalOrderId, CancellationToken cancellationToken) =>
        Task.FromResult(Transfers.Find(transfer => transfer.ExternalOrderId == externalOrderId));

    public Task<IReadOnlyList<TabletTaskTransfer>> ListByTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletTaskTransfer>>(Transfers.Where(transfer => taskIds.Contains(transfer.TaskId)).ToList());

    public Task<IReadOnlyList<TabletTaskTransfer>> ListPendingAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletTaskTransfer>>(Transfers.Where(transfer => transfer.IsPending).ToList());
}

internal sealed class FakeExternalKeys : IExternalKeys
{
    public Dictionary<(int Kind, int Key), Guid> Keys { get; } = [];

    public Task<int> ResolveAsync(int kind, Guid entityId, int? legacyId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Im Eingang werden keine Schlüssel vergeben.");

    public Task<IReadOnlyDictionary<Guid, int>> ResolveManyAsync(int kind, IReadOnlyList<(Guid EntityId, int? LegacyId)> entities, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Im Eingang werden keine Schlüssel vergeben.");

    public Task<Guid?> FindEntityAsync(int kind, int externalKey, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(Keys.TryGetValue((kind, externalKey), out var id) ? id : null);

    public Task<IReadOnlyDictionary<int, Guid>> FindEntitiesAsync(int kind, IReadOnlyList<int> externalKeys, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<int, Guid>>(externalKeys
            .Distinct()
            .Where(key => Keys.ContainsKey((kind, key)))
            .ToDictionary(key => key, key => Keys[(kind, key)]));

    public Task<IReadOnlyDictionary<int, int>> GetCountersAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>());

    public Task SetCounterAsync(int kind, int nextValue, CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class FakeOrderSource : ITabletOrderSource
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<(int OrderNumber, int TaskNumber), TabletTaskState> Tasks { get; } = [];

    public int FindCalls { get; private set; }

    public Exception? ThrowNext { get; set; }

    public Task<Result<IReadOnlyList<Guid>>> ListMarkedTaskIdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<Guid>>([]));

    public Task<Result<IReadOnlyList<TabletTaskSource>>> GetTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletTaskSource>>([]));

    public Task<Result<TabletTaskState?>> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken)
    {
        FindCalls++;
        if (ThrowNext is { } exception)
        {
            ThrowNext = null;
            throw exception;
        }

        return Task.FromResult(Result.Ok(Tasks.TryGetValue((orderNumber, taskNumber), out var task) ? task : null));
    }

    public Task<Result<IReadOnlyList<Guid>>> ListAutoCloseTaskIdsAsync(DateOnly upTo, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<Guid>>([]));
}

internal sealed class FakeOrderWriter : ITabletOrderWriter
{
    public bool IsAvailable { get; set; } = true;

    public List<TabletBooking> Bookings { get; } = [];

    /// <summary>Antwort des Auftrags; ohne: Erfolg mit einer Änderung je Zeile.</summary>
    public Func<TabletBooking, Result<TabletBookingResult>>? Respond { get; set; }

    public Exception? ThrowNext { get; set; }

    public Task<Result<int>> SetTransferStatusAsync(IReadOnlyList<TabletStatusChange> changes, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(changes.Count));

    public Task<Result<TabletBookingResult>> ApplyReturnAsync(TabletBooking booking, CancellationToken cancellationToken)
    {
        if (ThrowNext is { } exception)
        {
            ThrowNext = null;
            throw exception;
        }

        Bookings.Add(booking);
        return Task.FromResult(Respond?.Invoke(booking)
            ?? Result.Ok(new TabletBookingResult(Guid.Parse("00000000-0000-0000-0000-00000000beef"), booking.Resources.Count + booking.Materials.Count, [])));
    }
}

internal sealed class FakeResourceSource : ITabletResourceSource
{
    public bool IsAvailable { get; set; } = true;

    public List<TabletResourceMatch> Known { get; } = [];

    public Task<Result<IReadOnlyList<TabletEmployeeSource>>> ListEmployeesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletEmployeeSource>>([]));

    public Task<Result<IReadOnlyList<TabletVehicleSource>>> ListVehiclesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletVehicleSource>>([]));

    public Task<Result<TabletResourceMatches>> FindAsync(TabletResourceLookup lookup, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(new TabletResourceMatches(Known.Where(match => match.ResourceKind switch
        {
            TabletResourceKinds.Employee => lookup.PersonnelNumbers.Contains(match.Key),
            TabletResourceKinds.AgencyEmployee => lookup.AgencyEmployeeNumbers.Contains(match.Key),
            TabletResourceKinds.Vehicle => lookup.VehicleLegacyIds.Contains(match.Key),
            TabletResourceKinds.AgencyVehicle => lookup.AgencyVehicleLegacyIds.Contains(match.Key),
            _ => false,
        }).ToList())));
}

internal sealed class FakeItemSource : ITabletItemSource
{
    public bool IsAvailable { get; set; } = true;

    public List<TabletItemSource> Items { get; } = [];

    public Task<Result<IReadOnlyList<TabletItemSource>>> ListItemsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletItemSource>>(Items));

    public Task<Result<IReadOnlyList<TabletItemSource>>> FindAsync(IReadOnlyList<int> legacyIds, IReadOnlyList<string> numbers, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletItemSource>>(Items
            .Where(item => (item.LegacyId is { } legacy && legacyIds.Contains(legacy)) || numbers.Contains(item.Number, StringComparer.OrdinalIgnoreCase))
            .ToList()));
}

internal sealed class FakeReportRowSource : ITabletReportRowSource
{
    public bool IsAvailable { get; set; } = true;

    public List<TabletReportRowValues> Rows { get; } = [];

    public Task<Result<IReadOnlyList<TabletReportRowValues>>> ListAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletReportRowValues>>(Rows));
}
