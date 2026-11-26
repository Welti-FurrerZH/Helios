using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Employees;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Tablet.Infrastructure.Persistence.Repositories;

// Datenzugriff des Moduls (Entwurf 8.2). Mandanten- und Löschfilter sind im Modell hinterlegt und
// gelten für jede Abfrage. Listen mit Ids werden je 200 abgefragt; Seiten höchstens 500 Zeilen.

/// <summary>Gemeinsame Grenzen der Abfragen.</summary>
internal static class TabletQueryLimits
{
    /// <summary>Höchstzahl Ids je Abfrage.</summary>
    public const int ChunkSize = 200;

    /// <summary>Höchstzahl Zeilen je Seite.</summary>
    public const int MaxPageSize = 500;

    public static int Take(int take) => Math.Clamp(take, 1, MaxPageSize);

    public static int Skip(int skip) => Math.Max(skip, 0);

    public static void Attach<T>(TabletDbContext context, T entity)
        where T : class
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            context.Set<T>().Update(entity);
        }
    }

    /// <summary>Nächste Datei-Nr. (feste Anweisung ohne Eingabewerte).</summary>
    public const string NextFileNumberSql = "SELECT CAST(nextval('tablet.file_number_seq') AS integer) AS \"Value\"";

    /// <summary>Nächste Lauf-Nr. (feste Anweisung ohne Eingabewerte).</summary>
    public const string NextRunNumberSql = "SELECT CAST(nextval('tablet.run_number_seq') AS integer) AS \"Value\"";

    public static async Task<int> NextValueAsync(TabletDbContext context, string sql, CancellationToken cancellationToken)
    {
        var values = await context.Database
            .SqlQueryRaw<int>(sql)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return values[0];
    }
}

internal sealed class TabletRunRepository(TabletDbContext context) : ITabletRunRepository
{
    private DbSet<TabletRun> Runs => context.Set<TabletRun>();

    public Task<int> NextRunNumberAsync(CancellationToken cancellationToken) =>
        TabletQueryLimits.NextValueAsync(context, TabletQueryLimits.NextRunNumberSql, cancellationToken);

    public async Task AddAsync(TabletRun run, CancellationToken cancellationToken) =>
        await Runs.AddAsync(run, cancellationToken).ConfigureAwait(false);

    public void Update(TabletRun run) => TabletQueryLimits.Attach(context, run);

    public Task<TabletRun?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Runs.FirstOrDefaultAsync(run => run.Id == id, cancellationToken);

    public Task<TabletRun?> FindScheduledAsync(int kind, DateOnly businessDate, CancellationToken cancellationToken) =>
        Runs.FirstOrDefaultAsync(
            run => run.Trigger == TabletRunTriggers.Schedule && run.Kind == kind && run.BusinessDate == businessDate,
            cancellationToken);

    public async Task<IReadOnlyList<TabletRun>> ListByStateAsync(int state, CancellationToken cancellationToken) =>
        await Runs.Where(run => run.State == state)
            .OrderBy(run => run.StartedAt)
            .Take(TabletQueryLimits.MaxPageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, int>> GetRunNumbersAsync(IReadOnlyList<Guid> runIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runIds);
        var result = new Dictionary<Guid, int>();
        foreach (var chunk in runIds.Distinct().Chunk(TabletQueryLimits.ChunkSize))
        {
            var rows = await Runs.AsNoTracking()
                .Where(run => chunk.Contains(run.Id))
                .Select(run => new { run.Id, run.RunNumber })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.Id] = row.RunNumber;
            }
        }

        return result;
    }

    public async Task<TabletPage<TabletRun>> ListAsync(TabletRunFilter filter, int skip, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = Runs.AsNoTracking();
        if (filter.From is { } from)
        {
            query = query.Where(run => run.StartedAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(run => run.StartedAt < to);
        }

        if (filter.Kind is { } kind)
        {
            query = query.Where(run => run.Kind == kind);
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query.OrderByDescending(run => run.StartedAt)
            .ThenByDescending(run => run.RunNumber)
            .Skip(TabletQueryLimits.Skip(skip))
            .Take(TabletQueryLimits.Take(take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new TabletPage<TabletRun>(items, total);
    }
}

internal sealed class TabletOutboundFileRepository(TabletDbContext context) : ITabletOutboundFileRepository
{
    private DbSet<TabletOutboundFile> Files => context.Set<TabletOutboundFile>();

    public Task<int> NextFileNumberAsync(CancellationToken cancellationToken) =>
        TabletQueryLimits.NextValueAsync(context, TabletQueryLimits.NextFileNumberSql, cancellationToken);

    public async Task AddAsync(TabletOutboundFile file, CancellationToken cancellationToken) =>
        await Files.AddAsync(file, cancellationToken).ConfigureAwait(false);

    public void Update(TabletOutboundFile file) => TabletQueryLimits.Attach(context, file);

    public Task<TabletOutboundFile?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Files.FirstOrDefaultAsync(file => file.Id == id, cancellationToken);

    public Task<TabletOutboundFile?> FindByNameAsync(string fileName, CancellationToken cancellationToken) =>
        Files.FirstOrDefaultAsync(file => file.FileName == fileName, cancellationToken);

    public async Task<IReadOnlyList<TabletOutboundFile>> ListByStateAsync(IReadOnlyList<int> states, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(states);
        return await Files.Where(file => states.Contains(file.State))
            .OrderBy(file => file.FileNumber)
            .Take(TabletQueryLimits.MaxPageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> ListOpenFileNamesAsync(CancellationToken cancellationToken) =>
        await Files.AsNoTracking()
            .Where(file => !file.IsDryRun && (file.State == TabletOutboundFileStates.Written || file.State == TabletOutboundFileStates.Stuck))
            .Select(file => file.FileName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<int> ClearContentAsync(DateTime writtenBefore, CancellationToken cancellationToken)
    {
        var limit = TabletClock.Utc(writtenBefore);
        var files = await Files
            .Where(file => file.Content != null && file.WrittenAt != null && file.WrittenAt < limit)
            .OrderBy(file => file.FileNumber)
            .Take(TabletQueryLimits.MaxPageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var file in files)
        {
            file.ClearContent();
        }

        return files.Count;
    }

    public async Task<TabletPage<TabletOutboundFileSummary>> ListSummariesAsync(IReadOnlyList<int>? states, int skip, int take, CancellationToken cancellationToken)
    {
        var query = Files.AsNoTracking();
        if (states is { Count: > 0 })
        {
            query = query.Where(file => states.Contains(file.State));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query.OrderByDescending(file => file.FileNumber)
            .Skip(TabletQueryLimits.Skip(skip))
            .Take(TabletQueryLimits.Take(take))
            .Select(file => new TabletOutboundFileSummary(
                file.Id,
                file.RunId,
                file.FileKind,
                file.FileNumber,
                file.FileName,
                file.SizeBytes,
                file.ElementCount,
                file.IsDryRun,
                file.State,
                file.WrittenAt,
                file.PickedUpAt,
                file.LastSeenName,
                file.ErrorText,
                file.CreatedAt))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new TabletPage<TabletOutboundFileSummary>(items, total);
    }
}

internal sealed class TabletTaskTransferRepository(TabletDbContext context) : ITabletTaskTransferRepository
{
    private DbSet<TabletTaskTransfer> Transfers => context.Set<TabletTaskTransfer>();

    public async Task AddAsync(TabletTaskTransfer transfer, CancellationToken cancellationToken) =>
        await Transfers.AddAsync(transfer, cancellationToken).ConfigureAwait(false);

    public void Update(TabletTaskTransfer transfer) => TabletQueryLimits.Attach(context, transfer);

    public Task<TabletTaskTransfer?> FindByTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        Transfers.FirstOrDefaultAsync(transfer => transfer.TaskId == taskId, cancellationToken);

    public Task<TabletTaskTransfer?> FindByExternalOrderIdAsync(string externalOrderId, CancellationToken cancellationToken) =>
        Transfers.FirstOrDefaultAsync(transfer => transfer.ExternalOrderId == externalOrderId, cancellationToken);

    public async Task<IReadOnlyList<TabletTaskTransfer>> ListByTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        var result = new List<TabletTaskTransfer>();
        foreach (var chunk in taskIds.Distinct().Chunk(TabletQueryLimits.ChunkSize))
        {
            result.AddRange(await Transfers.Where(transfer => chunk.Contains(transfer.TaskId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyList<TabletTaskTransfer>> ListPendingAsync(CancellationToken cancellationToken) =>
        await Transfers.Where(transfer => transfer.PendingFileId != null)
            .Take(TabletQueryLimits.MaxPageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}

internal sealed class TabletEventRepository(TabletDbContext context) : ITabletEventRepository
{
    private DbSet<TabletTransferEvent> Events => context.Set<TabletTransferEvent>();

    public async Task AddAsync(TabletTransferEvent transferEvent, CancellationToken cancellationToken) =>
        await Events.AddAsync(transferEvent, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TabletTransferEvent>> ListByTaskAsync(Guid taskId, int take, CancellationToken cancellationToken) =>
        await Events.AsNoTracking()
            .Where(entry => entry.TaskId == taskId)
            .OrderByDescending(entry => entry.OccurredAt)
            .Take(TabletQueryLimits.Take(take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<TabletPage<TabletTransferEvent>> ListByRunAsync(Guid runId, int skip, int take, CancellationToken cancellationToken)
    {
        var query = Events.AsNoTracking().Where(entry => entry.RunId == runId);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query.OrderBy(entry => entry.OccurredAt)
            .Skip(TabletQueryLimits.Skip(skip))
            .Take(TabletQueryLimits.Take(take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new TabletPage<TabletTransferEvent>(items, total);
    }
}

internal sealed class TabletInboundRepository(TabletDbContext context) : ITabletInboundRepository
{
    private DbSet<TabletInboundMessage> Messages => context.Set<TabletInboundMessage>();

    private IQueryable<TabletInboundMessage> WithLines => Messages.Include(message => message.Positions).Include(message => message.Infos).AsSplitQuery();

    public async Task AddAsync(TabletInboundMessage message, CancellationToken cancellationToken) =>
        await Messages.AddAsync(message, cancellationToken).ConfigureAwait(false);

    public void Update(TabletInboundMessage message) => TabletQueryLimits.Attach(context, message);

    public Task<TabletInboundMessage?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        WithLines.FirstOrDefaultAsync(message => message.Id == id, cancellationToken);

    public Task<TabletInboundMessageSummary?> FindByHashAsync(string contentHash, CancellationToken cancellationToken) =>
        Summaries(Messages.AsNoTracking().Where(message => message.ContentHash == contentHash)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<TabletInboundMessage>> ListByStateAsync(IReadOnlyList<int> states, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(states);
        return await WithLines.Where(message => states.Contains(message.State))
            .OrderBy(message => message.ReceivedAt)
            .Take(TabletQueryLimits.Take(take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TabletInboundMessageSummary>> ListByTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        await Summaries(Messages.AsNoTracking().Where(message => message.TaskId == taskId).OrderByDescending(message => message.ReceivedAt))
            .Take(TabletQueryLimits.MaxPageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TabletInboundMessageSummary>> ListByExternalOrderIdAsync(string externalOrderId, CancellationToken cancellationToken) =>
        await Summaries(Messages.AsNoTracking().Where(message => message.ExternalOrderId == externalOrderId).OrderByDescending(message => message.ReceivedAt))
            .Take(TabletQueryLimits.MaxPageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TabletInboundMessage>> ListBookedByTaskAsync(Guid taskId, Guid exceptId, CancellationToken cancellationToken) =>
        await Messages.Where(message => message.TaskId == taskId
                && message.Id != exceptId
                && (message.State == TabletInboundStates.Booked || message.State == TabletInboundStates.BookedWithWarnings))
            .Take(TabletQueryLimits.MaxPageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<TabletPage<TabletInboundMessageSummary>> ListSummariesAsync(IReadOnlyList<int>? states, int skip, int take, CancellationToken cancellationToken)
    {
        var query = Messages.AsNoTracking();
        if (states is { Count: > 0 })
        {
            query = query.Where(message => states.Contains(message.State));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await Summaries(query.OrderByDescending(message => message.ReceivedAt)
                .Skip(TabletQueryLimits.Skip(skip))
                .Take(TabletQueryLimits.Take(take)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new TabletPage<TabletInboundMessageSummary>(items, total);
    }

    private static IQueryable<TabletInboundMessageSummary> Summaries(IQueryable<TabletInboundMessage> query) =>
        query.Select(message => new TabletInboundMessageSummary(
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
            message.LastError));
}

internal sealed class TabletAttachmentRepository(TabletDbContext context) : ITabletAttachmentRepository
{
    private DbSet<TabletAttachment> Attachments => context.Set<TabletAttachment>();

    public async Task AddAsync(TabletAttachment attachment, CancellationToken cancellationToken) =>
        await Attachments.AddAsync(attachment, cancellationToken).ConfigureAwait(false);

    public void Update(TabletAttachment attachment) => TabletQueryLimits.Attach(context, attachment);

    public Task<TabletAttachment?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Attachments.FirstOrDefaultAsync(attachment => attachment.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(Guid taskId, int kind, string sha256, CancellationToken cancellationToken) =>
        Attachments.AnyAsync(attachment => attachment.TaskId == taskId && attachment.Kind == kind && attachment.Sha256 == sha256, cancellationToken);

    public async Task<IReadOnlyList<TabletAttachmentSummary>> ListByMessageAsync(Guid messageId, CancellationToken cancellationToken) =>
        await Summaries(Attachments.AsNoTracking().Where(attachment => attachment.MessageId == messageId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TabletAttachmentSummary>> ListByTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        await Summaries(Attachments.AsNoTracking().Where(attachment => attachment.TaskId == taskId))
            .Take(TabletQueryLimits.MaxPageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    private static IQueryable<TabletAttachmentSummary> Summaries(IQueryable<TabletAttachment> query) =>
        query.OrderBy(attachment => attachment.Kind)
            .ThenBy(attachment => attachment.FileName)
            .Select(attachment => new TabletAttachmentSummary(
                attachment.Id,
                attachment.MessageId,
                attachment.TaskId,
                attachment.Kind,
                attachment.FileName,
                attachment.MediaType,
                attachment.Sha256,
                attachment.SizeBytes,
                attachment.DocumentId));
}

internal sealed class KnownEmployeeNumberStore(TabletDbContext context) : IKnownEmployeeNumbers
{
    private DbSet<KnownEmployeeNumber> Numbers => context.Set<KnownEmployeeNumber>();

    public async Task<IReadOnlyList<int>> FindUnknownAsync(IReadOnlyCollection<int> numbers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        var wanted = numbers.Where(number => number > 0).Distinct().ToList();
        var known = new HashSet<int>();
        foreach (var chunk in wanted.Chunk(TabletQueryLimits.ChunkSize))
        {
            known.UnionWith(await Numbers.AsNoTracking()
                .Where(entry => chunk.Contains(entry.Number))
                .Select(entry => entry.Number)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return wanted.Where(number => !known.Contains(number)).OrderBy(number => number).ToList();
    }

    public async Task MarkSentAsync(IReadOnlyCollection<int> numbers, DateTime sentAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        var wanted = numbers.Where(number => number > 0).Distinct().ToList();
        // Auch ungespeicherte Einträge dieses Kontexts (Local): sonst legen zwei Aufrufe vor dem
        // Speichern dieselbe Nummer zweimal an (eindeutiger Index tenant_id, number).
        var existing = Numbers.Local
            .Where(entry => wanted.Contains(entry.Number))
            .GroupBy(entry => entry.Number)
            .ToDictionary(group => group.Key, group => group.First());
        foreach (var chunk in wanted.Where(number => !existing.ContainsKey(number)).Chunk(TabletQueryLimits.ChunkSize))
        {
            foreach (var entry in await Numbers.Where(entry => chunk.Contains(entry.Number)).ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                existing[entry.Number] = entry;
            }
        }

        foreach (var number in wanted)
        {
            if (existing.TryGetValue(number, out var entry))
            {
                entry.Touch(sentAt);
            }
            else
            {
                await Numbers.AddAsync(KnownEmployeeNumber.Create(Guid.CreateVersion7(), number, sentAt), cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
