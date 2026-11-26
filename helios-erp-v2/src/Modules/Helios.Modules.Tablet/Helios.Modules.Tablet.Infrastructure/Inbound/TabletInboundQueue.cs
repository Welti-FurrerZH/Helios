using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Tablet.Infrastructure.Inbound;

/// <summary>
/// Rückdateien, die auf die Verbuchung warten (<see cref="ITabletInboundQueue"/>): Zustand 1 und Zustand 4
/// mit Versuchen unter der Grenze; über den Index <c>(tenant_id, state)</c>, nur Ids, ohne Verfolgung.
/// </summary>
internal sealed class TabletInboundQueue(TabletDbContext context) : ITabletInboundQueue
{
    /// <summary>Höchstzahl je Abfrage.</summary>
    public const int MaxTake = 500;

    public async Task<IReadOnlyList<Guid>> ListPendingAsync(int maxAttempts, int take, CancellationToken cancellationToken) =>
        await context.Set<TabletInboundMessage>()
            .AsNoTracking()
            .Where(message => message.State == TabletInboundStates.Read
                || (message.State == TabletInboundStates.Failed && message.Attempts < maxAttempts))
            .OrderBy(message => message.State)
            .ThenBy(message => message.ReceivedAt)
            .ThenBy(message => message.Id)
            .Select(message => message.Id)
            .Take(Math.Clamp(take, 1, MaxTake))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
